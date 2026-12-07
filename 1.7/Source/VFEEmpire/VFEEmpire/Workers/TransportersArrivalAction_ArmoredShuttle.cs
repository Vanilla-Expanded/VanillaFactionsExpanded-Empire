using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace VFEEmpire;

// Wraps a vanilla arrival action for the evac shuttle permit called to a caravan, so the shuttle lands as an armored shuttle.
// The transporters don't carry a shuttle while travelling, so vanilla would generate a normal shuttle when landing.
// The shuttle is added only on arrival, as carrying it would hand it to the player if the arrival forms a caravan or drops pods instead.
// If the wrapped action is no longer valid on arrival, StillValid reports that and vanilla replaces this action with its usual fallback.
public class TransportersArrivalAction_ArmoredShuttle : TransportersArrivalAction
{
    private TransportersArrivalAction innerAction;

    public TransportersArrivalAction_ArmoredShuttle() { }

    public TransportersArrivalAction_ArmoredShuttle(TransportersArrivalAction innerAction) => this.innerAction = innerAction;

    // Only actions that land the transporters as a shuttle should be wrapped.
    // With no launchable, the only LandInSpecificCell vanilla offers comes from MapParent.GetShuttleFloatMenuOptions,
    // which always lands as a shuttle.
    public static TransportersArrivalAction WrapIfLandingAsShuttle(TransportersArrivalAction action) =>
        action is TransportersArrivalAction_LandInSpecificCell ? new TransportersArrivalAction_ArmoredShuttle(action) : action;

    public override bool GeneratesMap => innerAction?.GeneratesMap ?? false;

    public override FloatMenuAcceptanceReport StillValid(IEnumerable<IThingHolder> pods, PlanetTile destinationTile) =>
        innerAction?.StillValid(pods, destinationTile) ?? false;

    public override bool ShouldUseLongEvent(List<ActiveTransporterInfo> pods, PlanetTile tile) =>
        innerAction?.ShouldUseLongEvent(pods, tile) ?? false;

    public override void Arrived(List<ActiveTransporterInfo> transporters, PlanetTile tile)
    {
        if (innerAction == null)
            return;

        // Vanilla lands the shuttle the transporter carries, and generates one only if there's none.
        if (transporters.Count == 1 && transporters[0].GetShuttle() == null)
        {
            // Same settings vanilla uses for the shuttle it generates when landing, just with our def.
            var shuttle = QuestGen_Shuttle.GenerateShuttle(dropEverythingOnArrival: true, shuttleDef: VFEE_DefOf.VFEI_ArmoredShuttle);
            if (shuttle != null)
            {
                // Vanilla uses the shuttle's existing transport ship if it has one, so this makes it arrive with our ship def
                // (and its armored shuttle skyfaller) instead of the vanilla shuttle's.
                TransportShipMaker.MakeTransportShip(VFEE_DefOf.VFEE_Ship_ArmoredShuttle, null, shuttle);
                transporters[0].SetShuttle(shuttle);
            }
        }

        innerAction.Arrived(transporters, tile);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref innerAction, "innerAction");
    }
}
