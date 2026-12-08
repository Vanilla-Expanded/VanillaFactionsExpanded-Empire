using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace VFEEmpire;

public class QuestNode_Root_RoyalParade : QuestNode
{
    protected override bool TestRunInt(Slate slate) => StellarchMap() != null && !Faction.OfPlayer.HostileTo(Faction.OfEmpire);

    //The first home map whose highest title is Stellarch, from the maps QuestGen_Get.GetMap picks among. The test and the
    //run each called GetMap, which draws a random home map, so with two colonies the offer could pass its test on one and
    //be built on the other, where RunInt found no stellarch, threw, and left an empty offer
    private static Map StellarchMap() => Find.Maps.FirstOrDefault(map =>
        map.IsPlayerHome && !map.Tile.LayerDef.isSpace && LeadTitle(map)?.def.defName == "Stellarch");

    private static RoyalTitle LeadTitle(Map map) => map.mapPawns.FreeColonistsSpawned
        .Where(x => x.IsFreeNonSlaveColonist && !x.IsQuestLodger())
        .Select(x => x.royalty.MostSeniorTitle)
        .OrderByDescending(x => x?.def?.seniority ?? 0f)
        .FirstOrDefault(); //Title of highest colony member

    protected override void RunInt()
    {
        var quest = QuestGen.quest;
        var slate = QuestGen.slate;

        //Getting Initial requirement
        var map = StellarchMap();
        var points = slate.Get<float>("points");

        var empire = Find.FactionManager.OfEmpire;
        var stellarch = map.mapPawns.FreeColonistsSpawned
            .Where(x => x.IsFreeNonSlaveColonist && !x.IsQuestLodger())
            .Select(x => x.royalty.GetCurrentTitleInFaction(empire))
            .First(x => x?.def.defName == "Stellarch")
            .pawn;

        //Generate Nobles
        var nobleCount = ParadeNobleCount;
        var nobles = PickParadeNobles(empire, out var emperor);
        var bestNoble = nobles.First();
        var questTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("Parade");
        var raidSignal = QuestGenUtility.HardcodedSignalWithQuestID("Parade.SpawnRaid");
        foreach (var noble in nobles)
            QuestUtility.AddQuestTag(ref noble.questTags, questTag);
        QuestUtility.AddQuestTag(stellarch, QuestGenUtility.HardcodedTargetQuestTagWithQuestID("Parade.Stellarch"));
        slate.Set("title", bestNoble.royalty.HighestTitleWith(empire));
        slate.Set("nobles", nobles);
        slate.Set("map", map);
        slate.Set("asker", bestNoble);
        slate.Set("stellarch", stellarch);
        slate.Set("emperor", emperor);
        slate.Set("faction", empire);
        var prepareTicks = 60000 * 5;
        slate.Set("prepareTicks", prepareTicks);
        var shuttle = QuestGen_Shuttle.GenerateShuttle(empire, nobles);
        QuestUtility.AddQuestTag(ref shuttle.questTags, questTag);
        slate.Set("shuttle", shuttle);
        //The shuttle leaving with every noble aboard only counts once the parade has succeeded.
        //Nobles who walk out before it starts (one of them hurt, the Empire turned hostile)
        //board the same shuttle, and that departure rolled the end credits with the
        //stellarch still at home. It fails the quest instead.
        var shuttleLeft = QuestGenUtility.HardcodedSignalWithQuestID("shuttle.SentSatisfied");
        var paradeSucceeded = QuestGenUtility.HardcodedSignalWithQuestID("Parade.CeremonySuccess");
        var pickupSuccess = QuestGen.GenerateNewSignal("LeftAfterParade");
        var leftBeforeParade = QuestGen.GenerateNewSignal("LeftBeforeParade");
        quest.SignalPassActivable(inSignalEnable: paradeSucceeded, inSignal: shuttleLeft, outSignalCompleted: pickupSuccess);
        quest.SignalPassActivable(inSignal: shuttleLeft, outSignalCompleted: leftBeforeParade, inSignalDisable: paradeSucceeded);
        //Because if this annoyed me in testing, in actual endgame it'd be infurating
        var questPart_DisableBreaks = new QuestPart_DisableRandomMoodCausedMentalBreaks();
        questPart_DisableBreaks.pawns = nobles;
        questPart_DisableBreaks.inSignalEnable = QuestGen.slate.Get<string>("inSignal");
        quest.AddPart(questPart_DisableBreaks);
        //nobles arrive after 5 days, counted down in the quest tab and as an alert. They never
        //land while the Empire is hostile to the colony, and they wait up to a day for the stellarch
        //to be there to receive them, for any threat there to pass, and for any landing pad the colony
        //has built to be usable. Otherwise the parade is called off.
        var noblesArrive = QuestGen.GenerateNewSignal("NoblesArrive");
        var empireHostile = QuestGen.GenerateNewSignal("EmpireHostileAtArrival");
        var stellarchAway = QuestGen.GenerateNewSignal("StellarchAwayAtArrival");
        var colonyThreatened = QuestGen.GenerateNewSignal("ColonyThreatenedAtArrival");
        var padUnusable = QuestGen.GenerateNewSignal("PadUnusableAtArrival");
        var awaitLanding = new QuestPart_AwaitParadeLanding
        {
            stellarch = stellarch,
            mapParent = map.Parent,
            outSignalHostile = empireHostile,
            outSignalStellarchAway = stellarchAway,
            outSignalThreatened = colonyThreatened,
            outSignalPadUnusable = padUnusable
        };
        awaitLanding.outSignalsCompleted.Add(noblesArrive);
        var countdown = quest.Delay(prepareTicks, () =>
        {
            awaitLanding.inSignalEnable = QuestGen.slate.Get<string>("inSignal");
            quest.AddPart(awaitLanding);
        }, expiryInfoPart: "VFEE.Parade.NoblesArriveIn".Translate(), expiryInfoPartTip: "VFEE.Parade.NoblesArriveOn".Translate());
        countdown.alertLabel = "VFEE.Parade.NoblesArriveIn".Translate();
        countdown.alertExplanation = "VFEE.Parade.NoblesArriveInDesc".Translate();
        countdown.alertCulprits.Add(stellarch);
        countdown.ticksLeftAlertCritical = 60000;
        FailResults(quest, empireHostile, "[CountdownHostileLetterLabel]", "[CountdownHostileLetterText]", nobles);
        FailResults(quest, stellarchAway, "[CountdownAwayLetterLabel]", "[CountdownAwayLetterText]", nobles);
        FailResults(quest, padUnusable, "[CountdownPadLetterLabel]", "[CountdownPadLetterText]", nobles);
        FailResults(quest, colonyThreatened, "[CountdownThreatLetterLabel]", "[CountdownThreatLetterText]", nobles);
        //shuttle
        var lodgers = new List<Pawn>();
        lodgers.AddRange(nobles);
        slate.Set("lodgers", lodgers);
        shuttle.TryGetComp<CompShuttle>().requiredPawns = lodgers;
        var transport = quest.GenerateTransportShip(TransportShipDefOf.Ship_Shuttle, lodgers, shuttle, noblesArrive).transportShip;
        awaitLanding.transportShip = transport;
        quest.AddShipJob_Arrive(transport, map.Parent, factionForArrival: Faction.OfEmpire, startMode: ShipJobStartMode.Instant, inSignal: noblesArrive);
        quest.AddShipJob_Unload(transport, inSignal: noblesArrive);
        quest.AddShipJob_WaitForever(transport, true, true, nobles.Cast<Thing>().ToList(), noblesArrive);
        QuestUtility.AddQuestTag(ref transport.questTags, questTag);
        //lord
        var questPart_Parade = new QuestPart_Parade
        {
            stellarch = stellarch,
            leadPawn = bestNoble,
            inSignal = noblesArrive,
            pawns = lodgers,
            questTag = questTag,
            raidTag = raidSignal,
            shuttle = shuttle,
            mapOfPawn = stellarch,
            mapParent = map.Parent,
            faction = empire
        };
        quest.AddPart(questPart_Parade);
        quest.Letter(LetterDefOf.NeutralEvent, noblesArrive, lookTargets: Gen.YieldSingle(shuttle), label: "[NoblesArriveLetterLabel]",
            text: "[NoblesArriveLetterText]");

        //reward
        var questPart_Choice = new QuestPart_Choice();
        questPart_Choice.inSignalChoiceUsed = pickupSuccess;
        var choice = new QuestPart_Choice.Choice();
        choice.rewards.Add(new Reward_ParadeEndGame());
        questPart_Choice.choices.Add(choice);
        quest.AddPart(questPart_Choice);

        var endGame = new QuestPart_EndGame();
        endGame.inSignal = pickupSuccess;
        //Without these the end credits open on nothing but their "In memory of" list. The
        //credits draw plain strings, so the name tags are resolved and stripped here
        endGame.introText = "VFEE.Parade.EndGame.Intro".Translate(stellarch.Named("STELLARCH")).Resolve().StripTags();
        endGame.endingText = "VFEE.Parade.EndGame.Ending".Translate(stellarch.Named("STELLARCH"), emperor.Named("EMPEROR")).Resolve().StripTags();
        endGame.signalListenMode = QuestPart.SignalListenMode.OngoingOnly;
        quest.AddPart(endGame);
        //After the credits part, whose countdown holds off the game over check if everyone ascended
        quest.AddPart(new QuestPart_Ascension { inSignal = pickupSuccess, stellarch = stellarch });
        //raid
        quest.Signal(raidSignal, () =>
        {
            static bool HostileToPlayerAndEmpire(Faction f) => f.HostileTo(Faction.OfPlayer) && f.HostileTo(Faction.OfEmpire);
            var deserters = GameComponent_Empire.Instance.Deserter;
            var raidFaction = deserters
                ?? Find.FactionManager.GetFactions(allowNonHumanlike: false, minTechLevel: TechLevel.Industrial).Where(HostileToPlayerAndEmpire).RandomElementWithFallback()
                ?? Find.FactionManager.GetFactions(allowNonHumanlike: false).Where(HostileToPlayerAndEmpire).RandomElementWithFallback();
            if (raidFaction != null)
            {
                RCellFinder.TryFindRandomPawnEntryCell(out var arriveCell, map, CellFinder.EdgeRoadChance_Hostile);
                var raiders = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
                    {
                        faction = raidFaction,
                        groupKind = PawnGroupKindDefOf.Combat,
                        points = points > 150 ? points : 150,
                        tile = map.Tile
                    })
                   .ToList();
                foreach (var raider in raiders)
                {
                    Find.WorldPawns.PassToWorld(raider);
                    QuestGen.AddToGeneratedPawns(raider);
                }

                var raidArrives = new QuestPart_PawnsArrive
                {
                    pawns = raiders,
                    arrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                    joinPlayer = false,
                    mapParent = map.Parent,
                    spawnNear = arriveCell,
                    inSignal = QuestGen.slate.Get<string>("inSignal"),
                    sendStandardLetter = false
                };
                //Targets are nobles, shuttle, and ballrooms
                quest.AddPart(raidArrives);
                quest.AssaultThings(map.Parent, raiders, raidFaction, Gen.YieldSingle(stellarch));
                quest.Letter(LetterDefOf.ThreatBig, relatedFaction: deserters, lookTargets: raiders, label: "[raidArrivedLetterLabel]",
                    text: "[raidArrivedLetterText]");
            }
        });
        //All exit fail conditions
        var lodgerArrestedSignal = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Arrested");
        var lodgerDestroyedSignal = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Destroyed");
        var lodgerKidnapped = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Kidnapped");
        var lodgerSurgeyViolation = QuestGenUtility.HardcodedSignalWithQuestID("Parade.SurgeryViolation");
        var lodgerLeftMap = QuestGenUtility.HardcodedSignalWithQuestID("Parade.LeftMap");
        var lodgerBanished = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Banished");
        var lodgerPsychicRitualTarget = QuestGenUtility.HardcodedSignalWithQuestID("Parade.PsychicRitualTarget");
        var shuttleDestroyed = QuestGenUtility.HardcodedSignalWithQuestID("shuttle.Destroyed");
        //These apply to all except dying which only applies to nobles
        var questPart_LodgerLeave = new QuestPart_LodgerLeave
        {
            pawns = nobles,
            pawnsCantDie = nobles,
            inSignalEnable = QuestGen.slate.Get<string>("inSignal"),
            inSignalArrested = lodgerArrestedSignal,
            inSignalDestroyed = lodgerDestroyedSignal,
            inSignalBanished = lodgerBanished,
            inSignalKidnapped = lodgerKidnapped,
            inSignalLeftMap = lodgerLeftMap,
            inSignalShuttleDestroyed = shuttleDestroyed,
            inSignalSurgeryViolation = lodgerSurgeyViolation,
            inSignalPsychicRitualTarget = lodgerPsychicRitualTarget,
            outSignalArrested_LeaveColony = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Arrested_LeaveColony"),
            outSignalDestroyed_LeaveColony = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Destroyed_LeaveColony"),
            outSignalSurgeryViolation_LeaveColony = QuestGenUtility.HardcodedSignalWithQuestID("Parade.SurgeryViolation_LeaveColony"),
            outSignalLast_Banished = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Banished_LeaveColony"),
            outSignalLast_LeftMapAllHealthy = QuestGenUtility.HardcodedSignalWithQuestID("Parade.LeftmapAllHealthy"),
            outSignalLast_Kidnapped = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Kidnapped_LeaveColony"),
            outSignalPsychicRitualTarget = QuestGenUtility.HardcodedSignalWithQuestID("Parade.PsychicRitualTarget_LeaveColony"),
            outSignalShuttleDestroyed = QuestGenUtility.HardcodedSignalWithQuestID("shuttle.Destroyed"),
            faction = empire,
            mapParent = map.Parent,
            signalListenMode = QuestPart.SignalListenMode.Always
        };
        quest.AddPart(questPart_LodgerLeave);
        //Fail signal recieveds
        FailResults(quest, QuestGenUtility.HardcodedSignalWithQuestID("Parade.CeremonyFailed"), "[CeremonyFailedLetterLabel]", "[CeremonyFailedLetterText]",
            nobles);
        FailResults(quest, leftBeforeParade, "[CeremonyFailedLetterLabel]", "[CeremonyFailedLetterText]", nobles);
        FailResults(quest, QuestGenUtility.HardcodedSignalWithQuestID("Parade.CeremonyTimeout"), "[CeremonyTimeoutLetterLabel]", "[CeremonyTimeoutLetterText]",
            nobles);
        FailResults(quest, questPart_LodgerLeave.outSignalArrested_LeaveColony, "[lodgerArrestedLeaveMapLetterLabel]", "[lodgerArrestedLeaveMapLetterText]",
            nobles);
        FailResults(quest, questPart_LodgerLeave.outSignalDestroyed_LeaveColony, "[lodgerDiedLeaveMapLetterLabel]", "[lodgerDiedLeaveMapLetterText]", nobles);
        FailResults(quest, questPart_LodgerLeave.outSignalSurgeryViolation_LeaveColony, "[lodgerSurgeryVioLeaveMapLetterLabel]",
            "[lodgerSurgeryVioLeaveMapLetterText]", nobles);
        FailResults(quest, questPart_LodgerLeave.outSignalLast_Banished, "[lodgerBanishedLeaveMapLetterLabel]", "[lodgerBanishedLeaveMapLetterText]", nobles);
        FailResults(quest, questPart_LodgerLeave.outSignalLast_Kidnapped, "[lodgerKidnappedLeaveMapLetterLabel]", "[lodgerKidnappedLeaveMapLetterText]",
            nobles);
        FailResults(quest, questPart_LodgerLeave.outSignalPsychicRitualTarget, "[lodgerPsychicRitualTargetLabel]", "[lodgerPsychicRitualTargetText]", nobles);
        //Stellarch Fails
        var questPart_StellarchFails = new QuestPart_StellarchFails
        {
            stellarch = stellarch,
            outSignal = QuestGenUtility.HardcodedSignalWithQuestID("Parade.Stellarch.Invalid"),
            failSignals = new List<string>
            {
                QuestGenUtility.HardcodedTargetQuestTagWithQuestID("Parade.Stellarch.Destroyed"),
                QuestGenUtility.HardcodedTargetQuestTagWithQuestID("Parade.Stellarch.Kidnapped"),
                QuestGenUtility.HardcodedTargetQuestTagWithQuestID("Parade.Stellarch.Arrested"),
                QuestGenUtility.HardcodedTargetQuestTagWithQuestID("Parade.Stellarch.Banished")
            }
        };
        quest.AddPart(questPart_StellarchFails);
        quest.End(QuestEndOutcome.Fail, inSignal: questPart_StellarchFails.outSignal, signalListenMode: QuestPart.SignalListenMode.Always);
        //requirement to accept
        var questPart_requirementNoDanger = new QuestPart_RequirementsToAcceptNoDanger();
        questPart_requirementNoDanger.dangerTo = Faction.OfEmpire;
        questPart_requirementNoDanger.mapParent = map.Parent;
        quest.AddPart(questPart_requirementNoDanger);
        var questPart_RequirementsToAcceptPawnOnColonyMap = new QuestPart_RequirementsToAcceptPawnOnColonyMap();
        questPart_RequirementsToAcceptPawnOnColonyMap.pawn = stellarch;
        quest.AddPart(questPart_RequirementsToAcceptPawnOnColonyMap);
        var questPart_RequirementsToShuttleLandingArea = new QuestPart_RequirementsToShuttleLandingArea();
        questPart_RequirementsToShuttleLandingArea.mapParent = map.Parent;
        quest.AddPart(questPart_RequirementsToShuttleLandingArea);
        quest.AddPart(new QuestPart_RequirementsToAcceptParadeNoble { mapParent = map.Parent, stellarch = stellarch });


        //The success letter says the shuttle will depart on the player's command, which is
        //true once the parade hands it over, not after it has left and the credits roll
        quest.Letter(LetterDefOf.PositiveEvent, QuestGenUtility.HardcodedSignalWithQuestID("Parade.CeremonySuccess"),
            label: "[ParadeSuccessLetterLetterLabel]", text: "[ParadeSuccessLetterText]");
        //**Quest End Success
        quest.SignalPass(() =>
        {
            quest.End(QuestEndOutcome.Success, inSignal: pickupSuccess);
        }, pickupSuccess);
        //Set slates for descriptions
        slate.Set("nobleCount", nobleCount);
        slate.Set("nobleCountLessOne", nobleCount - 1);
    }

    private const int ParadeNobleCount = 20;

    // Picks the nobles who come to the parade, most senior first, and the Emperor it's held for.
    // The parade always has ParadeNobleCount nobles in the same ranks: 2 of the title right below the Emperor, 3 of the
    // next, and so on, which is what a hierarchy with the default nobles per title holds. Hierarchy members fill those
    // slots if they're free to attend. Any slot left over gets a noble made just for this quest, who doesn't join the
    // hierarchy, so its ranks don't end up overfilled. That covers a smaller hierarchy (fewer nobles per title in the
    // settings), nobles busy elsewhere, and in the extreme case, a hierarchy where everyone has died.
    private static List<Pawn> PickParadeNobles(Faction empire, out Pawn emperor)
    {
        var hierarchy = WorldComponent_Hierarchy.Instance;
        // Drops nobles who died since the last refresh and promotes others into their places, so the senior ranks are
        // full. Gaps it leaves at the bottom ranks are outside the parade's ranks.
        hierarchy.RefreshPawns(false);

        emperor = hierarchy.TitleHolders.FirstOrDefault(p => p is { Dead: false, Discarded: false } && p.royalty?.GetCurrentTitle(empire) == VFEE_DefOf.Emperor);
        if (emperor == null)
        {
            emperor = WorldComponent_Hierarchy.GenerateNobleFor(VFEE_DefOf.Emperor, false);
            QuestGen.AddToGeneratedPawns(emperor);
        }

        var nobles = new List<Pawn>(ParadeNobleCount);
        var slots = 2;
        for (var i = WorldComponent_Hierarchy.Titles.IndexOf(VFEE_DefOf.Emperor) - 1; i >= 0 && nobles.Count < ParadeNobleCount; i--, slots++)
        {
            var title = WorldComponent_Hierarchy.Titles[i];
            var wanted = Math.Min(slots, ParadeNobleCount - nobles.Count);
            var filled = 0;
            // TitleHolders is sorted by honor in ascending order within a rank, so go backwards to start with the most honored
            for (var j = hierarchy.TitleHolders.Count - 1; j >= 0 && filled < wanted; j--)
            {
                var pawn = hierarchy.TitleHolders[j];
                if (pawn.royalty?.GetCurrentTitle(empire) != title || !CanAttend(pawn, empire)) continue;
                nobles.Add(pawn);
                filled++;
            }

            for (; filled < wanted; filled++)
            {
                var pawn = WorldComponent_Hierarchy.GenerateNobleFor(title, false);
                QuestGen.AddToGeneratedPawns(pawn);
                nobles.Add(pawn);
            }
        }

        return nobles;
    }

    // A noble who's somewhere in the world, not on a map or travelling, and not already needed by another quest
    private static bool CanAttend(Pawn pawn, Faction empire) =>
        pawn is { Dead: false, Discarded: false, SpawnedOrAnyParentSpawned: false } && pawn.Faction == empire && !pawn.IsCaravanMember() &&
        !QuestUtility.IsReservedByQuestOrQuestBeingGenerated(pawn);

    private void FailResults(Quest quest, string onSignal, string letterLabel, string letterText, IEnumerable<Pawn> pawns)
    {
        quest.Letter(LetterDefOf.NegativeEvent, onSignal, text: letterText, label: letterLabel);
        quest.SignalPass(() => { quest.End(QuestEndOutcome.Fail, -5, Faction.OfEmpire, onSignal); }, onSignal);
    }
}
