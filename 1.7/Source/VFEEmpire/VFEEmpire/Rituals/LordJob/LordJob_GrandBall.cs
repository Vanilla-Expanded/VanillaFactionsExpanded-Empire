using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;
using Verse.AI.Group;

namespace VFEEmpire
{


    [StaticConstructorOnStartup]
	public class LordJob_GrandBall : LordJob_Ritual, ILordJobGuestsLeaveOnShuttle
	{
		//Exposed
		private bool releasedByQuest;
		public Pawn leadNoble;
		public LocalTargetInfo target;
		public Thing shuttle;
		public string questEndedSignal;
		public bool danceStarted;
		public bool danceFinished;		
		public List<Pawn> colonistParticipants = new();
		public bool flip;		
		public Room ballRoom;
		public List<Pawn> nobles;
		public List<Pawn> dancers = new();
		public CellRect danceArea;
		public Sustainer music;
		private static List<SoundDef> tracks = new() { InternalDefOf.GrandBall_Sustainer_01, InternalDefOf.GrandBall_Sustainer_02 , InternalDefOf.GrandBall_Sustainer_03 };
		private int daMinX;
		private int daMaxX;
		private int daMinZ;
		private int daMaxZ;
		public List<IntVec3> danceFloor;
		private int stage = 0;
		private int ticksThisRotation;
		public Dictionary<Pawn, Pawn> leadPartner = new();
		private List<Pawn> tmpLeadPawn = new();
		private List<Pawn> tmpPartPawn = new();
		//JobGiver_Waltz only gives dance steps to pawns listed here, so if it's lost on load the dancers just stand
		//at their marks (or drift off to spectate) until the next round picks new start positions
		public Dictionary<Pawn, IntVec3> startPoses = new();
		private List<Pawn> tmpStartPosePawns = new();
		private List<IntVec3> tmpStartPoseCells = new();

		//Not Exposed
		private Dictionary<Pawn, List<Pawn>> dancedWith = new(); //not exposed, kind of a hassle and not worth it for effort
		//Not saved: set on loading a save from before startPoses was saved, restarts the round on the next tick
		private bool restartRound;
		public const int duration = 9000;
		public LordToil exitToil;
		public LordToil_GrandBall_Dance ballToil;
		public RitualOutcomeEffectWorker_GrandBall outcome;
		private List<Pawn> tmpHasPartner = new();		
		private Dictionary<Pawn, int> totalPresenceTmp = new();
		protected Dictionary<IntVec3, Mote> highlightedPositions = new Dictionary<IntVec3, Mote>();
		public const string MemoCeremonyStarted = "CeremonyStarted";
		private static Texture2D icon = ContentFinder<Texture2D>.Get("UI/Rituals/Ritual_GrandBall", true);

		public override int TicksLeft => Mathf.Max(duration - ticksPassed, 0);

		//Not saved: the nobles' court stimulant has been checked since the game loaded (Notify_PawnAdded gives it after that)
		private bool keptAwake;

		public LordJob_GrandBall()
		{
		}

        public override void ExposeData()
        {
            base.ExposeData();
			Scribe_References.Look(ref leadNoble, "leadNoble");
			Scribe_References.Look(ref shuttle, "shuttle");
			Scribe_TargetInfo.Look(ref target, "target");

			Scribe_Values.Look(ref danceStarted, "danceStarted");
			Scribe_Values.Look(ref danceFinished, "danceFinished");
			Scribe_Values.Look(ref stage, "stage");
			Scribe_Values.Look(ref ticksThisRotation, "ticksThisRotation");
			Scribe_Values.Look(ref questEndedSignal, "questEndedSignal");
			Scribe_Values.Look(ref flip, "flip");
			Scribe_Values.Look(ref releasedByQuest, "releasedByQuest");
			Scribe_Values.Look(ref daMinX, "daMinX");
			Scribe_Values.Look(ref daMaxX, "daMaxX");
			Scribe_Values.Look(ref daMinZ, "daMinZ");
			Scribe_Values.Look(ref daMaxZ, "daMaxZ");

			Scribe_Collections.Look(ref danceFloor, "danceFloor", LookMode.Value);
			Scribe_Collections.Look(ref nobles, "nobles", LookMode.Reference);			
			Scribe_Collections.Look(ref dancers, "dancers", LookMode.Reference);
			Scribe_Collections.Look(ref colonistParticipants, "colonistParticipants", LookMode.Reference);
			Scribe_Collections.Look(ref leadPartner, "leadPartner", LookMode.Reference,LookMode.Reference,ref tmpLeadPawn,ref tmpPartPawn);
			Scribe_Collections.Look(ref startPoses, "startPoses", LookMode.Reference, LookMode.Value, ref tmpStartPosePawns, ref tmpStartPoseCells);
			if(Scribe.mode == LoadSaveMode.PostLoadInit)
            {
				danceArea = CellRect.FromLimits(daMinX, daMinZ,daMaxX,daMaxZ);
				leadPartner ??= new();
				if (startPoses == null)
				{
					//Saved before startPoses was saved. The dancers' current marks can't be recovered, so start the round over
					startPoses = new();
					restartRound = danceStarted && !danceFinished;
				}
				//A pawn that was discarded since comes back as a null key
				startPoses.RemoveAll(x => x.Key == null);
			}
		}
        public LordJob_GrandBall(Pawn leadNoble, LocalTargetInfo targetinfo, Thing shuttle, string questEnded, Room ballRoom, List<IntVec3> danceFloor,CellRect rect)
        {
            this.leadNoble = leadNoble;
            this.target = targetinfo;
            this.shuttle = shuttle;
            this.questEndedSignal = questEnded;
            this.ballRoom = ballRoom;
            this.danceFloor = danceFloor;
			danceArea = rect;
			daMinX = rect.minX;
			daMaxX = rect.maxX;
			daMinZ = rect.minZ;
			daMaxZ = rect.maxZ;
		}

        public bool AllArrived
        {
            get
            {
				var all = true;
				foreach (var pawn in dancers)
                {
					if (!PawnTagSet(pawn, "Arrived"))
                    {
						all = false;
						break;
					}
                }
				return all;
            }
        }

		public bool AllAtStart
		{
			get
			{
				var all = true;
				foreach (var pawn in dancers)
				{
					if (!PawnTagSet(pawn, "AtStart"))
					{
						all = false;
						break;
					}
				}
				return all;
			}
		}
		//I'm too mad to explain how this got here it. WHY IS POSTLOADINIT NOT ACTUALLY POST LOAD
		public Room BallRoom
        {
            get
            {
				if(ballRoom == null)
                {
					return ballRoom = Spot.GetRoom(lord.lordManager.map);
				}
				return ballRoom;
			}
        }

		public override bool AllowStartNewGatherings => !danceStarted || danceFinished;

		public virtual DanceStages Stage => danceStages[stage];
		public override IntVec3 Spot => target.Cell;

		public override string RitualLabel => "VFEE.GrandBall.Label".Translate();

		public override StateGraph CreateGraph()
		{
			var graph = new StateGraph();
			outcome = (RitualOutcomeEffectWorker_GrandBall)InternalDefOf.VFEE_GrandBall_Outcome.GetInstance();

			var wait_ForSpawned = new LordToil_Wait();
			graph.AddToil(wait_ForSpawned);
			var moveToPlace = new LordToil_BestowingCeremony_MoveInPlace(Spot,leadNoble);
			graph.AddToil(moveToPlace);
			var wait_StartBall = new LordToil_GrandBall_Wait(leadNoble);
			graph.AddToil(wait_StartBall);
			var wait_PostBall = new LordToil_Wait();
			graph.AddToil(wait_PostBall);

			exitToil = new LordToil_EnterShuttleOrLeave(shuttle, Verse.AI.LocomotionUrgency.Walk, true, true);
			graph.AddToil(exitToil);
			ballToil = new LordToil_GrandBall_Dance(target.Cell);
			graph.AddToil(ballToil);
            //Transitions
            var removeColonists = new TransitionAction_Custom(() =>
            {
                foreach (Pawn pawn in colonistParticipants.ToList())
                {
                    lord.RemovePawn(pawn);
                    colonistParticipants.Remove(pawn);
                }
            });

            var transition_Spawned = new Transition(wait_ForSpawned, moveToPlace);
			transition_Spawned.AddTrigger(new Trigger_Custom((TriggerSignal signal) => signal.type == TriggerSignalType.Tick && lord.ownedPawns.All(x=>x.Spawned)));
			graph.transitions.Add(transition_Spawned);

			var transition_Arrived = new Transition(moveToPlace, wait_StartBall);
			transition_Arrived.AddTrigger(new Trigger_Custom((TriggerSignal signal) => signal.type == TriggerSignalType.Tick && leadNoble.Position == Spot));
			graph.transitions.Add(transition_Arrived);

			var transition_StartBall = new Transition(wait_StartBall, ballToil);
			transition_StartBall.AddTrigger(new Trigger_Memo(MemoCeremonyStarted));
			transition_StartBall.AddPostAction(new TransitionAction_Custom(() =>
			{
				QuestUtility.SendQuestTargetSignals(lord.questTags, "ritualStarted", lord.Named("SUBJECT"));				
			}
			));
			graph.transitions.Add(transition_StartBall);
			
			var transition_BallEnd = new Transition(ballToil, wait_PostBall);
			transition_BallEnd.AddPreAction(removeColonists);
			transition_BallEnd.AddTrigger(new Trigger_Memo("CeremonyFinished"));
			transition_BallEnd.AddPostAction(new TransitionAction_Custom(() => QuestUtility.SendQuestTargetSignals(lord.questTags, "CeremonyDone", lord.Named("SUBJECT"))));
			graph.transitions.Add(transition_BallEnd);

			var transition_BallInterupted = new Transition(ballToil, exitToil);
			transition_BallInterupted.AddPreAction(removeColonists);
			transition_BallInterupted.AddPreAction(new TransitionAction_Custom(() =>
            {
				StopDance("CeremonyFailed");
			}));
			transition_BallInterupted.AddTrigger(new Trigger_TickCondition(() =>
			{
				return BallRoom.PsychologicallyOutdoors || shuttle.Destroyed;
			}, 60));
			transition_BallInterupted.AddTrigger(new Trigger_PawnHarmed());
			transition_BallInterupted.AddTrigger(new Trigger_PawnLostViolently());
			//No Trigger_PawnLost(InMentalState): nobles in a mental state stay in the lord, so it only ever fired for a
			//colonist, and any colonist's break ended the ball, an untitled musician's too. Notify_PawnLost handles it
            transition_BallInterupted.AddTrigger(new Trigger_Signal(questEndedSignal));
            graph.transitions.Add(transition_BallInterupted);

			var transition_Leave = new Transition(wait_PostBall, exitToil); //Wont leave if theres still an active threat
			transition_Leave.AddPreAction(removeColonists);
			transition_Leave.AddTrigger(new Trigger_TickCondition(() =>
			{
				return !GenHostility.AnyHostileActiveThreatTo(Map,Faction.OfEmpire) || BallRoom.PsychologicallyOutdoors || shuttle.Destroyed;
			}, 60));
			transition_Leave.AddTrigger(new Trigger_PawnHarmed());
			transition_Leave.AddTrigger(new Trigger_PawnLostViolently());
			transition_Leave.AddTrigger(new Trigger_Signal(questEndedSignal));
			transition_Leave.AddTrigger(new Trigger_TicksPassed(30000));
			graph.transitions.Add(transition_Leave);

			var transition_LeaveHostile = new Transition(moveToPlace, exitToil);
			transition_LeaveHostile.AddPreAction(removeColonists);
			transition_LeaveHostile.AddSource(wait_StartBall);
			transition_LeaveHostile.AddTrigger(new Trigger_BecamePlayerEnemy());
			graph.transitions.Add(transition_LeaveHostile);

			var transition_DurationTimeOut = new Transition(wait_StartBall, exitToil);
			transition_DurationTimeOut.AddPreAction(removeColonists);
			transition_DurationTimeOut.AddTrigger(new Trigger_TicksPassed(60000));
			transition_DurationTimeOut.AddPostAction(new TransitionAction_Custom(() => QuestUtility.SendQuestTargetSignals(lord.questTags, "CeremonyTimeout", lord.Named("SUBJECT"))));
			graph.transitions.Add(transition_DurationTimeOut);
			var transition_Hurt = new Transition(moveToPlace, exitToil);
			transition_Hurt.AddPreAction(removeColonists);
			transition_Hurt.AddSource(wait_StartBall);
			transition_Hurt.AddTrigger(new Trigger_PawnHarmed());
			transition_Hurt.AddTrigger(new Trigger_PawnLostViolently());
			graph.transitions.Add(transition_Hurt);

			var transition_QuestEnd = new Transition(moveToPlace, exitToil);
			transition_QuestEnd.AddPreAction(removeColonists);
			transition_QuestEnd.AddSource(wait_StartBall);
			transition_QuestEnd.AddSource(wait_ForSpawned);
			transition_QuestEnd.AddTrigger(new Trigger_Signal(questEndedSignal));
			graph.transitions.Add(transition_QuestEnd);			
			
			return graph;
		}
		//Moved add tag to method to handle interrupt so everyone starts at the same time
		public void AtStart(Pawn pawn)
        {
			AddTagForPawn(pawn, "AtStart");
            if (AllAtStart)
            {
				InterruptDancers();
            }
        }
		public IntVec3 StartPosition(Pawn pawn)
        {
			var partner = Partner(pawn);
			bool lead = LeadPawn(pawn);
			if (startPoses.TryGetValue(pawn, out IntVec3 spot))
			{
				return spot;
			}
			if (CellFinder.TryFindRandomCellInsideWith(danceArea, (c) =>
			{
				var pCell = lead? IntVec3.North : IntVec3.South;
				pCell += c;
				int radius = danceFloor.Count >= 72 ? 2 : 1;
				CellRect personalRect = CellRect.CenteredOn(c, radius);
				CellRect partRect = CellRect.CenteredOn(pCell, radius);
				return !startPoses.Values.Any(x=>x.AdjacentToCardinal(c)) && !startPoses.Values.Any(x => x.AdjacentToCardinal(c)) && personalRect.FullyContainedWithin(danceArea) && partRect.FullyContainedWithin(danceArea);
			}, out var cell))
            {
				IntVec3 pCell = lead ? cell + IntVec3.North : cell + IntVec3.South;
				startPoses.Add(partner, pCell);
				startPoses.Add(pawn, cell);
				return cell;
            }
            if (dancers.Contains(pawn))
            {
				dancers.Remove(pawn);
            }
			return IntVec3.Invalid;
        }

		//The nobles can be kept waiting a day for the ball to start, long enough for them to collapse from exhaustion on the
		//ground. Everyone the quest brings stays awake while at the ball
		public override void Notify_PawnAdded(Pawn p)
		{
			base.Notify_PawnAdded(p);
			Hediff_CourtStimulant.KeepAwake(p);
		}

        public override void LordJobTick()
        {
			//A ball loaded from a save made before the court stimulant: its nobles joined without it
			if (!keptAwake)
			{
				foreach (var pawn in lord.ownedPawns.ListFullCopy()) Hediff_CourtStimulant.KeepAwake(pawn);
				keptAwake = true;
			}

			if (restartRound)
			{
				restartRound = false;
				if (danceStarted && !danceFinished)
				{
					stage = 0;
					ticksThisRotation = 0;
					startPoses.Clear();
					highlightedPositions.Clear();
					RemoveTags("AtStart");
					RemoveTags("Arrived");
					InterruptDancers();
				}
			}

			if (danceStarted && !danceFinished)
            {
				//music is not saved, so after a load nothing plays until something starts it again. Waiting for StageSwap
				//could leave the ball silent for a long time (it needs every dancer at their mark), so start it here.
				//This also brings it back if anything else ended it.
				if (music == null || music.Ended)
					music = tracks.RandomElement().TrySpawnSustainer(SoundInfo.InMap(target.ToTargetInfo(Map), MaintenanceType.PerTick));
				music?.Maintain();
				outcome.Tick(this, 1f);
				if (lord.ticksInToil % 60 == 0)
				{
					CheckDancersAble();
					if (danceFinished) return;
				}
				if(AllAtStart)
					ticksThisRotation++;
				//With nobody paired up AllArrived is always true, which would swap stages (and maybe the track) every tick
				if (ticksThisRotation > 300 || (dancers.Count > 0 && AllArrived))
				{
					StageSwap();
				}
				ticksPassed++;
			}
			foreach (KeyValuePair<IntVec3, Mote> highlightedPosition in highlightedPositions)
				highlightedPosition.Value.Maintain();
            if (lord.ownedPawns.Count == 0)
            {
                Map.lordManager.RemoveLord(lord);
                if (music is { Ended: false })
                    music.End();
            }
            else GuestShuttleUtility.TickReleasedLord(lord);
        }

		//A noble in a mental state (an Alzheimer's confused wander, for example) or downed ignores their duty, so they'd
		//never reach their mark. Each round waits for every dancer to be at theirs, so their partner and everyone else
		//would stand at their marks until they recovered, which can take longer than the whole ball.
		//The ball's nobles are never removed from the lord for this (ShouldRemovePawn), so it's handled here
		public static bool CanDance(Pawn pawn) => pawn is { Spawned: true, Dead: false, Downed: false, InMentalState: false };

		private void CheckDancersAble()
		{
			//Someone dancing can't anymore, or enough nobles are sitting out (recovered, or left without a partner) to
			//make a new pair: start the round over with new partners
			if (dancers.Any(x => !CanDance(x)) || nobles.Count(x => CanDance(x) && !dancers.Contains(x)) >= 2)
			{
				ToTopOfDance();
				if (danceFinished) return;
				InterruptDancers();
			}
		}

        public void SetPartners()
		{
			var pawns = nobles.Where(CanDance).InRandomOrder().ToList();
			leadPartner.Clear();
			tmpHasPartner.Clear();
			foreach (var pawn in pawns.ToList())
			{
                if (tmpHasPartner.Contains(pawn)) { continue; }
				if (dancedWith.TryGetValue(pawn, out var pastPartners))
				{
					if (pastPartners.Count >= pawns.Except(pawn).Count())
                    {
						pastPartners.Clear();
					}
				}
				foreach (var partner in pawns.Except(tmpHasPartner).Except(pawn))
				{
					if ((pastPartners.NullOrEmpty() || !pastPartners.Contains(partner)) && !tmpHasPartner.Contains(partner))
                    {
						leadPartner.Add(pawn, partner);
						DancedWith(pawn, partner);
						DancedWith(partner, pawn);
						tmpHasPartner.Add(pawn);
						tmpHasPartner.Add(partner);
						break;
					}
                }
            }
			dancers = tmpHasPartner;

		}
		
		private void DancedWith(Pawn pawn, Pawn partner)
        {
			if (dancedWith.TryGetValue(pawn, out var partners))
            {
				partners.Add(partner);
            }
            else
            {
				dancedWith.Add(pawn, new List<Pawn> { partner });
            }
        }
        public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
        {
            if (nobles.Contains(p) && ticksPassed < duration)
            {
				nobles.Remove(p);
                
            }
            if (colonistParticipants.Contains(p))
            {
                colonistParticipants.Remove(p);
            }
            //Both of these fail the ball, and are checked before the round restart below, which would end a ball past its
            //duration as a success:
            // - A guest killed at the ball. Trigger_PawnLostViolently would also end it, but only after this. It also misses
            //   deaths it doesn't count as violent, such as a roof collapse.
            // - A colonist's mental break, which takes them out of the ball, when no titled colonist is left to host it.
            //   With one left the ball goes on, so an untitled musician's break no longer ends it
            var hostsLost = condition == PawnLostCondition.InMentalState && p.Faction.IsPlayer
                            && !lord.ownedPawns.Any(x => x.Faction.IsPlayer && (x.royalty?.HasAnyTitleIn(Faction.OfEmpire) ?? false));
            if (danceStarted && !danceFinished && (hostsLost || (condition == PawnLostCondition.Killed && !p.Faction.IsPlayer)))
            {
                dancers.Remove(p);
                StopDance("CeremonyFailed");
            }
            else if (dancers.Contains(p))
            {
                dancers.Remove(p);
                ToTopOfDance();
                if (!danceFinished) InterruptDancers();
            }
            GuestShuttleUtility.ForgetGuest(shuttle, p);
            p.jobs?.StopAll();
        }

        public bool GuestsStillHere => GuestShuttleUtility.GuestsStillHere(lord, exitToil, shuttle);
        public bool ReleasedByQuest { get => releasedByQuest; set => releasedByQuest = value; }
		protected override bool IsInvited(Pawn p)
		{
			if (!base.IsInvited(p)) return false;
			//Quest brings the nobles in directly, the player picks the colonists.
			//Anyone else reaching this is the voluntary join node offering to add
			//them, and there is no assignments list to say no on our behalf.
			return colonistParticipants.Contains(p) || lord.ownedPawns.Contains(p);
		}
        public override bool EndPawnJobOnCleanup(Pawn p)
        {
            return true;
        }
        public override void Cleanup()
        {
            base.Cleanup();
            if (music is { Ended: false })
                music.End();
            music = null;
        }
        //Downed and mentally broken nobles stay in the lord so they're taken home with the rest. A dead one has to leave
        //it: kept, the lord never heard of the death, so nothing at the ball reacted to it until the quest failed
        public override bool ShouldRemovePawn(Pawn p, PawnLostCondition reason)
        {
            return p.Faction.IsPlayer || reason == PawnLostCondition.ExitedMap || reason == PawnLostCondition.Killed;
        }
		public void StartDance()
		{
			nobles = lord.ownedPawns.Where(x => x.royalty?.HasAnyTitleIn(Faction.OfEmpire) ?? false).ToList();
			SetPartners();
			danceStarted = true;
			InterruptDancers();
			music = tracks.RandomElement().TrySpawnSustainer(SoundInfo.InMap(target.ToTargetInfo(Map), MaintenanceType.PerTick));
			music.Maintain();
		}
		public List<DanceStages> danceStages
        {
            get
            {
				if(danceFloor.Count >= 72)
                {
					return danceStages5Rect;
                }
				return danceStages3Rect;
            }
        }
		public void StopDance(string signal)
		{
			danceFinished = true;

			if (music is { Ended: false })
				music.End();

			//The "CeremonyFinished" memo below takes the colonists out of the lord before the CheckForJobOverride at
			//the end of this method, so a colonist musician never got re-checked and played until the job ran out.
			//End it here while they're still listed. danceFinished is already set, so JobGiver_PlayInstrument won't
			//give it back.
			foreach (var pawn in lord.ownedPawns.Concat(colonistParticipants).Distinct().ToList())
			{
				if (pawn.CurJobDef == JobDefOf.Play_MusicalInstrument)
					pawn.jobs?.EndCurrentJob(JobCondition.InterruptForced);
			}

			foreach (KeyValuePair<Pawn, int> keyValuePair in ballToil.Data.presentForTicks)
			{
				if (keyValuePair.Key != null && !keyValuePair.Key.Dead)
				{
					if (!totalPresenceTmp.ContainsKey(keyValuePair.Key))
					{
						totalPresenceTmp.Add(keyValuePair.Key, keyValuePair.Value);
					}
					else
					{
						Dictionary<Pawn, int> dictionary = totalPresenceTmp;
						Pawn key = keyValuePair.Key;
						dictionary[key] += keyValuePair.Value;
					}
				}
			}
			totalPresenceTmp.RemoveAll((tp) => tp.Value < 2500);
			outcome.Apply((float)ticksPassed / duration, totalPresenceTmp, this, signal == "CeremonyFailed");
			outcome.ResetCompDatas();
			lord.ReceiveMemo("CeremonyFinished");
			QuestUtility.SendQuestTargetSignals(lord.questTags, signal, lord.Named("SUBJECT"));
			foreach (var pawn in lord.ownedPawns.ListFullCopy())
				pawn.jobs.CheckForJobOverride();
		}
		public void RemoveTags(string tag)
        {
			foreach(var kvp in perPawnTags.ToList())
            {
                if (kvp.Value.tags.Contains(tag))
                {
					kvp.Value.tags.Remove(tag);
                }
            }
        }
		public void ToTopOfDance()
        {
			if (ticksPassed > duration)
			{
				StopDance("CeremonySuccess");
				return;
			}
			stage = 0;
			flip = !flip;
			SetPartners();
			startPoses.Clear();
			highlightedPositions.Clear();
			RemoveTags("AtStart");
		}
		public void StageSwap()
		{
			stage++;
			ticksThisRotation = 0;
			RemoveTags("Arrived");
			if (stage >= danceStages.Count)
			{
				ToTopOfDance();
				//ToTopOfDance ends the ball once its duration has passed, and StopDance
				//already ended the music. Carrying on would start a new track after the
				//ball is over. That always happens after a load, since music isn't saved
				//and is null here.
				if (danceFinished) return;
			}
			InterruptDancers();
            //LordJobTick starts the music before calling this, but TrySpawnSustainer can still return null, and the
            //track change below reads music.def
            if (music != null && Rand.Bool)
            {
				//PerTick like StartDance's track, so a track nothing maintains any more
				//(for example the lord being removed some other way) fades out instead
				//of playing forever.
				var newTrack = tracks.Except(music.def).RandomElement();
				music.End();
				music = newTrack.TrySpawnSustainer(SoundInfo.InMap(target.ToTargetInfo(Map), MaintenanceType.PerTick));
				music?.Maintain();
            }
		}
        public override string GetReport(Pawn pawn)
        {
            return "LordReportAttending".Translate("VFEE.GrandBall.Label".Translate());
		}
        public void InterruptDancers()
		{
			//Iterating a copy because CheckForJobOverride can reach Notify_PawnLost,
			//which removes from nobles. CurJob is the same guard vanilla's own
			//TransitionAction_CheckForJobOverride uses, and it also covers a noble
			//the assassination attempt just killed, since death stops their job.
			foreach (var pawn in nobles.ToList())
			{
				if (pawn.CurJob != null)
				{
					pawn.jobs.CheckForJobOverride();
				}
			}
		}
		public virtual IntVec3 PawnOffset(Pawn pawn)
		{
			var cell = IntVec3.Invalid;
			switch (Stage)
			{
				case DanceStages.Up:
					cell = flip(IntVec3.North);
					break;
				case DanceStages.Down:
					cell = flip(IntVec3.South);
					break;
				case DanceStages.Left:
					cell = flip(IntVec3.West);
					break;
				case DanceStages.Right:
					cell = flip(IntVec3.East);
					break;
				case DanceStages.Rotate:
					var lead = LeadPawn(pawn);
					if (lead)
					{
						var partnerPos = Partner(pawn).Position;
						var pos = pawn.Position;
						if (pos.x > partnerPos.x)
						{
							cell = IntVec3.SouthWest;
						}
						else { cell = IntVec3.NorthEast; }

					}
					else { cell = IntVec3.Zero; }
					break;
				case DanceStages.Dip:
					cell = IntVec3.Zero;
					break;
			}

			return cell;
			IntVec3 flip(IntVec3 c)
			{
				if (this.flip)
				{
					c.x *= -1;
					c.z *= -1;
				}
				return c;
			}
		}
		public bool LeadPawn(Pawn pawn)
		{
			return leadPartner.ContainsKey(pawn);
		}

		public Pawn Partner(Pawn pawn)
		{
			var partner = leadPartner.TryGetValue(pawn);
			if (partner == null)
			{
				partner = leadPartner.FirstOrDefault(x=>x.Value == pawn).Key;
			}
			return partner;
		}
        public override IEnumerable<Gizmo> GetPawnGizmos(Pawn p)
        {
            if(!danceStarted || danceFinished)
            {
				yield break;
            }
            else if(p.Faction == Faction.OfPlayer)
            {
				Command_Action leave = new();
				leave.defaultLabel = "VFEE.GrandBall.Leave.label".Translate();
				leave.defaultDesc = "VFEE.GrandBall.Leave.Desc".Translate();
				leave.icon = icon;
				leave.action = () =>
				{
					pawnsForcedToLeave.Add(p);
					lord.Notify_PawnLost(p, PawnLostCondition.ForcedByPlayerAction);
					p.jobs?.EndCurrentJob(JobCondition.InterruptForced);
					SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
				};
				leave.hotKey = KeyBindingDefOf.Misc5;
				yield return leave;
				yield return new Command_Action
				{
					defaultLabel = "VFEE.GrandBall.Cancel.Label".Translate(),
					defaultDesc = "VFEE.GrandBall.Cancel.Desc".Translate(),
					icon = icon,
					action = () =>
                    {
						Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("VFEE.GrandBall.Cancel.Confirm".Translate(), () =>
						{
							//Past its duration the ball is only finishing its last round, and would end as a success when it does
							StopDance(ticksPassed >= duration ? "CeremonySuccess" : "CeremonyFailed");
						}));
                    },
					hotKey = KeyBindingDefOf.Misc6
				};
			}
        }
        //So the issue with dance steps is each on requires an open area per pawn they can go these steps would need a 5 rect which puts bare minimum attendees of 49 cells for 6 pawns. Using ths only if
        private static readonly List<DanceStages> danceStages5Rect = new List<DanceStages>() { DanceStages.Up, DanceStages.Up, DanceStages.Rotate, DanceStages.Left, DanceStages.Left, DanceStages.Down, DanceStages.Rotate, DanceStages.Down, DanceStages.Right, DanceStages.Down, DanceStages.Right, DanceStages.Dip, DanceStages.Rotate, DanceStages.Wait };
		//This tighter dance pattern could fit 12 in 49. 
		private static readonly List<DanceStages> danceStages3Rect = new List<DanceStages>() { DanceStages.Up, DanceStages.Rotate, DanceStages.Left,DanceStages.Down, DanceStages.Rotate,  DanceStages.Right, DanceStages.Dip, DanceStages.Rotate,
		DanceStages.Right,DanceStages.Rotate,DanceStages.Down,DanceStages.Left, DanceStages.Up,DanceStages.Wait};

	}
	public enum DanceStages
	{
		Up,
		Left,
		Down,
		Right,
		Rotate,
		Dip,
		Wait
	}
}

