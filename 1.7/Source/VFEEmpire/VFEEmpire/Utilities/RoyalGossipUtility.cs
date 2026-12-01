using RimWorld;
using Waylith.Injection;

namespace VFEEmpire;

public static class RoyalGossipUtility
{
    public const int DefaultLastRoyalGossipTickValue = -100000;

    extension(Pawn_RoyaltyTracker tracker)
    {
        [InjectedField(Default = DefaultLastRoyalGossipTickValue)]
        public extern ref int LastRoyalGossipTick();
    }
}