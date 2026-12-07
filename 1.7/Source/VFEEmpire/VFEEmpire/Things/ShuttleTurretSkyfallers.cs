using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace VFEEmpire;

// Skyfallers for shuttles that are turrets (the armored shuttle). The skyfaller only draws the shuttle's own graphic,
// while a turret's top is drawn separately by Building_TurretGun, so without these the shuttle lands and takes off without its gun.
// While flying, the turret points towards the shuttle's front.

public class ShuttleIncoming_Turret : ShuttleIncoming
{
    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        base.DrawAt(drawLoc, flip);
        if (WorldComponent_GravshipController.GravshipRenderInProgess)
            return;

        var turret = SkyfallerTurretUtility.FindTurret(innerContainer);
        if (turret == null)
            return;

        GetDrawPositionAndRotation(ref drawLoc, out var extraRotation);
        SkyfallerTurretUtility.DrawTurretTop(turret.def, drawLoc, SkyfallerTurretUtility.ForwardAngle, extraRotation);
    }

    protected override void SpawnThings()
    {
        var turret = SkyfallerTurretUtility.FindTurret(innerContainer);
        base.SpawnThings();

        // Spawning resets the turret top to face the shuttle's orientation (north). Keep it facing forward instead,
        // so it doesn't jump on touchdown.
        if (turret is { Spawned: true, Top: not null })
            turret.Top.CurRotation = SkyfallerTurretUtility.ForwardAngle;
    }
}

public class FlyShipLeaving_Turret : FlyShipLeaving
{
    // Degrees per tick the turret turns towards the front after takeoff. Much faster than vanilla's idle turning
    // (0.26), so the turret can face forward (up to 180 degrees, 120 ticks) before the shuttle leaves the map (~220 ticks).
    private const float TurretTurnSpeed = 1.5f;

    // The shuttle's def and turret rotation are remembered when the skyfaller spawns. When the shuttle leaves the map
    // for good (no destination), vanilla destroys it before putting it in the skyfaller, and the container drops
    // destroyed things on its next tick, so the shuttle itself can't be looked up for the whole flight.
    private ThingDef turretDef;
    private float turretRotation;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref turretDef, "turretDef");
        Scribe_Values.Look(ref turretRotation, "turretRotation");
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        TryInitTurret();
    }

    protected override void Tick()
    {
        // Turn from wherever the turret pointed before takeoff towards the front, without snapping.
        if (TryInitTurret())
            turretRotation = Mathf.MoveTowardsAngle(turretRotation, SkyfallerTurretUtility.ForwardAngle, TurretTurnSpeed);

        base.Tick();
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        base.DrawAt(drawLoc, flip);
        if (WorldComponent_GravshipController.GravshipRenderInProgess)
            return;
        if (!TryInitTurret())
            return;

        GetDrawPositionAndRotation(ref drawLoc, out var extraRotation);
        SkyfallerTurretUtility.DrawTurretTop(turretDef, drawLoc, turretRotation, extraRotation);
    }

    // Starts from the rotation the turret had when the shuttle took off. Returns false if there's no turret.
    private bool TryInitTurret()
    {
        if (turretDef != null)
            return true;

        var turret = SkyfallerTurretUtility.FindTurret(innerContainer);
        if (turret == null)
            return false;

        turretDef = turret.def;
        turretRotation = turret.Top?.CurRotation ?? SkyfallerTurretUtility.ForwardAngle;
        return true;
    }
}

public static class SkyfallerTurretUtility
{
    // The shuttle's front (and its travel direction while landing or taking off) is east, which is 90 degrees.
    public const float ForwardAngle = 90f;

    // Keyed by def only, so it stays valid between games.
    private static readonly Dictionary<ThingDef, Material> flyingTurretTopMats = new();

    // Incoming skyfallers hold the shuttle directly, leaving ones hold an active transporter with the shuttle inside.
    public static Building_TurretGun FindTurret(ThingOwner container)
    {
        if (container == null)
            return null;

        for (var i = 0; i < container.Count; i++)
        {
            switch (container[i])
            {
                case Building_TurretGun turret:
                    return turret;
                case ActiveTransporter { Contents: { } contents }:
                {
                    if (contents.GetShuttle() is Building_TurretGun shuttle)
                        return shuttle;
                    var inner = FindTurret(contents.innerContainer);
                    if (inner != null)
                        return inner;
                    break;
                }
            }
        }

        return null;
    }

    // Mirrors TurretTop.DrawTurret, with the whole turret (offset included) rotated together with the skyfaller graphic.
    public static void DrawTurretTop(ThingDef turretDef, Vector3 drawLoc, float turretRotation, float extraRotation)
    {
        var building = turretDef.building;
        var mat = GetFlyingTurretTopMat(building);
        if (mat == null)
            return;

        var offset = new Vector3(building.turretTopOffset.x, 0f, building.turretTopOffset.y).RotatedBy(extraRotation);
        var pos = drawLoc + Altitudes.AltIncVect + offset;
        var rotation = (TurretTop.ArtworkRotation + turretRotation + extraRotation).ToQuat();
        var size = new Vector3(building.turretTopDrawSize, 1f, building.turretTopDrawSize);
        Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, rotation, size), mat, 0);
    }

    // Vanilla's turretTopMat uses the regular cutout shader, use the flying one to match the skyfaller graphic.
    private static Material GetFlyingTurretTopMat(BuildingProperties building)
    {
        var gunDef = building?.turretGunDef;
        if (gunDef?.graphicData == null)
            return null;

        if (!flyingTurretTopMats.TryGetValue(gunDef, out var mat))
            flyingTurretTopMats[gunDef] = mat = MaterialPool.MatFrom(gunDef.graphicData.texPath, ShaderDatabase.CutoutFlying);
        return mat;
    }
}
