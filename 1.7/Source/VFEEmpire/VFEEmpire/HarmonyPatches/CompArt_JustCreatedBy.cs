using HarmonyLib;
using RimWorld;
using Verse;

namespace VFEEmpire.HarmonyPatches;

//Alright I said this was a bit much for such a little thing. But multiple places of needing to do tagged string compares is so awful that just no.
[HarmonyPatch(typeof(CompArt))]
[HarmonyPatch("JustCreatedBy")]
public static class CompArt_JustCreatedBy_Patch
{
    [HarmonyPostfix]
    public static void Postfix(CompArt __instance,Pawn pawn)
    {
        if (__instance.CanShowArt)
            __instance.ArtCreator() = pawn;
    }
}
