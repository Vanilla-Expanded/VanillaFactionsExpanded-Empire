using RimWorld;
using Verse;
using Waylith.Injection;

namespace VFEEmpire;

public static class ArtUtility
{
    extension(CompArt art)
    {
        [InjectedField]
        public extern ref Pawn ArtCreator();
    }
}