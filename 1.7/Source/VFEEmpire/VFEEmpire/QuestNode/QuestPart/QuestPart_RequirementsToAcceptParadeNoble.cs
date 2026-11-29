using RimWorld;
using RimWorld.Planet;
using Verse;

namespace VFEEmpire;

//The parade can only start with at least one titled colonist besides the stellarch to join it as a noble
//(RitualSpectatorFilter_Titled), so the quest can't be accepted without one on the parade's map.
public class QuestPart_RequirementsToAcceptParadeNoble : QuestPart_RequirementsToAccept
{
    public MapParent mapParent;
    public Pawn stellarch;

    public override AcceptanceReport CanAccept()
    {
        var map = mapParent?.Map;
        var empire = Faction.OfEmpire;
        if (map == null || empire == null)
            return true;

        if (map.mapPawns.FreeColonistsSpawned.Any(p => p != stellarch && !p.IsQuestLodger() && p.royalty?.HasAnyTitleIn(empire) == true))
            return true;

        return "VFEE.Parade.NobleUnmet".Translate();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref stellarch, "stellarch");
    }
}
