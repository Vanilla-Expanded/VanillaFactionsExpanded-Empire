using RimWorld;
using Verse;

namespace VFEEmpire;

public class CompResearchRefresh : ThingComp
{
    public CompProperties_ResearchRefresh Props => (CompProperties_ResearchRefresh)props;

    public override void CompTick()
    {
        base.CompTick();
        var props = Props;
        if (parent.holdingOwner?.Owner is not Pawn_ApparelTracker { pawn: { CurJobDef: { } job, needs: { } needs } }
            || props.jobs.NullOrEmpty() || !props.jobs.Contains(job))
            return;

        if (props.joyKind != null && props.joyGainPerHour > 0f && needs.joy is { } joy)
        {
            //Bring the tolerance back to 0 before each gain. Vanilla adds amount * 0.65 to the tolerance, so this takes off
            //exactly what's there. A fixed -1 / 0.65 took off 1 per tick with nothing to stop it below 0 until the next need
            //interval, and since the joy factor is 1 - tolerance, joy filled up almost at once
            if (props.removeJoyTolerance)
                joy.tolerances.Notify_JoyGained(-joy.tolerances[props.joyKind] / 0.65f, props.joyKind);
            joy.GainJoy(props.joyGainPerHour / GenDate.TicksPerHour, props.joyKind);
        }

        if (props.restEffectiveness > 0f)
            needs.rest?.TickResting(props.restEffectiveness);
    }
}
