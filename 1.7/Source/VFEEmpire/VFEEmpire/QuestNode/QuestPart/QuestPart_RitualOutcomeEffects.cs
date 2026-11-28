using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using Verse;
using UnityEngine;
using RimWorld.Planet;
using RimWorld.QuestGen;

namespace VFEEmpire
{
   
    public class QuestPart_RitualOutcomeEffects : QuestPart_AddQuest
    {
        public override Slate GetSlate()
        {
            Slate slate = new();
            slate.Set("rewardGiver", leadNoble);
            slate.Set("marketValueRange", MarketValueRange, false);
            //The gift goes to the map that hosted the event, not a random colony map
            var map = leadNoble?.MapHeld;
            if (map != null) slate.Set("map", map);
            var outcomeString = outcomeDef.outcomeChances.FirstOrDefault(x => x.positivityIndex == outcomeIndex).label;
            //The outcome label is a title ("Enjoyable"); the gift letter uses it mid-sentence
            slate.Set("outcome", outcomeString.UncapitalizeFirst());
            return slate;
        }
        public override QuestScriptDef QuestDef => questScript;
        public override bool CanAdd => outcomeIndex != -2;
        private FloatRange MarketValueRange
        {
            get
            {
                FloatRange floatRange = new();
                // Outcome positivity indices are -2, -1, 1 and 2 (no 0), so the old "> 2" check sent every outcome,
                // amazing ones included, to the 0..half branch below
                if (outcomeIndex > 0)
                {
                    floatRange.min = initMarkValue;
                    floatRange.max = initMarkValue * outcomeIndex * 1.5f;
                }
                else
                {
                    floatRange.min = initMarkValue/4;
                    floatRange.max = initMarkValue/2;
                }
                return floatRange;
            }
        }
        public override void Notify_QuestSignalReceived(Signal signal)
        {
            
            if (signal.tag == inSignal)
            {
                if (!signal.args.TryGetArg<int>("OUTCOME", out var outcome) )
                {
                    return;
                }
                outcomeIndex = outcome;
                if(outcomeIndex < -1)
                {
                    return;
                }
            }
            base.Notify_QuestSignalReceived(signal);
        }
        public override void Notify_PreCleanup()
        {
            base.Notify_PreCleanup();

        }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initMarkValue, "initMarkValue");
            Scribe_Values.Look(ref outcomeIndex, "outcomeIndex");
            Scribe_Defs.Look(ref outcomeDef, "outcomeDef");
            Scribe_Defs.Look(ref questScript, "questScript");
            Scribe_References.Look(ref leadNoble, "leadNoble");
        }
        //Ritual outcome themselves are not exposable so storing index

        public QuestScriptDef questScript;
        public float initMarkValue;
        public Pawn leadNoble;
        public RitualOutcomeEffectDef outcomeDef;
        public int outcomeIndex;

    }
}
