using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace VFEEmpire;

[StaticConstructorOnStartup]
public class RoyalTitlePermitWorker_CallArmoredShuttle : RoyalTitlePermitWorker_CallIgnoreTemperature
{
    private static readonly Texture2D CommandTex = ContentFinder<Texture2D>.Get("UI/Commands/CallShuttle");

    public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
    {
        if (!CanHitTarget(target))
        {
            if (target.IsValid && showMessages) Messages.Message(def.LabelCap + ": " + "AbilityCannotHitTarget".Translate(), MessageTypeDefOf.RejectInput);

            return false;
        }

        var acceptanceReport = RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere(target, map);
        if (!acceptanceReport.Accepted) Messages.Message(acceptanceReport.Reason, new LookTargets(target.Cell, map), MessageTypeDefOf.RejectInput, false);

        return acceptanceReport.Accepted;
    }

    public override void DrawHighlight(LocalTargetInfo target)
    {
        GenDraw.DrawRadiusRing(caller.Position, def.royalAid.targetingRange, Color.white);
        DrawShuttleGhost(target, map);
    }

    public override void Call(IntVec3 cell)
    {
        if (caller.Spawned)
        {
            var thing = ThingMaker.MakeThing(VFEE_DefOf.VFEI_ArmoredShuttle);
            thing.TryGetComp<CompShuttle>().permitShuttle = true;
            var transportShip = TransportShipMaker.MakeTransportShip(VFEE_DefOf.VFEE_Ship_ArmoredShuttle, null, thing);
            transportShip.ArriveAt(cell, map.Parent);
            transportShip.AddJobs(ShipJobDefOf.WaitForever, ShipJobDefOf.Unload, ShipJobDefOf.FlyAway);
        }
    }

    public override void OnGUI(LocalTargetInfo target)
    {
        if (!target.IsValid || !RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere(target, map).Accepted) GenUI.DrawMouseAttachment(TexCommand.CannotShoot);
    }

    public static void DrawShuttleGhost(LocalTargetInfo target, Map map)
    {
        var ghostCol = RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere(target, map).Accepted
            ? Designator_Place.CanPlaceColor
            : Designator_Place.CannotPlaceColor;
        GhostDrawer.DrawGhostThing(target.Cell, Rot4.North, VFEE_DefOf.VFEI_ArmoredShuttle, VFEE_DefOf.VFEI_ArmoredShuttle.graphic, ghostCol,
            AltitudeLayer.Blueprint);
        var position = (target.Cell + IntVec3.South * 2).ToVector3ShiftedWithAltitude(AltitudeLayer.Blueprint);
        Graphics.DrawMesh(MeshPool.plane10, position, Quaternion.identity, GenDraw.InteractionCellMaterial, 0);
    }

    // Based on vanilla RoyalTitlePermitWorker_CallShuttle.GetCaravanGizmos, with an added layer blacklist check.
    public override IEnumerable<Gizmo> GetCaravanGizmos(Pawn pawn, Faction faction)
    {
        // Returns false if the permit isn't usable on the world map.
        if (!FillCaravanAidOption(pawn, faction, out var description, out var free, out var disableNotEnoughFavor))
            yield break;

        var caravan = pawn.GetCaravan();
        if (caravan == null)
            yield break;

        var command = new Command_Action
        {
            defaultLabel = def.LabelCap + " (" + pawn.LabelShort + ")",
            defaultDesc = description,
            icon = CommandTex,
            action = () => CallShuttleToCaravan(pawn, faction, free)
        };

        if (faction.HostileTo(Faction.OfPlayer))
            command.Disable("CommandCallRoyalAidFactionHostile".Translate(faction.Named("FACTION")));
        else if (def.layerBlacklist.Contains(caravan.Tile.LayerDef))
            command.Disable("CommandCallRoyalAidMapUnreachable".Translate(faction.Named("FACTION")));
        else if (disableNotEnoughFavor)
            command.Disable("CommandCallRoyalAidNotEnoughFavor".Translate());

        yield return command;
    }

    // Based on vanilla RoyalTitlePermitWorker_CallShuttle.CallShuttleToCaravan.
    // Like vanilla, the shuttle picks up the whole caravan and flies it to the chosen destination.
    private void CallShuttleToCaravan(Pawn caller, Faction faction, bool free)
    {
        var caravan = caller.GetCaravan();
        if (caravan == null)
            return;

        var caravanTile = caravan.Tile;
        var maxLaunchDistance = VFEE_DefOf.VFEE_Ship_ArmoredShuttle.maxLaunchDistance;
        var pods = Gen.YieldSingle<IThingHolder>(caravan);

        CameraJumper.TryJump(CameraJumper.GetWorldTarget(caravan));
        Find.WorldSelector.ClearSelection();
        Find.WorldTargeter.BeginTargeting(
            target => CompLaunchable.ChoseWorldTarget(target, caravanTile, pods, maxLaunchDistance, Launch, null),
            true,
            CompLaunchable.TargeterMouseAttachment,
            onUpdate: () =>
            {
                if (maxLaunchDistance <= 0)
                    return;
                var ringCenter = caravanTile;
                var selectedLayer = Find.WorldSelector.SelectedLayer;
                if (caravanTile.Layer != selectedLayer)
                    ringCenter = selectedLayer.GetClosestTile_NewTemp(caravanTile);
                GenDraw.DrawWorldRadiusRing(ringCenter, maxLaunchDistance);
            },
            extraLabelGetter: target => CompLaunchable.TargetingLabelGetter(target, caravanTile, maxLaunchDistance, pods, Launch, null));

        void Launch(PlanetTile destinationTile, TransportersArrivalAction arrivalAction)
        {
            var info = new ActiveTransporterInfo();
            info.innerContainer.TryAddRangeOrTransfer(CaravanInventoryUtility.AllInventoryItems(caravan));
            info.innerContainer.TryAddRangeOrTransfer(caravan.GetDirectlyHeldThings());
            caravan.Destroy();

            var travelling = (TravellingTransporters)WorldObjectMaker.MakeWorldObject(VFEE_DefOf.VFEE_Ship_ArmoredShuttle.worldObject);
            // Like CaravanShuttleUtility.LaunchShuttle, start on the destination's layer if it's a different one.
            var startTile = caravanTile;
            if (startTile.Layer != destinationTile.Layer)
                startTile = destinationTile.Layer.GetClosestTile_NewTemp(startTile);
            travelling.Tile = startTile;
            travelling.SetFaction(Faction.OfPlayer);
            travelling.destinationTile = destinationTile;
            // Makes a shuttle landing use our armored shuttle rather than vanilla's.
            travelling.arrivalAction = TransportersArrivalAction_ArmoredShuttle.WrapIfLandingAsShuttle(arrivalAction);
            travelling.AddTransporter(info, true);
            Find.WorldObjects.Add(travelling);
            Find.WorldTargeter.StopTargeting();

            caller.royalty.GetPermit(def, faction).Notify_Used();
            if (!free)
                caller.royalty.TryRemoveFavor(faction, def.royalAid.favorCost);
        }
    }
}