using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace VFEEmpire;

//The grand ball, art exhibit and parade bring their guests on a shuttle and walk them back to it at the end
public interface ILordJobGuestsLeaveOnShuttle
{
    //Leaving, with someone still on the map and not aboard the shuttle
    bool GuestsStillHere { get; }

    //Set when the quest ended with the guests still here. The lord is then left to walk them to the shuttle, and
    //removes itself once they're all aboard or gone
    bool ReleasedByQuest { get; set; }
}

public static class GuestShuttleUtility
{
    public static bool GuestsStillHere(Lord lord, LordToil exitToil, Thing shuttle)
    {
        if (lord == null || exitToil == null || lord.CurLordToil != exitToil) return false;
        //Counts a downed guest being carried, who isn't spawned
        var aboard = shuttle.TryGetComp<CompTransporter>()?.innerContainer;
        return lord.ownedPawns.Any(x => !x.Dead && x.MapHeld == lord.Map && (aboard == null || !aboard.Contains(x)));
    }

    //For the quest parts' Cleanup. The quest can end with the guests still here: failed because one of them died, for
    //example. The quest ended signal sent just before this sends the lord to its exit toil to walk them to the shuttle,
    //and removing it now left them without one, so they walked off the map instead and stranded the shuttle
    public static void EndLordForQuest(Map map, Lord lord)
    {
        if (lord == null || map?.lordManager?.lords?.Contains(lord) != true) return;
        if (lord.LordJob is ILordJobGuestsLeaveOnShuttle { GuestsStillHere: true } job)
            job.ReleasedByQuest = true;
        else
            map.lordManager.RemoveLord(lord); //The lord never gets removed due to Lord:CanExistWithoutPawns
    }

    //For LordJobTick, once the quest has let the lord go
    public static void TickReleasedLord(Lord lord)
    {
        if (lord.LordJob is ILordJobGuestsLeaveOnShuttle { ReleasedByQuest: true, GuestsStillHere: false })
            lord.lordManager.RemoveLord(lord);
    }

    //A guest who left the lord for good. Without this, a noble who leaves on foot or dies stays in requiredPawns,
    //AllRequiredThingsLoaded never comes true, and with the wait job's leaveImmediatelyWhenSatisfied set, that both
    //blocks SendAway and hides the Send shuttle gizmo, so the shuttle is stranded with no way to send it.
    //The wait job is also sent away once none of the guests are left. Its check reads MapHeld.PocketMapParent of every
    //guest not on the map, which throws every second for one that walked off the map, or whose corpse is gone. They
    //aren't coming back, so they're taken off that list too
    public static void ForgetGuest(Thing shuttle, Pawn p, bool keepRequired = false)
    {
        var compShuttle = shuttle.TryGetComp<CompShuttle>();
        if (compShuttle == null) return;
        if (!keepRequired) compShuttle.requiredPawns?.Remove(p);
        if (compShuttle.shipParent?.curJob is ShipJob_Wait wait) wait.sendAwayIfAllDespawned?.Remove(p);
    }
}
