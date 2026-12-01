using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace VFEEmpire;

public class WorldComponent_Vassals : WorldComponent
{
    public static WorldComponent_Vassals Instance;
    private List<Settlement> keys;

    private Dictionary<Settlement, TitheInfo> titheInfo = new();
    private List<TitheInfo> values;

    public WorldComponent_Vassals(World world) : base(world) => Instance = this;

    public IEnumerable<TitheInfo> AllPossibleVassals => world.worldObjects.Settlements.Where(s => s.Faction == Faction.OfEmpire).Select(GetTitheInfo);

    public TitheInfo GetTitheInfo(Settlement settlement)
    {
        if (settlement == null) return null;
        if (titheInfo.TryGetValue(settlement, out var info)) return info;
        var type = DefDatabase<TitheTypeDef>.AllDefs.RandomElement();
        info = new()
        {
            Lord = null,
            DaysSinceDelivery = 0,
            Setting = type.deliveryDays == null ? TitheSetting.Never : TitheSetting.Special,
            Speed = Enum.GetValues(typeof(TitheSpeed)).Cast<TitheSpeed>().RandomElementByWeight(VassalUtility.Commonality),
            Type = type,
            Settlement = settlement
        };
        titheInfo.Add(settlement, info);
        return info;
    }

    public IEnumerable<TitheInfo> AllVassalsOf(Pawn pawn) => titheInfo.Values.Where(info => info.Lord == pawn);

    public void ReleaseAllVassalsOf(Pawn pawn)
    {
        foreach (var (_, info) in titheInfo)
            if (info.Lord == pawn)
            {
                info.Lord = null;
                info.DaysSinceDelivery = 0;
                if (info.Setting.IsSpecial())
                    info.Setting = TitheSetting.Special;
                else
                    info.Setting = TitheSetting.Never;
            }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        // Destroyed settlements are saved as null references, which would be null keys (and errors) when loading
        if (Scribe.mode == LoadSaveMode.Saving)
            RemoveDestroyedSettlements();

        Scribe_Collections.Look(ref titheInfo, nameof(titheInfo), LookMode.Reference, LookMode.Deep, ref keys, ref values);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            titheInfo ??= new();
    }

    private void RemoveDestroyedSettlements() => titheInfo.RemoveAll(kv => kv.Key is not { Destroyed: false } || kv.Value?.Settlement is not { Destroyed: false });

    public override void WorldComponentTick()
    {
        base.WorldComponentTick();
        if (Find.TickManager.TicksGame % GenDate.TicksPerDay == 13442) DoDay();
    }

    private void DoDay()
    {
        // Stop delivering tithes from settlements that no longer exist
        RemoveDestroyedSettlements();
        foreach (var (_, info) in titheInfo)
        {
            if (info.Lord == null) continue;
            info.DaysSinceDelivery++;
            if (info.Setting.IsDisabled()) continue;
            if (info.DaysSinceDelivery >= info.Setting.DeliveryDays(info))
            {
                // Only reset the days to 0 if successfully delivered.
                // Setting it to 0 would reset stockpiles (since those
                // are based on the days since last delivery), as well
                // as reset the timer on delivery of special tithes.
                if (info.Type.Worker.Deliver(info))
                    info.DaysSinceDelivery = 0;
            }
        }
    }

    [DebugAction("General", "Regenerate Vassals", allowedGameStates = AllowedGameStates.Playing, actionType = DebugActionType.Action)]
    public static void RegenerateVassals()
    {
        Instance.titheInfo.Clear();
    }

    [DebugAction("General", "Vassals: Increment 1 day")]
    public static void DoDayNow()
    {
        Instance.DoDay();
    }
}

public class TitheInfo : IExposable
{
    public int DaysSinceDelivery;
    public Pawn Lord;
    public TitheSetting Setting;
    public Settlement Settlement;
    public TitheSpeed Speed;
    public TitheTypeDef Type;

    public void ExposeData()
    {
        Scribe_Defs.Look(ref Type, "type");
        Scribe_References.Look(ref Lord, "lord");
        Scribe_References.Look(ref Settlement, "settlement");
        Scribe_Values.Look(ref Setting, "setting");
        Scribe_Values.Look(ref Speed, "speed");
        Scribe_Values.Look(ref DaysSinceDelivery, "daysSinceDelivery");
    }
}
