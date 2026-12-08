using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using VFEEmpire.HarmonyPatches;

namespace VFEEmpire;

public class TerrorismLord_Bomb : TerrorismLord
{
    public override void Notify_LordToilStarted(LordToil toil)
    {
        base.Notify_LordToilStarted(toil);
        if (toil is LordToil_ExitMap or LordToil_ExitMapTraderFighting or LordToil_ExitMapAndEscortCarriers)
            foreach (var pawn in Deserters)
            {
                pawn.SetFaction(EmpireUtility.Deserters);

                bool Validator(IntVec3 c) =>
                    GenConstruct.CanPlaceBlueprintAt(VFEE_DefOf.VFEE_Bomb, c, Rot4.South, Parent.Map) && pawn.CanReach(c, PathEndMode.Touch, Danger.Some);

                if (!(Parent.Map.areaManager.Home.ActiveCells.Where(Validator)
                       .TryRandomElementByWeight(c => 1f / c.DistanceTo(pawn.Position), out var cell) || RCellFinder.TryFindRandomCellNearWith(
                        WanderUtility.GetColonyWanderRoot(pawn), Validator, Parent.Map, out cell, 25) || RCellFinder.TryFindRandomCellNearTheCenterOfTheMapWith(
                        Validator, Parent.Map, out cell)))
                    cell = CellFinder.RandomNotEdgeCell(25, Parent.Map);
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(VFEE_DefOf.VFEE_PlaceBomb, cell), JobTag.UnspecifiedLordDuty);
            }
    }
}

public class TerrorismLord_Assassination : TerrorismLord
{
    public override void Notify_TriggerSignal(TriggerSignal signal)
    {
        base.Notify_TriggerSignal(signal);
        if (signal.type == TriggerSignalType.Memo && signal.memo == "TravelArrived")
        {
            //The colonists may all have left the map by the time the group arrives.
            //The deserters then stay with the group instead.
            var target = Parent.Map.mapPawns.FreeColonistsSpawned
               .MaxByWithFallback(pawn => pawn?.royalty?.GetCurrentTitle(Faction.OfEmpire)?.seniority ?? 0);
            if (target == null) return;
            var deserters = Deserters;
            Parent.RemovePawns(deserters);
            Patch_Lords.IgnoreNext();
            LordMaker.MakeNewLord(Parent.faction, new LordJob_Assassinate(target, EmpireUtility.Deserters), Parent.Map, deserters);
        }
    }
}

public class TerrorismLord_Poisoning : TerrorismLord
{
    public override void Notify_LordToilStarted(LordToil toil)
    {
        base.Notify_LordToilStarted(toil);
        if (toil is LordToil_ExitMap or LordToil_ExitMapTraderFighting or LordToil_ExitMapAndEscortCarriers)
        {
            var meals = TerrorismWorker_Poisoning.GetMeals(Parent.Map).ToList();
            foreach (var pawn in Deserters)
            {
                pawn.SetFaction(EmpireUtility.Deserters);
                if (meals.Where(t => pawn.CanReach(t, PathEndMode.Touch, Danger.Some)).TryRandomElement(out var meal))
                {
                    meals.Remove(meal);
                    pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(VFEE_DefOf.VFEE_PoisonMeal, meal), JobTag.UnspecifiedLordDuty);
                }
                else
                    pawn.mindState.duty = new PawnDuty(DutyDefOf.ExitMapBest);
            }
        }
    }
}
