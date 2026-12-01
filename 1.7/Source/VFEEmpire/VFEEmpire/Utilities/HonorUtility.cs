using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;
using VFEEmpire.HarmonyPatches;
using Waylith.Injection;

namespace VFEEmpire;

public static class HonorUtility
{
    extension(Pawn_RoyaltyTracker royalty)
    {
        [InjectedField(Initializer = nameof(InitHonors))]
        public extern ref HonorsTracker Honors();
    }

    private static HonorsTracker InitHonors(Pawn_RoyaltyTracker royalty) => new(royalty.pawn);

    extension(Pawn pawn)
    {
        public HonorsTracker Honors() => pawn?.royalty?.Honors();

        public bool HasHonors() => pawn.Honors() is { } honors && honors.AllHonors.Any();

        public void AddHonor(Honor honor)
        {
            if (pawn?.royalty == null)
                return;

            pawn.royalty.Honors().AddHonor(honor);
            GameComponent_Honors.Instance.RemoveHonor(honor);
        }

        public void RemoveHonor(Honor honor)
        {
            if (pawn?.royalty == null)
                return;

            pawn.royalty.Honors().RemoveHonor(honor);
            GameComponent_Honors.Instance.AddHonor(honor);
        }

        public void RemoveAllHonors()
        {
            if (pawn.Honors() is not { } tracker)
                return;

            // Return the honors to the pool, like RemoveHonor does, so they can be acquired again
            var removed = tracker.AllHonors.ToList();
            tracker.RemoveAllHonors();
            foreach (var honor in removed)
                GameComponent_Honors.Instance.AddHonor(honor);
        }

        public void SaveHonors()
        {
            if (pawn?.royalty == null)
                return;

            Scribe_Deep.Look(ref pawn.royalty.Honors(), "vfee_honors", pawn);

            if (Scribe.mode is LoadSaveMode.PostLoadInit)
                pawn.royalty.Honors() ??= InitHonors(pawn.royalty);
        }
    }

    public static IEnumerable<Honor> Available() => GameComponent_Honors.Instance.GetAvailableHonors();


    public static Honor Generate(ref float points)
    {
        var pointsLocal = points;
        if (DefDatabase<HonorDef>.AllDefs.Where(def => def.Worker.Available() && def.value <= pointsLocal).TryRandomElement(out var def))
        {
            var honor = def.Worker.Generate();
            if (honor != null)
            {
                honor.PostMake();
                points -= def.value;
                return honor;
            }
        }

        return null;
    }

    extension(Name name)
    {
        public NameTripleTitle WithTitles(IEnumerable<string> titles)
        {
            if (name is not NameTripleTitle nameTitles)
                nameTitles = name switch
                {
                    NameTriple { First: var first, Nick: var nick, Last: var last } => new(first, nick, last),
                    NameSingle { Name: var str } => new(str, str, str),
                    _ => new()
                };
            nameTitles.SetTitles(titles);
            return nameTitles;
        }

        public Name StripTitles() =>
            name is NameTripleTitle { First: var first, Nick: var nick, Last: var last } ? new NameTriple(first, nick, last) : name;
    }

    public static IEnumerable<Honor> All() =>
        Available()
            .Concat(EmpireUtility.AllColonistsWithTitle().SelectMany(p => p.Honors()?.AllHonors ?? Enumerable.Empty<Honor>()))
            .Concat(Find.QuestManager.questsInDisplayOrder
                .Where(q => q.State is QuestState.NotYetAccepted or QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading)
                .OfType<QuestPart_Choice>()
                .SelectMany(c => c.choices)
                .SelectMany(c => c.rewards)
                .OfType<Reward_Honor>()
                .Where(r => r.Pending)
                .Select(r => r.Honor));

    [DebugAction("Pawns", allowedGameStates = AllowedGameStates.PlayingOnMap, actionType = DebugActionType.ToolMapForPawns)]
    public static void GrantRandomHonor(Pawn pawn)
    {
        if (pawn?.royalty == null)
            return;

        var points = 1000f;
        var honor = Generate(ref points);
        if (honor != null)
            pawn.AddHonor(honor);
        else
            Log.Error($"Failed to generate a random honor with {points} points.");
    }
}