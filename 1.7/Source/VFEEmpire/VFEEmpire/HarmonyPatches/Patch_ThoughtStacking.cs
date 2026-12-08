using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace VFEEmpire.HarmonyPatches;

[HarmonyPatch]
public static class Patch_ThoughtStacking
{
    [HarmonyTargetMethods]
    public static IEnumerable<MethodInfo> TargetMethods()
    {
        yield return AccessTools.Method(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory),
            new[] { typeof(Thought_Memory), typeof(Pawn) });
        yield return AccessTools.Method(typeof(Thought_Memory), nameof(Thought_Memory.TryMergeWithExistingMemory));
    }

    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var stackLimit = AccessTools.Field(typeof(ThoughtDef), nameof(ThoughtDef.stackLimit));
        var pawn = AccessTools.Field(original.DeclaringType, "pawn");
        foreach (var instruction in instructions)
            if (instruction.LoadsField(stackLimit))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, pawn);
                yield return CodeInstruction.Call(typeof(Patch_ThoughtStacking), nameof(GetStackLimit));
            }
            else
                yield return instruction;
    }

    //Runs for each memory gained. Almost no thought can be made stackable, so most calls end at the first lookup.
    public static int GetStackLimit(ThoughtDef def, Pawn pawn)
    {
        if (!HediffCompProperties_MakeThoughtsStackeable.HediffsMakingStackable.TryGetValue(def, out var hediffDefs))
            return def.stackLimit;

        //Usually a single hediff, and HasHediff only compares the pawn's hediff defs
        var hediffSet = pawn?.health?.hediffSet;
        if (hediffSet != null)
            for (var i = 0; i < hediffDefs.Count; i++)
                if (hediffSet.HasHediff(hediffDefs[i]))
                    return 9999;

        return def.stackLimit;
    }
}
