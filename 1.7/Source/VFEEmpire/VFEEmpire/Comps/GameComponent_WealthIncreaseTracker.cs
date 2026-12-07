using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace VFEEmpire;

public class GameComponent_WealthIncreaseTracker : GameComponent
{
    public static GameComponent_WealthIncreaseTracker Instance;

    public Dictionary<IIncidentTarget, float> LastWealth = new();
    private List<IIncidentTarget> tmpIncidentWealth = new();
    private List<float> tmpWealth = new();

    public Dictionary<IIncidentTarget, int> TicksTillIncident = new();
    private List<IIncidentTarget> tmpIncidentTick = new();
    private List<int> tmpTick = new();

    public GameComponent_WealthIncreaseTracker(Game game) => Instance = this;

    public override void GameComponentTick()
    {
        base.GameComponentTick();
        //Removed maps and destroyed caravans stay in both dictionaries otherwise, and keep a whole map in memory
        if (Find.TickManager.TicksGame % GenDate.TicksPerDay == 21517)
            RemoveInvalidTargets();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        //A removed map is saved by its ID with nothing to resolve it to, and a destroyed caravan as null, so they're dropped
        //first. Both used to load as null keys.
        if (Scribe.mode == LoadSaveMode.Saving)
            RemoveInvalidTargets();

        //Saves made before this still carry them. The game skips null keys either way, so only the error goes.
        Scribe_Collections.Look(ref LastWealth, "lastWealth", LookMode.Reference, LookMode.Value, ref tmpIncidentWealth, ref tmpWealth, logNullErrors: false);
        Scribe_Collections.Look(ref TicksTillIncident, "ticksTillIncident", LookMode.Reference, LookMode.Value, ref tmpIncidentTick, ref tmpTick, logNullErrors: false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            LastWealth ??= new();
            TicksTillIncident ??= new();
        }
    }

    private void RemoveInvalidTargets()
    {
        LastWealth.RemoveAll(kv => !IsValidTarget(kv.Key));
        TicksTillIncident.RemoveAll(kv => !IsValidTarget(kv.Key));
    }

    //Not checked against Storyteller.AllIncidentTargets: it refills one shared list, which the storyteller may be going
    //through at the time
    private static bool IsValidTarget(IIncidentTarget target) => target switch
    {
        null => false,
        Map map => Find.Maps.Contains(map),
        WorldObject worldObject => !worldObject.Destroyed,
        World world => world == Find.World,
        _ => true
    };
}
