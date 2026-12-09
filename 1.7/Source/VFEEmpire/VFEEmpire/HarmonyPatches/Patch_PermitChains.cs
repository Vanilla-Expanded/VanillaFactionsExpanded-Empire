using HarmonyLib;
using RimWorld;
using Verse;

namespace VFEEmpire.HarmonyPatches;

//Vanilla permit chains are at most 2 permits long, so vanilla only looks one step back when checking whether a permit was
//already taken as part of an upgrade. This mod adds longer chains, so these checks have to follow the whole chain.
[HarmonyPatch]
public static class Patch_PermitChains
{
    //Used by pawn generation, so generated pawns don't buy a permit they already hold an upgrade of
    [HarmonyPatch(typeof(RoyalTitlePermitDef), nameof(RoyalTitlePermitDef.IsPrerequisiteOfHeldPermit))]
    [HarmonyPostfix]
    public static void IsPrerequisiteOfHeldPermit_Postfix(RoyalTitlePermitDef __instance, Pawn pawn, Faction faction, ref bool __result)
    {
        if (!__result)
            __result = __instance.IsInChainOfHeldPermit(pawn, faction);
    }

    //Vanilla's permit card, which decides whether the permit can be accepted
    [HarmonyPatch(typeof(PermitsCardUtility), "PermitUnlocked")]
    [HarmonyPostfix]
    public static void PermitUnlocked_Postfix(RoyalTitlePermitDef permit, Pawn pawn, ref bool __result)
    {
        if (!__result && PermitsCardUtility.selectedFaction != null)
            __result = permit.IsInChainOfHeldPermit(pawn, PermitsCardUtility.selectedFaction);
    }
}
