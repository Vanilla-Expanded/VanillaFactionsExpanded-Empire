using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace VFEEmpire;

[StaticConstructorOnStartup]
public class LordJob_ArtExhibit : LordJob_Ritual, ILordJobGuestsLeaveOnShuttle
{
    //Exposed
    private bool releasedByQuest;

    //Not Exposed
    public const int duration = 25000;
    public const string MemoCeremonyStarted = "CeremonyStarted";
    public const string MemoCeremonyFinished = "CeremonyFinished";
    public const string SignalCeremonySuccess = "CeremonySuccess";
    public const string SignalCeremonyFailed = "CeremonyFailed";
    public const string SignalCeremonyDone = "CeremonyDone";
    public const string SignalCeremonyTimeout = "CeremonyTimeout";
    private static readonly Texture2D icon = ContentFinder<Texture2D>.Get("UI/Icons/Rituals/BestowCeremony");
    public List<Thing> artPieces = new();
    public LordToil_ArtExhibit_Show artToil;
    public List<Pawn> colonistParticipants = new();
    public bool exhibitFinished;
    public bool exhibitStarted;
    public LordToil exitToil;
    public Room gallery;
    public Dictionary<Pawn, List<Pawn>> gossipedWith = new();

    public Pawn host;

    //Exposed
    public Pawn leadNoble;
    //Initialized like its three siblings below. Notify_PawnLost calls
    //nobles.Remove(p) behind `ticksPassed < duration`, which is wide open before
    //the ceremony starts, and nothing fills this list until
    //LordToil_ArtExhibit_Show.UpdateAllDuties runs for the first time. Any pawn
    //lost during wait_ForSpawned, moveToPlace or wait_StartBall therefore threw,
    //and because Lord.Notify_PawnLost catches and logs it, the throw also skipped
    //the colonistParticipants.Remove(p) on the following line.
    public List<Pawn> nobles = new();

    public RitualOutcomeEffectWorker_ArtExhibit outcome;
    public List<Pawn> presenters = new();
    public string questEndedSignal;
    public Thing shuttle;
    public int stage;
    public LocalTargetInfo target;

    public int ticksThisRotation;
    private readonly Dictionary<Thing, CellRect> cachedSpectate = new(); //caching these as constant checking might be a bit much
    private readonly Dictionary<Thing, Pawn> cachePresenters = new();
    private readonly Dictionary<Pawn, int> totalPresenceTmp = new();

    //Not saved: the nobles' court stimulant has been checked since the game loaded (Notify_PawnAdded gives it after that)
    private bool keptAwake;

    public LordJob_ArtExhibit() { }

    public LordJob_ArtExhibit(Pawn leadNoble, Pawn host, LocalTargetInfo targetinfo, Thing shuttle, string questEnded, Room gallery, List<Thing> artPieces)
    {
        this.leadNoble = leadNoble;
        target = targetinfo;
        this.shuttle = shuttle;
        questEndedSignal = questEnded;
        this.host = host;
        this.gallery = gallery;
        this.artPieces = artPieces;
    }


    public Room Gallery
    {
        get
        {
            if (gallery == null) return gallery = Spot.GetRoom(lord.lordManager.map);
            return gallery;
        }
    }

    public override bool AllowStartNewGatherings => !exhibitStarted || exhibitFinished;


    public override IntVec3 Spot => target.Cell;

    public override string RitualLabel => "VFEE.ArtExhibit.Label".Translate();

    public Pawn Presenter
    {
        get
        {
            if (cachePresenters.Count == 0) SetPresenters();
            var pawn = cachePresenters.TryGetValue(ArtPiece); //Doing this because they can leave if needed for raid
            if (!lord.ownedPawns.Contains(pawn)) return host;
            return pawn;
        }
    }

    public Thing ArtPiece => artPieces[stage];

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref leadNoble, "leadNoble");
        Scribe_References.Look(ref host, "host");
        Scribe_References.Look(ref shuttle, "shuttle");
        Scribe_TargetInfo.Look(ref target, "target");

        Scribe_Values.Look(ref exhibitStarted, "exhibitStarted");
        Scribe_Values.Look(ref exhibitFinished, "exhibitFinished");
        Scribe_Values.Look(ref questEndedSignal, "questEndedSignal");
        Scribe_Values.Look(ref ticksThisRotation, "ticksThisRotation");
        Scribe_Values.Look(ref stage, "stage");
        Scribe_Values.Look(ref releasedByQuest, "releasedByQuest");

        Scribe_Collections.Look(ref nobles, "nobles", LookMode.Reference);
        Scribe_Collections.Look(ref artPieces, "artPieces", LookMode.Reference);
        Scribe_Collections.Look(ref presenters, "presenters", LookMode.Reference);
        Scribe_Collections.Look(ref colonistParticipants, "colonistParticipants", LookMode.Reference);

        //The field initializer alone does not survive a load. Scribe_Collections.Look
        //assigns null whenever the node is absent or carries IsNull, and it is absent
        //for every save written before the ceremony started, which is exactly the
        //window Notify_PawnLost is unguarded in. Restore the invariant here.
        if (nobles == null) nobles = new();
    }

    public CellRect ArtSpectateRect(Thing artPiece)
    {
        if (cachedSpectate.TryGetValue(artPiece, out var rect)) return rect;
        var standable = 0f;
        foreach (var cardinal in GenAdj.CardinalDirections) //goal is to find the most open area to spectate from
        {
            var center = artPiece.Position + cardinal * 3;
            if (!center.Standable(Map) || center.GetRoom(Map) != Gallery)
                center = CellFinder.RandomClosewalkCellNear(artPiece.Position + cardinal, Map, 2,
                    c => { return c.Standable(Map) && c.GetRoom(Map) == Gallery; });
            var tmpStand = 0f;
            var tmpRect = CellRect.CenteredOn(center, 3);
            foreach (var cell in tmpRect.Cells)
                if (cell.Standable(Map) && cell.GetRoom(Map) == Gallery)
                {
                    if (cell.GetEdifice(Map) != null && !cell.GetEdifice(Map).def.building?.isSittable == true)
                        tmpStand += 0.5f; //Half value if there is an art piece there
                    else
                        tmpStand += 1f;
                }

            if (tmpStand > standable)
            {
                standable = tmpStand;
                rect = tmpRect;
            }
        }

        cachedSpectate.Add(artPiece, rect);
        return rect;
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        outcome = (RitualOutcomeEffectWorker_ArtExhibit)InternalDefOf.VFEE_ArtExhibit_Outcome.GetInstance();

        var wait_ForSpawned = new LordToil_Wait();
        graph.AddToil(wait_ForSpawned);
        var moveToPlace = new LordToil_BestowingCeremony_MoveInPlace(Spot, leadNoble);
        graph.AddToil(moveToPlace);
        var wait_StartBall = new LordToil_ArtExhibit_Wait(leadNoble, host);
        graph.AddToil(wait_StartBall);
        var wait_PostBall = new LordToil_Wait();
        graph.AddToil(wait_PostBall);

        exitToil = new LordToil_EnterShuttleOrLeave(shuttle, LocomotionUrgency.Walk, true, true);
        graph.AddToil(exitToil);
        artToil = new(target.Cell);
        graph.AddToil(artToil);
        //Transitions
        var removeColonists = new TransitionAction_Custom(() => lord.RemovePawns(colonistParticipants));

        var transition_Spawned = new Transition(wait_ForSpawned, moveToPlace);
        transition_Spawned.AddTrigger(new Trigger_Custom(signal => signal.type == TriggerSignalType.Tick && lord.ownedPawns.All(x => x.Spawned)));
        graph.transitions.Add(transition_Spawned);

        var transition_Arrived = new Transition(moveToPlace, wait_StartBall);
        transition_Arrived.AddTrigger(new Trigger_Custom(signal => signal.type == TriggerSignalType.Tick && leadNoble.Position == Spot));
        graph.transitions.Add(transition_Arrived);

        var transition_StartBall = new Transition(wait_StartBall, artToil);
        transition_StartBall.AddTrigger(new Trigger_Memo(MemoCeremonyStarted));
        transition_StartBall.AddPostAction(new TransitionAction_Custom(() =>
            {
                if (EnsureHostIsValid())
                    QuestUtility.SendQuestTargetSignals(lord.questTags, "ritualStarted", lord.Named("SUBJECT"));
                else
                    StopExhibit(SignalCeremonyFailed);
            }
        ));
        graph.transitions.Add(transition_StartBall);

        var transition_BallEnd = new Transition(artToil, wait_PostBall);
        transition_BallEnd.AddPreAction(removeColonists);
        transition_BallEnd.AddTrigger(new Trigger_Memo(MemoCeremonyFinished));
        transition_BallEnd.AddPostAction(new TransitionAction_Custom(() =>
            QuestUtility.SendQuestTargetSignals(lord.questTags, SignalCeremonyDone, lord.Named("SUBJECT"))));
        graph.transitions.Add(transition_BallEnd);

        var transition_BallInterupted = new Transition(artToil, exitToil);
        transition_BallInterupted.AddPreAction(removeColonists);
        transition_BallInterupted.AddPreAction(new TransitionAction_Custom(() => { StopExhibit(SignalCeremonyFailed); }));
        transition_BallInterupted.AddTrigger(new Trigger_TickCondition(() => { return Gallery.PsychologicallyOutdoors || shuttle.Destroyed; }, 60));
        transition_BallInterupted.AddTrigger(new Trigger_PawnHarmed());
        transition_BallInterupted.AddTrigger(new Trigger_PawnLostViolently());
        transition_BallInterupted.AddTrigger(new Trigger_Signal(questEndedSignal));
        graph.transitions.Add(transition_BallInterupted);

        var transition_Leave = new Transition(wait_PostBall, exitToil); //Wont leave if theres still an active threat
        transition_Leave.AddPreAction(removeColonists);
        transition_Leave.AddTrigger(new Trigger_TickCondition(
            () => { return !GenHostility.AnyHostileActiveThreatTo(Map, Faction.OfEmpire) || Gallery.PsychologicallyOutdoors || shuttle.Destroyed; }, 60));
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
        transition_DurationTimeOut.AddPostAction(new TransitionAction_Custom(() =>
            QuestUtility.SendQuestTargetSignals(lord.questTags, SignalCeremonyTimeout, lord.Named("SUBJECT"))));
        graph.transitions.Add(transition_DurationTimeOut);

        //transition_Arrived above is the only way forward out of moveToPlace and it
        //tests leadNoble.Position == Spot. leadNoble is set once and never re-picked,
        //and a pawn that has left the map keeps a stale Position, so that test answers
        //false forever. The remaining exits all want hostility, harm or the quest
        //ending, none of which a peaceful exhibit produces, so the party sits there
        //with the gallery reserved and the Begin option never offered. Observed in
        //play: the lead noble walked off the map and the exhibit could not be started
        //or abandoned.
        var transition_LeadLost = new Transition(moveToPlace, exitToil);
        transition_LeadLost.AddPreAction(removeColonists);
        transition_LeadLost.AddTrigger(new Trigger_TickCondition(() => leadNoble == null || !leadNoble.Spawned, 60));
        transition_LeadLost.AddPostAction(new TransitionAction_Custom(() =>
            QuestUtility.SendQuestTargetSignals(lord.questTags, SignalCeremonyFailed, lord.Named("SUBJECT"))));
        graph.transitions.Add(transition_LeadLost);

        //And a backstop for a lead who is still here but never arrives, which the
        //check above cannot see. Its own transition rather than another source on
        //transition_DurationTimeOut, because Trigger_TicksPassed only resets when the
        //previous toil was not also a source, so sharing one would quietly spend the
        //walk out of the player's hour to press Begin.
        var transition_MoveTimeOut = new Transition(moveToPlace, exitToil);
        transition_MoveTimeOut.AddPreAction(removeColonists);
        transition_MoveTimeOut.AddTrigger(new Trigger_TicksPassed(60000));
        transition_MoveTimeOut.AddPostAction(new TransitionAction_Custom(() =>
            QuestUtility.SendQuestTargetSignals(lord.questTags, SignalCeremonyTimeout, lord.Named("SUBJECT"))));
        graph.transitions.Add(transition_MoveTimeOut);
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


    public void StopExhibit(string signal)
    {
        exhibitFinished = true;
        foreach (var keyValuePair in artToil.Data.presentForTicks)
            if (keyValuePair.Key != null && !keyValuePair.Key.Dead)
            {
                if (!totalPresenceTmp.ContainsKey(keyValuePair.Key))
                    totalPresenceTmp.Add(keyValuePair.Key, keyValuePair.Value);
                else
                {
                    var dictionary = totalPresenceTmp;
                    var key = keyValuePair.Key;
                    dictionary[key] += keyValuePair.Value;
                }
            }

        totalPresenceTmp.RemoveAll(tp => tp.Value < 2500);
        outcome.Apply(ticksPassed / (float)duration, totalPresenceTmp, this, signal == SignalCeremonyFailed);
        outcome.ResetCompDatas();
        lord.ReceiveMemo(MemoCeremonyFinished);
        QuestUtility.SendQuestTargetSignals(lord.questTags, signal, lord.Named("SUBJECT"));
        foreach (var pawn in lord.ownedPawns.ListFullCopy())
            pawn.jobs.CheckForJobOverride();
        foreach (var pawn in colonistParticipants.ListFullCopy())
            pawn.jobs.CheckForJobOverride();
    }

    //The nobles can be kept waiting a day for the exhibit to start, and it lasts ten hours more, long enough for them to
    //collapse from exhaustion on the ground before they board. Everyone the quest brings stays awake while at the exhibit
    public override void Notify_PawnAdded(Pawn p)
    {
        base.Notify_PawnAdded(p);
        Hediff_CourtStimulant.KeepAwake(p);
    }

    public override void LordJobTick()
    {
        //An exhibit loaded from a save made before the court stimulant: its nobles joined without it
        if (!keptAwake)
        {
            foreach (var pawn in lord.ownedPawns.ListFullCopy()) Hediff_CourtStimulant.KeepAwake(pawn);
            keptAwake = true;
        }

        if (exhibitStarted && !exhibitFinished)
        {
            outcome.Tick(this);
            ticksPassed++;
            ticksThisRotation++;
            if (ticksThisRotation % (duration / artPieces.Count) == 0)
            {
                PresenterSwap();
                ticksThisRotation = 0;
            }
        }

        GuestShuttleUtility.TickReleasedLord(lord);
    }

    public void SetPresenters()
    {
        foreach (var art in artPieces)
        {
            var madeBy = GameComponent_Empire.Instance.artCreator.TryGetValue(art as ThingWithComps);
            if (madeBy != null && presenters.Contains(madeBy))
                cachePresenters.Add(art, madeBy);
            else
                cachePresenters.Add(art, host);
        }
    }

    public Thing ArtFor(Pawn pawn)
    {
        return cachePresenters.FirstOrDefault(x => x.Value == pawn).Key;
    }

    public void PresenterSwap()
    {
        stage++;
        if (stage >= artPieces.Count)
        {
            if (ticksPassed < duration)
                ticksPassed = duration;
            StopExhibit(SignalCeremonySuccess);
            return;
        }

        if (!EnsureHostIsValid())
        {
            StopExhibit(SignalCeremonyFailed);
            return;
        }

        foreach (var p in lord.ownedPawns.ListFullCopy())
            p.jobs.CheckForJobOverride();
    }


    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        if (ticksPassed < duration)
        {
            nobles.Remove(p);
            colonistParticipants.Remove(p);
        }
        //A guest killed at the exhibit fails it. Trigger_PawnLostViolently ends it too, but misses deaths it doesn't count
        //as violent, such as a roof collapse
        if (condition == PawnLostCondition.Killed && !p.Faction.IsPlayer && exhibitStarted && !exhibitFinished)
            StopExhibit(SignalCeremonyFailed);
        //The host leaving (a mental break, for example) left nobody presenting until the next piece, when another titled
        //colonist took over or the exhibit failed. Do that now, so it goes on while someone can still lead it
        else if (p == host && exhibitStarted && !exhibitFinished && !EnsureHostIsValid())
            StopExhibit(SignalCeremonyFailed);
        if (!p.Faction.IsPlayer) GuestShuttleUtility.ForgetGuest(shuttle, p);
        p.jobs?.CheckForJobOverride();
    }

    //Downed and mentally broken nobles stay in the lord so they're taken home with the rest. A dead one has to leave
    //it: kept, the lord never heard of the death, so nothing at the exhibit reacted to it until the quest failed
    public override bool ShouldRemovePawn(Pawn p, PawnLostCondition reason) =>
        p.Faction.IsPlayer || reason == PawnLostCondition.ExitedMap || reason == PawnLostCondition.Killed;

    public bool GuestsStillHere => GuestShuttleUtility.GuestsStillHere(lord, exitToil, shuttle);
    public bool ReleasedByQuest { get => releasedByQuest; set => releasedByQuest = value; }

    public override string GetReport(Pawn pawn) => "LordReportAttending".Translate("VFEE.ArtExhibit.Label".Translate());


    public override IEnumerable<Gizmo> GetPawnGizmos(Pawn p)
    {
        if (!exhibitStarted || exhibitFinished)
            yield break;
        if (p.Faction == Faction.OfPlayer)
        {
            Command_Action leave = new();
            leave.defaultLabel = "VFEE.ArtExhibit.Leave.label".Translate();
            leave.defaultDesc = "VFEE.ArtExhibit.Leave.Desc".Translate();
            leave.Disabled = p == host;
            leave.disabledReason = "VFEE.ArtExhibit.Leave.Disabled".Translate(p.NameFullColored);
            leave.icon = icon;
            leave.action = () =>
            {
                lord.Notify_PawnLost(p, PawnLostCondition.ForcedByPlayerAction);
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            };
            leave.hotKey = KeyBindingDefOf.Misc5;
            yield return leave;
            yield return new Command_Action
            {
                defaultLabel = "VFEE.ArtExhibit.Cancel.Label".Translate(),
                defaultDesc = "VFEE.ArtExhibit.Cancel.Desc".Translate(),
                icon = icon,
                action = () =>
                {
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("VFEE.ArtExhibit.Cancel.Confirm".Translate(),
                        () => { StopExhibit(SignalCeremonyFailed); }));
                },
                hotKey = KeyBindingDefOf.Misc6
            };
        }
    }

    private bool EnsureHostIsValid()
    {
        if (nobles.Contains(host))
            return true;

        foreach (var pawn in colonistParticipants)
        {
            if (nobles.Contains(pawn))
            {
                host = pawn;
                host.jobs?.CheckForJobOverride();
                return true;
            }
        }

        return false;
    }
}
