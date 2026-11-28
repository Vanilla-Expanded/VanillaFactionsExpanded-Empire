using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace VFEEmpire.HarmonyPatches;

//Vanilla quiets the game's music when the camera is close to an instrument being played, a music source, or a ritual's
//ambience. The grand ball and parade play their music through their own sustainer, which vanilla doesn't know about, so
//both kept playing at full volume on top of each other when zoomed in, which drowns out the ritual sustainers.
[HarmonyPatch(typeof(MusicManagerPlay), "UpdateMusicFadeout")]
public static class Patch_MusicManagerPlay_UpdateMusicFadeout
{
    private static readonly AccessTools.FieldRef<MusicManagerPlay, float> musicOverridenFadeFactor =
        AccessTools.FieldRefAccess<MusicManagerPlay, float>("musicOverridenFadeFactor");

    // private delegate float GetFadeFactorDelegate(MusicManagerPlay instance, Vector3 pos, FloatRange soundRange, Camera camera);

    //Open instance delegate to the private vanilla method, so other mods' patches to it apply to the ball and parade too
    private static readonly Func<MusicManagerPlay, Vector3, FloatRange, Camera, float> getFadeFactor =
        AccessTools.MethodDelegate<Func<MusicManagerPlay, Vector3, FloatRange, Camera, float>>(AccessTools.Method(typeof(MusicManagerPlay), "GetFadeFactor"));

    [HarmonyPostfix]
    public static void Postfix(MusicManagerPlay __instance)
    {
        //Same conditions vanilla checks before applying its own fade, otherwise it resets the factor to 1
        var map = Find.CurrentMap;
        if (map == null || WorldRendererUtility.WorldSelected || Find.TickManager.Paused) return;

        var camera = Find.Camera;
        if (camera == null) return;
        ref var factor = ref musicOverridenFadeFactor(__instance);
        var lords = map.lordManager.lords;
        for (var i = 0; i < lords.Count; i++)
        {
            var music = lords[i].LordJob switch
            {
                // LordJob_GrandBall ball => ball.music,
                LordJob_Parade parade => parade.music,
                _ => null
            };
            if (music == null || music.Ended || music.def.subSounds.NullOrEmpty()) continue;

            var fade = getFadeFactor(__instance, music.info.Maker.CenterVector3, music.def.subSounds[0].distRange, camera);
            if (fade < factor) factor = fade;
        }
    }
}
