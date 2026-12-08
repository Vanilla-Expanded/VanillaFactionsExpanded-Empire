using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace VFEEmpire;

public class GameComponent_Empire : GameComponent
{
    public static GameComponent_Empire Instance;

    [Obsolete($"Use {nameof(ArtUtility)}.{nameof(ArtUtility.ArtCreator)}")]
    public Dictionary<ThingWithComps, Pawn> artCreator = new(); //Only used for backwards compatibility

    [Obsolete($"Use {nameof(RoyalGossipUtility)}.{nameof(RoyalGossipUtility.LastRoyalGossipTick)} instead")]
    public Dictionary<Pawn, int> LastRoyalGossipTick = new(); //Only used for backwards compatibility
    private int checkTick;
    private Faction deserter;
    private List<Pawn> keysList;
    private List<Pawn> tmpPawn = new();
    private List<ThingWithComps> tmpThings = new();

    private List<int> valuesList;
    public GameComponent_Empire(Game game)
    {
        Instance = this;
        EmpireTitleUtility.ClearFavorCache();
        EmpireUtility.ClearColonistsWithTitle();
    }

    public Faction Deserter => deserter ??= Find.FactionManager.FirstFactionOfDef(InternalDefOf.VFEE_Deserters);


    //For tracking if deserters should be hostile
    public override void GameComponentTick()
    {
        base.GameComponentTick();
        if (Find.TickManager.TicksGame > checkTick)
        {
            checkTick = Find.TickManager.TicksGame + 6000; //0 reason to check it often
            //Checked after the interval is set: Deserter isn't cached while the faction is missing, so it was looked up
            //every tick. A game can also have no Empire.
            if (Deserter == null || Faction.OfEmpire == null) return;
            var hostileEmpire = Faction.OfEmpire.HostileTo(Faction.OfPlayer);
            var hostileDeserter = Deserter.HostileTo(Faction.OfPlayer);
            EmpireUtility.Notify_ColonistsChanged();
            var hasTitle = EmpireUtility.AllColonistsWithTitle().Any();
            if ((hostileEmpire && hostileDeserter) || (hostileDeserter && !hasTitle))
                Faction.OfPlayer.SetRelationDirect(Deserter, FactionRelationKind.Neutral, false);
            if (!hostileEmpire && !hostileDeserter && hasTitle) Faction.OfPlayer.SetRelationDirect(Deserter, FactionRelationKind.Hostile, false);
        }
    }

    public override void StartedNewGame()
    {
        base.StartedNewGame();
        EmpireUtility.Notify_ColonistsChanged();
    }

    public override void LoadedGame()
    {
        base.LoadedGame();
        EmpireUtility.Notify_ColonistsChanged();
        LongEventHandler.ExecuteWhenFinished(QuestPart_Ascension.ReplaceOldOffers);
        LongEventHandler.ExecuteWhenFinished(HarmonyPatches.Patch_GenerateBestowingCeremonyQuest.EndEmptyQuests);
    }

#pragma warning disable CS0618 // Type or member is obsolete
    public override void ExposeData()
    {
        base.ExposeData();
        //A destroyed thing is saved as a null reference, and each null key is an error on load. The Empire's
        //soldiers, traders and lodgers gossip too, and once they leave the map the game discards them sooner
        //or later; art gets burned, smashed or torn down. Neither entry can be used again, so drop them first.
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            LastRoyalGossipTick.RemoveAll(x => x.Key.Destroyed);
            artCreator.RemoveAll(x => x.Key.Destroyed);
        }

        //Saves made before this still carry null keys. The game skips them either way, so only the error
        //goes, as vanilla does for pregnancyApproaches.
        Scribe_Collections.Look(ref LastRoyalGossipTick, "lastRoyalGossipTick", LookMode.Reference, LookMode.Value, ref keysList, ref valuesList, logNullErrors: false);
        Scribe_Collections.Look(ref artCreator, "artCreator", LookMode.Reference, LookMode.Reference, ref tmpThings, ref tmpPawn, logNullErrors: false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            if (LastRoyalGossipTick != null)
            {
                foreach (var (pawn, tick) in LastRoyalGossipTick)
                    pawn?.royalty?.LastRoyalGossipTick() = tick;

                LastRoyalGossipTick.Clear();
            }

            if (artCreator != null)
            {
                foreach (var (art, pawn) in artCreator)
                    art?.GetComp<CompArt>()?.ArtCreator() = pawn;

                artCreator.Clear();
            }
        }
    }
#pragma warning restore CS0618 // Type or member is obsolete
}
