using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using VEF.Utils;
using Verse;
using Verse.AI.Group;

namespace VFEEmpire;

public static class EmpireUtility
{
    private static readonly List<Pawn> colonistsWithTitle = new();
    private static readonly HashSet<PawnKindDef> deserterKinds = new() { VFEE_DefOf.VFEE_Deserter };

    private static readonly List<ExtraFaction> tempExtraFactions = new();
    public static Faction Deserters => Find.FactionManager.FirstFactionOfDef(VFEE_DefOf.VFEE_Deserters);

    public static bool IsDeserter(this Pawn pawn) => deserterKinds.Contains(pawn.kindDef);
    public static bool IsDeserter(this PawnKindDef pawnKind) => deserterKinds.Contains(pawnKind);
    public static void RegisterDeserter(PawnKindDef kind) => deserterKinds.Add(kind);

    public static RoyalTitleDefExtension Ext(this RoyalTitleDef def) => def.GetModExtension<RoyalTitleDefExtension>();

    public static MapComponent_RoyaltyTracker RoyaltyTracker(this Map map) => FastMapComp<MapComponent_RoyaltyTracker>.Get(map);

    public static Pawn GenerateNoble(RoyalTitleDef titleDef)
    {
        var empire = Faction.OfEmpire;
        //See if theres an existing pawn to grab instead of creating new one
        var existing = QuestGen_Pawns.ExistingUsablePawns(new()
        {
            mustBeOfFaction = Faction.OfEmpire,
            mustBeWorldPawn = true,
            mustHaveRoyalTitleInCurrentFaction = true,
            seniorityRange = new(titleDef.seniority, titleDef.seniority)
        });
        if (!existing.EnumerableNullOrEmpty() && Rand.Bool) return existing.RandomElement();
        var pawnKind = DefDatabase<PawnKindDef>.AllDefsListForReading.FirstOrDefault(x => x.titleRequired == titleDef);
        if (pawnKind == null) pawnKind = PawnKindDefOf.Empire_Common_Lodger;
        var forbidTrait = new List<TraitDef> { VFEE_DefOf.NaturalMood }; //No mood affecting trait its messy either way
        var genRequest = new PawnGenerationRequest(pawnKind, empire, canGeneratePawnRelations: false, fixedTitle: titleDef, prohibitedTraits: forbidTrait,
            allowAddictions: false);
        var pawn = PawnGenerator.GeneratePawn(genRequest);
        Find.WorldPawns.PassToWorld(pawn);
        return pawn;
    }

    public static IEnumerable<Pawn> AllColonistsWithTitle() => colonistsWithTitle;

    // Called when a new Game is created (new game or load), so the previous game's pawns aren't kept in memory or matched
    // against the new game's pawns, which can share their IDs.
    public static void ClearColonistsWithTitle() => colonistsWithTitle.Clear();

    public static void Notify_TitlesChanged(Pawn p)
    {
        colonistsWithTitle.Remove(p);
        if (p.IsColonistWithTitle())
            colonistsWithTitle.Add(p);
    }

    public static void Notify_ColonistsChanged()
    {
        colonistsWithTitle.Clear();
        colonistsWithTitle.AddRange(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.Where(IsColonistWithTitle));
    }

    private static bool IsColonistWithTitle(this Pawn p) =>
        p.royalty != null && p.royalty.HasAnyTitleIn(Faction.OfEmpire) && p.IsColonist && !p.Dead && !p.IsPrisoner && !p.IsSlave && !p.IsQuestLodger();

    public static TerrorismLord Terrorism(this Lord lord) => FastMapComp<MapComponent_Terrorism>.Get(lord.lordManager?.map)?.GetTerrorismFor(lord);

    public static void SendApertif(this Map map)
    {
        var stack = ThingMaker.MakeThing(VFEE_DefOf.VFEE_Aperitif);
        stack.stackCount = Rand.Range(3, 12);
        DropPodUtility.DropThingsNear(DropCellFinder.TradeDropSpot(map), map, new[] { stack }, canRoofPunch: false, forbid: false, faction: Faction.OfEmpire);
        Messages.Message("VFEE.GotDrug".Translate(Faction.OfEmpire.Name), MessageTypeDefOf.PositiveEvent);
    }
}

public class FactionExtension_Deserters : DefModExtension
{
    public bool canSendDeserters = true;
    public PawnKindDef deserterKind;
}
