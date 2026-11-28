using System;
using RimWorld;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace VFEEmpire
{
	public class JobGiver_PlayInstrument : ThinkNode_JobGiver
	{


		protected override Job TryGiveJob(Pawn pawn)
		{
			if (pawn.GetLord()?.LordJob is not LordJob_GrandBall { danceStarted: true, danceFinished: not true } dance) { return null; }
			var instruments = dance.BallRoom.ContainedAndAdjacentThings.Where(x => x is Building_MusicalInstrument);
            if (!instruments.Any()) { return null; }

			//InstrumentAccessible rejects any instrument being played, including the one this pawn is playing. Every
			//CheckForJobOverride the ball sends would then swap the pawn to the idle fallback and back again, starting and
			//stopping the instrument. Returning the same instrument keeps the current job, since vanilla treats it as a
			//continuation.
			Building_MusicalInstrument instrument = null;
			if (pawn.CurJobDef == JobDefOf.Play_MusicalInstrument && pawn.CurJob.targetA.Thing is Building_MusicalInstrument playing
			    && instruments.Contains(playing))
				instrument = playing;
			instrument ??= instruments.FirstOrDefault(x => GatheringWorker_Concert.InstrumentAccessible(x as Building_MusicalInstrument, pawn)) as Building_MusicalInstrument;
			if (instrument == null)
			{
				return null;
			}
			Job job = JobMaker.MakeJob(JobDefOf.Play_MusicalInstrument, instrument, instrument.InteractionCell);
			job.doUntilGatheringEnded = true;
			//The play toil lasts expiryInterval ticks when doUntilGatheringEnded is set. TicksLeft is 0 from the
			//ball's duration until the dance gets back to its first stage and actually ends, and a 0 tick job
			//ended and restarted every tick. StopDance and the lord's next toil take the pawn off the instrument
			//when the ball ends, so a minimum length here doesn't keep them playing past it.
			job.expiryInterval = Mathf.Max(dance.TicksLeft, GenDate.TicksPerHour);
			return job;
		}


	}
}
