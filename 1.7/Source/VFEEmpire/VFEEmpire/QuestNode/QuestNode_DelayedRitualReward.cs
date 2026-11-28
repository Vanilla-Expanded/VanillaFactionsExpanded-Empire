using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RimWorld;
using Verse;
using RimWorld.QuestGen;
using UnityEngine;

namespace VFEEmpire
{
    public class QuestNode_DelayedRitualReward : QuestNode
    {
        protected override void RunInt()
        {
            var quest = QuestGen.quest;
            var slate = QuestGen.slate;
            var map = slate.Get<Map>("map") ?? QuestGen_Get.GetMap();
            var marketValue = slate.Get<FloatRange>("marketValueRange");
            var giver = slate.Get<Pawn>("rewardGiver");
            quest.ReservePawns(Gen.YieldSingle<Pawn>(giver));
            int delay = Rand.Range(2, 10) * 60000;
            slate.Set<int>("rewardDelayTicks", delay, false);
            quest.Delay(delay, () =>
            {
                ThingSetMakerParams parms = default(ThingSetMakerParams);
                parms.totalMarketValueRange = marketValue;
                parms.qualityGenerator = QualityGenerator.Reward;
                parms.makingFaction = Faction.OfEmpire;
                List<Thing> rewards = ThingSetMakerDefOf.Reward_ItemsStandard.root.Generate(parms);
                //A low value range can roll no items, and drop pods with nothing in them send no letter
                // if (rewards.NullOrEmpty())
                {
                    //Split into stacks no larger than the stack limit; spawning a bigger stack truncates it
                    var remaining = Mathf.Max(1, Mathf.RoundToInt(marketValue.Average / ThingDefOf.Silver.BaseMarketValue));
                    rewards = [];
                    while (remaining > 0)
                    {
                        var silver = ThingMaker.MakeThing(ThingDefOf.Silver);
                        silver.stackCount = Mathf.Min(remaining, ThingDefOf.Silver.stackLimit);
                        remaining -= silver.stackCount;
                        rewards.Add(silver);
                    }
                }
                slate.Set("listOfRewards", GenLabel.ThingsLabel(rewards, "  - "), false);
                quest.DropPods(map.Parent, rewards, "[rewardLetterLabel]", null, "[rewardLetterText]", null, new bool?(true), true, false, false, null, null, QuestPart.SignalListenMode.OngoingOnly, null, true, false, false);
                //Named, so this binds to QuestGen's End and ends the quest when the delay does. A bare
                //bool second argument picks Quest.End(outcome, sendLetter) instead, which ran here, while
                //the quest was being generated, and ended it before the gift could arrive
                quest.End(QuestEndOutcome.Unknown, sendStandardLetter: false);

            },debugLabel: "VFEE_RewardDelay", signalListenMode: QuestPart.SignalListenMode.OngoingOnly);
        }
        protected override bool TestRunInt(Slate slate)
        {
            return slate.Get<Pawn>("rewardGiver", null, false) != null && slate.TryGet<FloatRange>("marketValueRange", out var floatRange, false) && QuestGen_Get.GetMap() != null;
        }
    }
}
