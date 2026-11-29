using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace VFEEmpire;

public static class WaltzFailConditions
{
	//The dance jobs end on a toil that never completes, and wait for the ball to interrupt them. When the ball ends,
	//colonists are taken out of the lord first, which only clears their duty (Lord.RemovePawn), and the ball then
	//re-checks only the pawns it still owns. So a colonist dancer kept dancing alone until something else took them
	//off it. This ends the job as soon as the pawn isn't in a running ball any more.
	//It also replaces FailOnDowned for the partner, which throws once the partner is null: a dead partner comes back
	//as null after loading a save.
	public static T FailOnDanceOver<T>(this T f, TargetIndex partnerInd) where T : IJobEndable
	{
		f.AddEndCondition(() =>
		{
			var actor = f.GetActor();
			if (actor.GetLord()?.LordJob is not LordJob_GrandBall { danceStarted: true, danceFinished: false })
				return JobCondition.Incompletable;
			//Not checking Spawned: the dipped partner is carried during the dip
			if (actor.jobs.curJob.GetTarget(partnerInd).Thing is not Pawn { Dead: false, Downed: false })
				return JobCondition.Incompletable;
			return JobCondition.Ongoing;
		});
		return f;
	}
}