using HarmonyLib;
using RimWorld;
using Verse;

namespace VFEEmpire.HarmonyPatches;

[HarmonyPatch(typeof(CompArt))]
[HarmonyPatch(nameof(CompArt.PostExposeData))]
public class CompArt_PostExposeData
{
    [HarmonyPostfix]
    public static void Postfix(CompArt __instance)
    {
        Scribe_References.Look(ref __instance.ArtCreator(), "VFEE_ArtCreator");
    }
}