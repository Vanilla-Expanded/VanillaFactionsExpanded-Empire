using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace VFEEmpire;

public class HonorWorker_Gallery : HonorWorker
{
    public override bool Available() =>
        base.Available() && Find.Maps.Where(m => m.IsPlayerHome)
           .SelectMany(m => m.GetComponent<MapComponent_RoyaltyTracker>().Galleries.ToList())
           .Any(room => room.GetStat(RoomStatDefOf.Impressiveness) > 200);
}

public class HonorWorker_ChildOf : HonorWorker
{
    public override bool Available() =>
        base.Available() && EmpireUtility.AllColonistsWithTitle().Any(p => p?.relations?.GetFirstDirectRelationPawn(PawnRelationDefOf.Parent) != null);
}

public class Honor_Child : Honor
{
    public override Pawn ExamplePawn =>
        EmpireUtility.AllColonistsWithTitle().FirstOrDefault(p => p?.relations?.GetFirstDirectRelationPawn(PawnRelationDefOf.Parent) != null)
     ?? base.ExamplePawn;

    // Not saved. The last parent used for the label, so the label can still
    // name them in the message sent when the parent is removed from the game.
    private Pawn lastParent;

    public override IEnumerable<NamedArgument> GetArguments()
    {
        var parent = Pawn?.relations?.GetFirstDirectRelationPawn(PawnRelationDefOf.Parent);
        if (parent != null)
            lastParent = parent;
        else
            parent = lastParent;

        return base.GetArguments()
           .Append(PawnRelationDefOf.Child.GetGenderSpecificLabelCap(Pawn).Named("CHILD"))
           .Append(parent.Named("PARENT"));
    }

    public override void PostAdded(Pawn pawn)
    {
        base.PostAdded(pawn);
        lastParent = null;
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        lastParent = null;
    }

    private static bool HasParent(Pawn p) => p?.relations?.GetFirstDirectRelationPawn(PawnRelationDefOf.Parent) != null;

    // Discarding a pawn clears its relations, so this also covers parents removed from the game
    public override bool IsValidFor(Pawn p, out string reason)
    {
        if (!base.IsValidFor(p, out reason)) return false;
        if (!HasParent(p))
        {
            reason = "VFEE.HonorLostReason.NoParent".Translate();
            return false;
        }

        return true;
    }

    public override bool CanAssignTo(Pawn p, out string reason)
    {
        if (!base.CanAssignTo(p, out reason)) return false;
        if (!HasParent(p))
        {
            reason = "VFEE.MustHaveParent".Translate();
            return false;
        }

        return true;
    }
}
