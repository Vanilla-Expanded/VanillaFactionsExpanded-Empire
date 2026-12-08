using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace VFEEmpire.HarmonyPatches;

//Tells deserter raids (LordJob_KillRoyalty) that a noble went down or died, for Trigger_RoyaltyDeadOrDowned.
//This used to be a global signal sent for every pawn whose health state changed. It reached every lord and the quest
//manager, and counted toward the signal manager's per-frame cap, for what only those raids listen to.
[HarmonyPatch(typeof(Pawn_HealthTracker))]
public static class Patch_StateChange
{
    public const string TAG = "PawnStateChange";

    //Only these can make the trigger fire: a pawn getting up or coming back only adds a noble who's still standing
    [HarmonyPatch("MakeDowned")]
    [HarmonyPostfix]
    public static void MakeDowned_Postfix(PawnHealthState ___healthState, Pawn ___pawn) => Notify(___healthState, ___pawn);

    [HarmonyPatch(nameof(Pawn_HealthTracker.SetDead))]
    [HarmonyPostfix]
    public static void SetDead_Postfix(PawnHealthState ___healthState, Pawn ___pawn) => Notify(___healthState, ___pawn);

    private static void Notify(PawnHealthState state, Pawn pawn)
    {
        //The trigger only looks at pawns with an Empire title, so nobody else changes its result
        if (pawn?.royalty == null || Faction.OfEmpire == null || !pawn.royalty.HasAnyTitleIn(Faction.OfEmpire))
            return;

        Signal? signal = null;
        //Every map, not only the pawn's: a pawn being killed can be despawned before its corpse is spawned. Each
        //trigger checks its own map. Backwards, in case a transition removes a lord.
        foreach (var map in Find.Maps)
        {
            var lords = map.lordManager.lords;
            for (var i = lords.Count - 1; i >= 0; i--)
                if (lords[i].LordJob is LordJob_KillRoyalty)
                    lords[i].Notify_SignalReceived(signal ??= new Signal(TAG, pawn.Named("PAWN"), state.Named("STATE")));
        }
    }
}
