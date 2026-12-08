using HarmonyLib;
using Verse;
using Verse.AI.Group;
using VEF.Utils;

namespace VFEEmpire.HarmonyPatches;

[HarmonyPatch]
public static class Patch_Lords
{
    //Set by IgnoreNext, and read and reset by the next MakeNewLord as soon as it starts
    private static bool ignoreNext;

    //Above 0 while a terrorism lord's callback runs. Lords it creates aren't checked for terrorism. A counter rather than
    //a bool, since the callbacks nest: a callback that creates a lord runs GotoToil's callback before it returns, and a
    //bool reset there turned checks back on for the rest of the outer callback, IgnoreNext included.
    private static int callbackDepth;

    public static void IgnoreNext() => ignoreNext = true;

    [HarmonyPatch(typeof(LordMaker))]
    [HarmonyPatch(nameof(LordMaker.MakeNewLord))]
    [HarmonyPrefix]
    public static void MakeNewLord_Prefix(out bool __state)
    {
        //Read here rather than in the postfix: MakeNewLord already runs GotoToil, and any lord made from there would
        //take the flag first
        __state = ignoreNext;
        ignoreNext = false;
    }

    [HarmonyPatch(typeof(LordMaker))]
    [HarmonyPatch(nameof(LordMaker.MakeNewLord))]
    [HarmonyPostfix]
    public static void MakeNewLord_Postfix(Map map, Lord __result, bool __state)
    {
        if (__state || callbackDepth > 0 || __result == null) return;
        FastMapComp<MapComponent_Terrorism>.Get(map)?.Notify_LordCreated(__result);
    }

    [HarmonyPatch(typeof(LordManager))]
    [HarmonyPatch(nameof(LordManager.RemoveLord))]
    [HarmonyPostfix]
    public static void RemoveLord_Prefix(LordManager __instance, Lord oldLord)
    {
        FastMapComp<MapComponent_Terrorism>.Get(__instance.map)?.Notify_LordDestroyed(oldLord);
    }

    [HarmonyPatch(typeof(Lord))]
    [HarmonyPatch("CheckTransitionOnSignal")]
    [HarmonyPostfix]
    public static void CheckTransitionOnSignal_Postfix(Lord __instance, TriggerSignal signal)
    {
        if (__instance.Terrorism() is not { } terrorism) return;
        callbackDepth++;
        try
        {
            terrorism.Notify_TriggerSignal(signal);
        }
        finally
        {
            //Or an exception in the callback would turn terrorism off until the game restarts
            callbackDepth--;
        }
    }

    [HarmonyPatch(typeof(Lord))]
    [HarmonyPatch(nameof(Lord.GotoToil))]
    [HarmonyPostfix]
    public static void GotoToil_Postfix(Lord __instance, LordToil newLordToil)
    {
        if (__instance.Terrorism() is not { } terrorism) return;
        callbackDepth++;
        try
        {
            terrorism.Notify_LordToilStarted(newLordToil);
        }
        finally
        {
            callbackDepth--;
        }
    }
}
