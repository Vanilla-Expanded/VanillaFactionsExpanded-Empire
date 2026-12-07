
using RimWorld;
using Verse;


namespace VFEEmpire
{
    
    public class QuestPart_Absolver : QuestPart
    {

        public override void Notify_QuestSignalReceived(Signal signal)
        {            
            if(signal.tag == inSignal && recursion <= 5 && !Faction.OfEmpire.HostileTo(Faction.OfPlayer)) //To prevent weird abuses max 4 absolvers
            {
                // The caller may have moved somewhere royal aid can't reach since the permit was used.
                var map = FindReplacementMap(acceptee);
                if (map == null)
                    return;
                float durationDays = InternalDefOf.VFEI_CallAbsolver.royalAid.aidDurationDays - ((parent.TicksSinceAccepted + existingDuration )/ 60000f);
                RoyalTitlePermitWorker_CallAbsolver.CallAbsolver(acceptee, map, Faction.OfEmpire, durationDays, recursion++);
            }
        }

        private static Map FindReplacementMap(Pawn pawn)
        {
            var map = pawn?.MapHeld;

            // Pocket maps that don't allow royal aid (or are underground) can't be reached,
            // so send the replacement to the map the pocket map is attached to instead.
            // The depth limit guards against a pocket map chain that loops back on itself.
            // It's 1/8th of the game's 128 active map limit, far more than any real chain needs.
            for (var depth = 0; depth < 16 &&map is { IsPocketMap: true } && !CanReceiveAid(map); depth++)
                map = map.PocketMapParent?.sourceMap;

            return map != null && CanReceiveAid(map) ? map : null;
        }

        private static bool CanReceiveAid(Map map)
        {
            if (map.generatorDef is { } generator && (generator.isUnderground || (map.IsPocketMap && generator.disableCallAid)))
                return false;
            var layerBlacklist = InternalDefOf.VFEI_CallAbsolver.layerBlacklist;
            return !map.Tile.Valid || layerBlacklist.NullOrEmpty() || !layerBlacklist.Contains(map.Tile.LayerDef);
        }


        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref existingDuration, "existingDuration");
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Values.Look(ref recursion, "recursion");
            Scribe_References.Look(ref acceptee, "acceptee");
            Scribe_References.Look(ref parent, "parent");
        }

        public int existingDuration;
        public string inSignal;
        public Pawn acceptee;
        public Quest parent;
        public int recursion;
    }
}
