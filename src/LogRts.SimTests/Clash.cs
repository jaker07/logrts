using System.Numerics;
using LogRts.Sim;
using LogRts.Sim.Ai;

namespace LogRts.SimTests;

/// <summary>
/// Two groups on open ground attack each other in the real battle, to set the campaign's auto-resolve by (PHASE4.md, C2):
///   -- campaigns --clash [--seeds=1-8]
/// Prints how much of each side is left when one of them has lost what makes a side retreat, and the exponent that fits.
/// </summary>
static class Clash
{
    /// <summary>The loss, as a share of its strength, at which a side is taken to be beaten.</summary>
    const float Beaten = 0.4f;
    const float MostSeconds = 600;

    static readonly float[] Ratios = { 0.5f, 0.75f, 1, 1.5f, 2, 3 };

    /// <summary>What an attacker had lost when the fight was decided, and what the defender had.</summary>
    internal readonly record struct Outcome(float Ratio, float LossA, float LossB, float Seconds);

    public static int Run(string[] args)
    {
        string? seeds = args.FirstOrDefault(a => a.StartsWith("--seeds="))?[8..];
        var range = (seeds ?? "1-8").Split('-');
        int first = int.Parse(range[0]), last = int.Parse(range[^1]);
        // The first side's ammunition as a share of a full load; the second always has a full one.
        float[] loads = { 1, 0.5f, 0.25f, 0.1f, 0 };
        var jobs = (from load in loads from ratio in Ratios from seed in Enumerable.Range(first, last - first + 1) select (load, ratio, seed)).ToArray();
        var found = new Outcome[jobs.Length];
        Parallel.For(0, jobs.Length, i => found[i] = Fight(jobs[i].ratio, jobs[i].load, jobs[i].seed));

        Console.WriteLine("ammo  ratio  strength   A lost   B lost   A won  minutes");
        foreach (float load in loads)
        {
            var points = new List<(float X, float Y)>();
            foreach (float ratio in Ratios)
            {
                var all = Enumerable.Range(0, jobs.Length).Where(i => jobs[i].load == load && jobs[i].ratio == ratio).Select(i => found[i]).ToList();
                float a = all.Average(o => o.LossA), b = all.Average(o => o.LossB), real = all.Average(o => o.Ratio);
                Console.WriteLine($"{load,4:0.00} {ratio,6:0.00} {real,9:0.00} {a,8:0.00} {b,8:0.00} {all.Count(o => o.LossB >= Beaten && o.LossB > o.LossA),4} of {all.Count} {all.Average(o => o.Seconds) / 60,6:0.0}");
                if (a > 0.01f && b > 0.01f) points.Add((MathF.Log(real), MathF.Log(b / a)));
            }
            if (points.Count < 2) continue;
            // log(lossB / lossA) = exponent * log(strengthA / strengthB) + 2 * log(effect of A's supply)
            float mx = points.Average(p => p.X), my = points.Average(p => p.Y);
            float slope = points.Sum(p => (p.X - mx) * (p.Y - my)) / points.Sum(p => (p.X - mx) * (p.X - mx));
            Console.WriteLine($"      exponent {slope:0.00}, at equal strength B loses {MathF.Exp(my - slope * mx):0.00} times what A does");
        }
        return 0;
    }

    /// <param name="ratio">The first side's vehicles for each of the second's.</param>
    /// <param name="load">The first side's ammunition, as a share of a full load.</param>
    internal static Outcome Fight(float ratio, float load, int seed)
    {
        var sim = Tests.OpenGround();
        // The same mix for both, of 28 vehicles together at even strength.
        const int size = 14;
        int countB = (int)MathF.Round(size / MathF.Sqrt(ratio));
        int countA = Math.Max(1, (int)MathF.Round(countB * ratio));
        // Seeded by its own numbers, so that a fight can be looked at again.
        var rng = new Rng((ulong)seed * 7919 + (ulong)(ratio * 100));
        var middle = ClearSpot(sim, rng);
        float angle = rng.Range(0, MathF.Tau);
        var along = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var a = Line(sim, Owners.Player, middle - along * 130, along, countA, load, rng);
        var b = Line(sim, Owners.Enemy, middle + along * 130, along, countB, 1, rng);
        float startA = StrengthOf(sim, a), startB = StrengthOf(sim, b);
        sim.AttackMove(a, middle + along * 130, Owners.Player);
        sim.AttackMove(b, middle - along * 130, Owners.Enemy);
        float lossA = 0, lossB = 0, seconds = 0;
        while (seconds < MostSeconds && lossA < Beaten && lossB < Beaten)
        {
            sim.Tick();
            seconds += BattleSim.TickSeconds;
            // Anyone who has stopped goes on: the groups are there to fight.
            if (sim.State.Tick % 100 == 0)
            {
                Go(sim, a, b, Owners.Player);
                Go(sim, b, a, Owners.Enemy);
            }
            lossA = 1 - StrengthOf(sim, a) / startA;
            lossB = 1 - StrengthOf(sim, b) / startB;
        }
        return new Outcome(startA / startB, lossA, lossB, seconds);
    }

    /// <summary>The most open ground among some places drawn, so that water and buildings don't decide the fight.</summary>
    static Vector2 ClearSpot(BattleSim sim, Rng rng)
    {
        float edge = 260, world = sim.Map.WorldSize;
        var best = new Vector2(world / 2);
        int most = -1;
        for (int k = 0; k < 40; k++)
        {
            var at = new Vector2(rng.Range(edge, world - edge), rng.Range(edge, world - edge));
            int open = 0;
            for (int z = -5; z <= 5; z++)
                for (int x = -5; x <= 5; x++)
                    if (sim.Map.PassableAt(at + new Vector2(x, z) * 40)) open++;
            if (open > most) (most, best) = (open, at);
        }
        return best;
    }

    static void Go(BattleSim sim, List<int> own, List<int> other, int owner)
    {
        var there = other.Where(id => sim.UnitIndex(id) >= 0).Select(id => sim.State.Units[sim.UnitIndex(id)].Pos).ToList();
        var idle = own.Where(id => sim.UnitIndex(id) is >= 0 and var i && sim.State.Units[i].Mode == UnitMode.Idle && sim.State.Units[i].Target == 0).ToList();
        if (there.Count > 0 && idle.Count > 0) sim.AttackMove(idle, there.Aggregate(Vector2.Zero, (sum, p) => sum + p) / there.Count, owner);
    }

    static List<int> Line(BattleSim sim, int owner, Vector2 center, Vector2 along, int count, float load, Rng rng)
    {
        var across = new Vector2(-along.Y, along.X);
        var ids = new List<int>();
        for (int i = 0; i < count; i++)
        {
            string type = (i % 7) switch { 0 or 2 or 4 or 6 => "main_battle_tank", 1 or 5 => "armed_robot", _ => "recon_vehicle" };
            var at = center + across * ((i % 10 - 4.5f) * 16 + rng.Range(-3, 3)) - along * (i / 10 * 18) * (owner == Owners.Player ? 1 : -1);
            int id = Tests.Drop(sim, type, owner, at);
            int index = sim.UnitIndex(id);
            sim.State.Units[index].Ammo = sim.Stats.Units[sim.State.Units[index].Type].AmmoCapacity * load;
            ids.Add(id);
        }
        return ids;
    }

    /// <summary>What is left of a group by health, whether or not it has ammunition.</summary>
    static float StrengthOf(BattleSim sim, List<int> ids)
    {
        float sum = 0;
        foreach (int id in ids)
            if (sim.UnitIndex(id) is >= 0 and var i) sum += Strength.Full(sim.Stats.Units[sim.State.Units[i].Type], sim.Data) * sim.State.Units[i].Health;
        return sum;
    }
}
