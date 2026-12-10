using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace VFEEmpire;

[StaticConstructorOnStartup]
public class WorldComponent_Hierarchy : WorldComponent
{
    public float PER_RANK => VFEEmpireMod.Settings.noblesPerTitle;
    public static WorldComponent_Hierarchy Instance;
    public static List<RoyalTitleDef> Titles;
    private static readonly Dictionary<RoyalTitleDef, int> titleIndices = new();
    public List<Pawn> TitleHolders = new();
    private bool initialized;
    private bool releasedFormerNobles;

    // Generating a noble is slow (often 10 ms or more), so a refresh doesn't make all the missing ones at once. Promotions
    // still happen right away, so the top ranks stay full. The titles of the gaps left at the bottom go in this queue,
    // highest first, and are filled one pawn per GenerationInterval. Every refresh rebuilds it from scratch, so it's
    // not saved: once a load finishes, InitializeHierarchy runs a refresh to fill it again.
    private readonly List<RoyalTitleDef> generationQueue = [];
    private const int GenerationInterval = 600;
    private const int GenerationTickOffset = 337;

    // Temp collections reused by every refresh, so the daily check doesn't allocate them each time
    private static readonly List<Pawn>[] tmpHoldersByTitle;
    private static readonly List<Pawn> tmpPawnsToCleanup = new();
    private static readonly List<(Pawn pawn, int seniority, int favor, string name)> tmpSortKeys = new();

    static WorldComponent_Hierarchy()
    {
        Titles = DefDatabase<RoyalTitleDef>.AllDefs.Where(def => def.seniority > 0 && def.tags.SharesElementWith(FactionDefOf.Empire.royalTitleTags))
           .OrderBy(def => def.seniority)
           .ToList();
        tmpHoldersByTitle = new List<Pawn>[Titles.Count];
        for (var i = 0; i < Titles.Count; i++)
        {
            titleIndices[Titles[i]] = i;
            tmpHoldersByTitle[i] = [];
        }
    }

    public WorldComponent_Hierarchy(World world) : base(world) => Instance = this;

    public override void FinalizeInit(bool fromLoad)
    {
        base.FinalizeInit(fromLoad);
        EmpireUtility.Notify_ColonistsChanged();

        // When loading, the world's FinalizeInit runs before cross-references are resolved and before post-load init.
        // TitleHolders is still empty then, faction relations and titles aren't set up yet, and any pawn generated
        // would be dropped from TitleHolders when the saved references are resolved. Wait for the load to finish.
        if (fromLoad)
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                // Loading failed or another game started in the meantime
                if (Instance == this && Current.Game?.World == world)
                    InitializeHierarchy();
            });
        else InitializeHierarchy();
    }

    private void InitializeHierarchy()
    {
        // If no empire, skip the startup.
        var empireNull = Faction.OfEmpire == null;
        if (empireNull)
            return;

        if (!releasedFormerNobles)
        {
            releasedFormerNobles = true;
            // A new hierarchy has no former nobles yet, only saves made before they were released need this
            if (initialized) ReleaseFormerNoblesFromOlderSaves();
        }

        if (initialized)
        {
            // The generation queue isn't saved, so work out again which gaps still need a new noble
            RefreshPawns(false);
            return;
        }

        initialized = true;
        InitializeTitles();
        RefreshPawns(false);
    }

    // Older versions left nobles who left the hierarchy as kept-forever world pawns, so they piled up over a long game:
    // - Dead nobles were taken out of TitleHolders without being released.
    // - Retired nobles (downed or too old) were released while still in TitleHolders, so Patch_WorldPawns_PassToWorld
    //   pinned them again. Downed ones can't be mothballed, so they were ticked every tick.
    // Once out of TitleHolders, the refresh never sees them again, so they're released here once. Only pawns the
    // hierarchy made itself are touched (made from a kindForHierarchy, never a colonist), so pawns that other mods or
    // quests keep on purpose stay as they are.
    private void ReleaseFormerNoblesFromOlderSaves()
    {
        var worldPawns = Find.WorldPawns;
        var empire = Faction.OfEmpire;
        var hierarchyKinds = new HashSet<PawnKindDef>();
        foreach (var title in Titles)
            if (title.Ext()?.kindForHierarchy is { } kind)
                hierarchyKinds.Add(kind);

        var deadCount = 0;
        var retiredCount = 0;
        var toRelease = new List<Pawn>();
        foreach (var pawn in worldPawns.ForcefullyKeptPawns)
        {
            if (pawn is not { Discarded: false } || !hierarchyKinds.Contains(pawn.kindDef) || pawn.royalty == null ||
                PawnUtility.EverBeenColonistOrTameAnimal(pawn) || TitleHolders.Contains(pawn))
                continue;

            var hasTitle = pawn.royalty.HasAnyTitleIn(empire);
            if (pawn.Dead)
            {
                // Dead nobles kept their title
                if (!hasTitle) continue;
            }
            // Retired nobles had their title taken away. Anyone who still has a title, or who is somewhere in play, is left alone.
            else if (hasTitle || pawn.SpawnedOrAnyParentSpawned || pawn.IsCaravanMember())
                continue;

            if (QuestUtility.IsReservedByQuestOrQuestBeingGenerated(pawn)) continue;

            toRelease.Add(pawn);
            if (pawn.Dead) deadCount++;
            else retiredCount++;
        }

        // Leave them for the world pawn GC, which still keeps any that something refers to, such as a corpse,
        // a tale, a faction leader slot or a colonist's relation
        foreach (var pawn in toRelease) worldPawns.ForcefullyKeptPawns.Remove(pawn);

        if (toRelease.Count > 0)
            Log.Message($"[VFEE] Released {toRelease.Count} former nobles from kept-forever world pawns ({deadCount} dead, {retiredCount} retired).");
    }

    private void InitializeTitles()
    {
        float count = 1f;
        foreach (var title in Enumerable.Reverse(Titles))
        {
            for (var i = 0; i < count; i++) MakePawnFor(title);
            count += PER_RANK;
        }
    }

    public override void WorldComponentTick()
    {
        base.WorldComponentTick();
        if (Faction.OfEmpire == null) return;

        var ticks = Find.TickManager.TicksGame;
        if (ticks % 60000 == 2709) RefreshPawns(true);
        else if (generationQueue.Count > 0 && ticks % GenerationInterval == GenerationTickOffset) GenerateNextQueued();
    }

    // Fills the highest gap the last refresh left with a new noble. Nothing else is rechecked: the next refresh rebuilds
    // the queue anyway, and the pawn is inserted where a full sort would put it.
    private void GenerateNextQueued()
    {
        var title = generationQueue[0];
        generationQueue.RemoveAt(0);
        InsertSorted(GenerateNobleFor(title), Faction.OfEmpire);
        //The Hierarchy tab keeps its own sorted copy, so an open one needs telling to show the new noble
        Find.WindowStack.WindowOfType<MainTabWindow_Royalty>()?.Notify_HierarchyRefreshed();
    }

    // Promotes nobles into missing ranks and queues new ones for the gaps that are left. Ranks with nobody in them at
    // all are filled right away (except the lowest one, as nothing depends on it).
    private void FillTitles()
    {
        var empire = Faction.OfEmpire;
        generationQueue.Clear();

        // Group the holders by title once. Before, every check of a title re-counted the whole hierarchy.
        // Each bucket keeps the TitleHolders order, so the same pawn gets picked for a promotion as before.
        var byTitle = tmpHoldersByTitle;
        foreach (var bucket in byTitle) bucket.Clear();
        foreach (var pawn in TitleHolders)
            if (pawn.royalty?.GetCurrentTitle(empire) is { } current && titleIndices.TryGetValue(current, out var index))
                byTitle[index].Add(pawn);

        var count = 1f;
        for (var i = Titles.Count - 1; i >= 0; i--)
        {
            var title = Titles[i];
            var holders = byTitle[i];
            while (holders.Count < count)
            {
                if (i > 0 && TryPromoteFrom(byTitle[i - 1], title, empire) is { } promoted)
                    holders.Add(promoted);
                // A rank above the lowest one can't stay empty. For example, the royal parade needs an Emperor.
                else if (holders.Count == 0 && i > 0)
                    holders.Add(MakePawnFor(title));
                else
                {
                    // Queue a noble for every missing slot of this rank
                    for (var missing = holders.Count; missing < count; missing++) generationQueue.Add(title);
                    break;
                }
            }

            count += PER_RANK;
        }

        foreach (var bucket in byTitle) bucket.Clear();
    }

    // Promotes the first Empire noble of the rank below into the given title. Returns null if there is none or the
    // promotion didn't take, in which case a new pawn is made for the title instead.
    private static Pawn TryPromoteFrom(List<Pawn> lowerHolders, RoyalTitleDef title, Faction empire)
    {
        var index = lowerHolders.FindIndex(p => p.Faction == empire);
        if (index < 0) return null;

        var lower = lowerHolders[index];
        // Give exactly the honor the promotion costs. This used to give the lower title's cost, which is less than
        // the next title's, so most promotions needed several passes and some ran into the iteration limit.
        var needed = title.favorCost - lower.royalty.GetFavor(empire);
        if (needed > 0) lower.royalty.GainFavor(empire, needed);
        lower.royalty.TryUpdateTitle(empire, false, title);

        lowerHolders.RemoveAt(index);
        var newTitle = lower.royalty.GetCurrentTitle(empire);
        if (newTitle == title) return lower;

        // The promotion didn't land on the title (for example, the next title isn't one that honor can reach). Put the
        // pawn back in the bucket of the title it has, at the end, so the next attempt picks someone else.
        if (newTitle != null && titleIndices.TryGetValue(newTitle, out var newIndex)) tmpHoldersByTitle[newIndex].Add(lower);
        return null;
    }

    // A refresh from anywhere (the daily check, opening the hierarchy tab, a quest) only promotes and queues the gaps it
    // finds, so it never makes many pawns at once. The queue is filled from WorldComponentTick, one per GenerationInterval.
    public void RefreshPawns(bool isDailyCheck)
    {
        CleanupTitleHolders(isDailyCheck);
        FillTitles();
        var empire = Faction.OfEmpire;
        foreach (var colonist in EmpireUtility.AllColonistsWithTitle())
            if (colonist.royalty?.GetCurrentTitleInFaction(empire)?.def.seniority > 0)
                TitleHolders.Add(colonist);
        SortTitleHolders(TitleHolders, empire);
        //Only the open tab is told; the others rebuild when opened. Looked up on the window stack rather than through
        //Find.MainTabsRoot, which casts to the in-game UI root and throws during world generation in the main menu.
        Find.WindowStack.WindowOfType<MainTabWindow_Royalty>()?.Notify_HierarchyRefreshed();
    }

    // Sorts by seniority, then honor, then full name. The keys are read once per pawn rather than on every comparison,
    // since the name is a new string each time it's read. Also used by the Hierarchy tab for its own copy of the list.
    public static void SortTitleHolders(List<Pawn> pawns, Faction empire)
    {
        if (pawns.Count <= 1) return;

        tmpSortKeys.Clear();
        foreach (var pawn in pawns) tmpSortKeys.Add(SortKey(pawn, empire));
        tmpSortKeys.Sort(CompareSortKeys);
        for (var i = 0; i < tmpSortKeys.Count; i++) pawns[i] = tmpSortKeys[i].pawn;
        tmpSortKeys.Clear();
    }

    // Puts a pawn where SortTitleHolders would, with a binary search instead of sorting the whole list again
    private void InsertSorted(Pawn pawn, Faction empire)
    {
        var key = SortKey(pawn, empire);
        int low = 0, high = TitleHolders.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (CompareSortKeys(SortKey(TitleHolders[mid], empire), key) <= 0) low = mid + 1;
            else high = mid;
        }

        TitleHolders.Insert(low, pawn);
    }

    private static (Pawn pawn, int seniority, int favor, string name) SortKey(Pawn pawn, Faction empire) =>
        (pawn, pawn.royalty?.GetCurrentTitleInFaction(empire)?.def.seniority ?? 0, pawn.royalty?.GetFavor(empire) ?? 0, pawn.Name?.ToStringFull ?? string.Empty);

    private static int CompareSortKeys((Pawn pawn, int seniority, int favor, string name) a, (Pawn pawn, int seniority, int favor, string name) b)
    {
        var result = a.seniority.CompareTo(b.seniority);
        if (result != 0) return result;
        result = a.favor.CompareTo(b.favor);
        return result != 0 ? result : string.Compare(a.name, b.name, StringComparison.CurrentCulture);
    }

    //For a titled colonist who leaves for the Empire: the refresh only adds colonists and the pawns it made itself
    public void AddTitleHolder(Pawn pawn)
    {
        if (!TitleHolders.Contains(pawn)) TitleHolders.Add(pawn);
        RefreshPawns(false);
    }

    private Pawn MakePawnFor(RoyalTitleDef title)
    {
        var pawn = GenerateNobleFor(title);
        TitleHolders.Add(pawn);
        return pawn;
    }

    // Makes a noble for the title as a world pawn, without adding it to TitleHolders. keepForever is for hierarchy members;
    // a noble made for a single quest is left to the game's world pawn GC like any other quest pawn.
    public static Pawn GenerateNobleFor(RoyalTitleDef title, bool keepForever = true)
    {
        var empire = Faction.OfEmpire;
        var kind = title.GetModExtension<RoyalTitleDefExtension>().kindForHierarchy;
        var pawn = PawnGenerator.GeneratePawn(new(kind, empire, forceGenerateNewPawn: true, fixedTitle: title,
            canGeneratePawnRelations: false));
        pawn.health.hediffSet.hediffs.RemoveAll(hediff =>
            !hediff.def.AlwaysAllowMothball && !hediff.IsPermanent() && hediff is not Hediff_MissingPart or Hediff_MissingPart { Bleeding: true }
         && !hediff.def.allowMothballIfLowPriorityWorldPawn);
        if (keepForever)
        {
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            if (!pawn.TryMothball()) Log.Warning($"[VFEE] Failed to mothball {pawn}. This may cause performance issues.");
        }
        else Find.WorldPawns.PassToWorld(pawn);
        if (pawn.royalty.GetCurrentTitle(empire) != title)
        {
            Log.Warning($"[VFEE] Created {pawn} from title {title} but has title {pawn.royalty.GetCurrentTitle(empire)}");
            pawn.royalty.SetTitle(empire, title, false, false, false);
        }

        return pawn;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref TitleHolders, "titleHolders", LookMode.Reference);
        Scribe_Values.Look(ref initialized, nameof(initialized));
        // Saved under a new name so the release runs again. v3.03 ran it before references were resolved on load,
        // when ForcefullyKeptPawns was still empty, so it released nobody but still marked the save as done.
        Scribe_Values.Look(ref releasedFormerNobles, "releasedFormerNoblesAfterLoad");
    }

    private void CleanupTitleHolders(bool isDailyCheck)
    {
        var worldPawns = Find.WorldPawns;
        var empire = Faction.OfEmpire;
        tmpPawnsToCleanup.Clear();
        TitleHolders.RemoveAll(pawn =>
        {
            var removalHandling = ShouldRemoveFromTitleHolders(pawn, isDailyCheck);
            if (removalHandling is PawnRemovalHandling.RemoveAndCleanup or PawnRemovalHandling.RemoveAndRelease) tmpPawnsToCleanup.Add(pawn);
            return removalHandling != PawnRemovalHandling.Keep;
        });

        // Cleaned up only once the pawns are out of TitleHolders. Done inside RemoveAll, the pawn was still in the list,
        // so Patch_WorldPawns_PassToWorld saw it as a title holder and pinned it as KeepForever again.
        foreach (var pawn in tmpPawnsToCleanup)
        {
            // Get rid of the pawn titles (let someone else inherit them). Dead pawns keep theirs, so their
            // corpse, tales and relations still show the rank they died with.
            if (!pawn.Dead && !PawnUtility.EverBeenColonistOrTameAnimal(pawn) && pawn.royalty.GetCurrentTitle(empire) is { } title)
            {
                pawn.royalty.SetTitle(empire, null, false);
                pawn.royalty.ResetPermitsAndPoints(empire, title);
            }

            // Remove from forcefully kept pawns and let the game decide on what to do with them. The world pawn
            // GC still keeps the ones something refers to, such as a corpse, a tale or a colonist's relation.
            if (worldPawns.ForcefullyKeptPawns.Contains(pawn))
            {
                worldPawns.RemovePawn(pawn);
                worldPawns.PassToWorld(pawn);
            }
        }

        tmpPawnsToCleanup.Clear();
    }

    private static PawnRemovalHandling ShouldRemoveFromTitleHolders(Pawn pawn, bool isDailyCheck)
    {
        // Shouldn't happen
        if (pawn == null)
            return PawnRemovalHandling.RemoveOnly;

        // All colonists are removed and re-added later. Exclude visitors, slaves, etc.
        var isColonist = pawn.IsColonist;
        if (isColonist && pawn.HomeFaction == Faction.OfPlayer)
            return PawnRemovalHandling.RemoveOnly;
        // Clear all discarded pawns (shouldn't really happen). They're no longer world pawns, so there's nothing to release.
        if (pawn.Discarded)
            return PawnRemovalHandling.RemoveOnly;
        // Clear all dead pawns. Without releasing them, every noble who ever died stayed a kept-forever world pawn.
        if (pawn.Dead)
            return PawnRemovalHandling.RemoveAndRelease;
        // Clear all pawns without royalty tracker or a title
        if (pawn.royalty?.HasAnyTitleIn(Faction.OfEmpire) != true)
            return !isColonist && !pawn.SpawnedOrAnyParentSpawned ? PawnRemovalHandling.RemoveAndCleanup : PawnRemovalHandling.RemoveOnly;
        // Checks only if not spawned, not visitor (guest/slave), not reserved for quest
        if (!isColonist && !pawn.SpawnedOrAnyParentSpawned)
        {
            var removalHandling = PawnRemovalHandling.Keep;
            // Get rid of all pawns who ran wild
            if (pawn.IsWildMan())
                removalHandling = PawnRemovalHandling.RemoveOnly;
            else if (isDailyCheck)
            {
                // Remove downed pawns who can't be tended further
                if (pawn.health is { Downed: true } && Rand.Chance(0.1f))
                    removalHandling = PawnRemovalHandling.RemoveAndCleanup;
                // Remove all pawns that are too old and will likely die or get
                // many chronic diseases after spawning in from the old age
                else if (pawn.ageTracker != null &&
                         pawn.ageTracker.AgeBiologicalYearsFloat / pawn.GetStatValue(StatDefOf.LifespanFactor) >= pawn.RaceProps.lifeExpectancy + Rand.RangeSeeded(-5f, 5f, pawn.thingIDNumber))
                    removalHandling = PawnRemovalHandling.RemoveAndCleanup;
            }

            // The quest check goes through every part of every active quest, so it's only done for the few pawns
            // that would otherwise be removed, not for the whole hierarchy.
            if (removalHandling != PawnRemovalHandling.Keep && !QuestUtility.IsReservedByQuestOrQuestBeingGenerated(pawn))
                return removalHandling;
        }

        // We could also add a mutant check, but they should automatically lose their title when becoming one.

        return PawnRemovalHandling.Keep;
    }

    private enum PawnRemovalHandling
    {
        Keep,
        RemoveOnly,
        RemoveAndCleanup,
        // Released from kept-forever world pawns, but keeps its titles
        RemoveAndRelease,
    }

    [DebugAction("General", "Regenerate Hierarchy", allowedGameStates = AllowedGameStates.Playing)]
    public static void Regen()
    {
        if (Faction.OfEmpire == null)
            return;

        foreach (var pawn in Instance.TitleHolders)
        {
            if (pawn is { IsColonist: false, Dead: false, Discarded: false, SpawnedOrAnyParentSpawned: false } && Find.WorldPawns.Contains(pawn))
            {
                // If needed by a quest, just remove from permanently kept pawns
                if (QuestUtility.IsReservedByQuestOrQuestBeingGenerated(pawn))
                {
                    Find.WorldPawns.RemovePawn(pawn);
                    Find.WorldPawns.PassToWorld(pawn);
                }
                // If not needed by a quest, just discard
                else Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
            }
        }
        Instance.TitleHolders.Clear();
        Instance.InitializeTitles();
        Instance.RefreshPawns(true);
    }

    [DebugAction("General", "Log Hierarchy", allowedGameStates = AllowedGameStates.Playing)]
    public static void DebugLog()
    {
        if (Faction.OfEmpire == null)
            return;

        var empire = Faction.OfEmpire;
        Log.Message("-------- Hierarchy --------");
        foreach (var title in Enumerable.Reverse(Titles))
        {
            var pawns = Instance.TitleHolders.Where(p => p.royalty.GetCurrentTitle(empire) == title).ToList();
            Log.Message($"---- {title.GetLabelCapForBothGenders()} ({pawns.Count}):");
            foreach (var pawn in pawns) Log.Message($"  {pawn.Name.ToStringFull} ({pawn.Faction.Name}): {pawn.royalty.GetFavor(empire)} honor");
        }

        Log.Message($"Total: {Instance.TitleHolders.Count}");
    }
}
