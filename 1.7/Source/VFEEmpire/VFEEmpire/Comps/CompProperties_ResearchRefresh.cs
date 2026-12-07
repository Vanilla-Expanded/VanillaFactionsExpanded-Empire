using System.Collections.Generic;
using RimWorld;
using Verse;

namespace VFEEmpire;

public class CompProperties_ResearchRefresh : CompProperties
{
    //Jobs the wearer has to be doing for the apparel to work
    public List<JobDef> jobs;

    //Joy gained while doing one of the jobs. No joy is gained without a kind or with a rate of 0
    public JoyKindDef joyKind;
    public float joyGainPerHour;

    //Keeps the tolerance for joyKind at 0 while doing one of the jobs, so the joy never wears off
    public bool removeJoyTolerance;

    //Rest gained while doing one of the jobs, as if resting with this effectiveness. 0 gives no rest
    public float restEffectiveness;

    public CompProperties_ResearchRefresh() => compClass = typeof(CompResearchRefresh);

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (var error in base.ConfigErrors(parentDef)) yield return error;

        if (jobs.NullOrEmpty()) yield return $"{nameof(jobs)} is empty, so the comp does nothing";
        if (joyGainPerHour > 0f && joyKind == null) yield return $"{nameof(joyGainPerHour)} is set, but {nameof(joyKind)} is null";
    }
}
