using System.Numerics;
using LogRts.Sim;

namespace LogRts.SimTests;

// The player's formations: who stands where, how they fit the ground, and how a company keeps its own.
public static partial class Tests
{
    static readonly string[] Mixed =
    {
        "main_battle_tank", "main_battle_tank", "main_battle_tank", "main_battle_tank", "armed_robot", "armed_robot", "armed_robot", "recon_vehicle", "recon_vehicle",
        "drone_launcher", "mobile_command_post", "jammer_vehicle", "fuel_tanker", "supply_truck", "field_maintenance_vehicle",
    };

    /// <summary>A company of every kind, in a heap on open ground.</summary>
    static (BattleSim Sim, List<int> Ids) Gathered(int number = 1, float side = 0, BattleSim? on = null)
    {
        var sim = on ?? Bare();
        if (on == null)
        {
            // Meadow all over, so that the way is straight and nothing stands about.
            Array.Fill(sim.Map.GroundCells, (byte)Ground.Grass);
            Array.Fill(sim.Map.RoadCells, (byte)0);
            sim.Map.RebuildCosts();
            sim.NoDeaths = true;
        }
        var ids = Mixed.Select((type, k) => Put(sim, type, FromHq(sim, 260 + k % 4 * 14, side + k / 4 * 14))).ToList();
        sim.FormCompany(number, ids, Owners.Player);
        return (sim, ids);
    }

    static string TypeOf(BattleSim sim, int id) => Data.Units[Get(sim, id).Type].Id;
    static bool Fights(string type) => type is "main_battle_tank" or "armed_robot" or "recon_vehicle";
    static readonly Vector2 North = new(0, -1);

    public static void FormationsPutEveryVehicleWhereItsWorkIs()
    {
        var (sim, ids) = Gathered();
        var to = FromHq(sim, 600, 0);
        foreach (var shape in new[] { Formation.Column, Formation.Line, Formation.Wedge })
        {
            var plan = sim.PlanMove(ids, to, Owners.Player, new Placement(North, 1, shape));
            Check(plan.Count == ids.Count && plan.Select(p => p.Unit).Distinct().Count() == ids.Count, $"{shape}: not a place for each");
            float Ahead(PlannedPlace p) => Vector2.Dot(p.At - to, North);
            float Side(PlannedPlace p) => p.At.X - to.X;
            var fighters = plan.Where(p => Fights(TypeOf(sim, p.Unit))).ToList();
            var support = plan.Where(p => p.Support).ToList();
            Check(support.Count == 5, $"{shape}: {support.Count} support vehicles");
            for (int a = 0; a < plan.Count; a++)
                for (int b = a + 1; b < plan.Count; b++) Check(Vector2.Distance(plan[a].At, plan[b].At) > 5, $"{shape}: two in one place");
            if (shape == Formation.Column)
            {
                Check(plan.Max(Side) - plan.Min(Side) < 16, "the column is wider than two vehicles");
                Check(TypeOf(sim, plan.MaxBy(Ahead).Unit) == "recon_vehicle", "no scout leads the column");
                Check(Fights(TypeOf(sim, plan.MinBy(Ahead).Unit)), "nobody guards the column's rear");
                continue;
            }
            Check(support.Max(Ahead) < fighters.Min(Ahead), $"{shape}: support stands among the fighting vehicles");
            Check(support.Min(Side) > fighters.Min(Side) && support.Max(Side) < fighters.Max(Side), $"{shape}: support stands on a flank");
            var scouts = plan.Where(p => TypeOf(sim, p.Unit) == "recon_vehicle").Select(Side).Order().ToList();
            Check(scouts[0] <= fighters.Min(Side) + 12 && scouts[1] >= fighters.Max(Side) - 12, $"{shape}: the scouts aren't at the ends");
            Check(plan.Where(p => TypeOf(sim, p.Unit) is "mobile_command_post" or "jammer_vehicle").Min(Ahead) > plan.Where(p => TypeOf(sim, p.Unit) is "fuel_tanker" or "supply_truck").Max(Ahead),
                $"{shape}: the command post stands behind the tankers");
            if (shape == Formation.Wedge) Check(TypeOf(sim, plan.MaxBy(Ahead).Unit) == "main_battle_tank", "no tank at the tip");
            // Drawn wider when asked to.
            var wide = sim.PlanMove(ids, to, Owners.Player, new Placement(North, 2, shape));
            Check(wide.Max(Side) - wide.Min(Side) > 1.6f * (plan.Max(Side) - plan.Min(Side)), $"{shape}: twice the spacing isn't wider");
        }
        // Planning is only looking.
        Check(ids.All(id => Get(sim, id).Mode == UnitMode.Idle || Get(sim, id).March != 0) && sim.ShapeOf(ids) == Formation.Block, "the plan gave orders");
    }

    public static void ACompanyMarchesInItsFormationAndKeepsIt()
    {
        var (sim, ids) = Gathered();
        var to = FromHq(sim, 800, 0);
        var plan = sim.PlanMove(ids, to, Owners.Player, new Placement(North, 1.5f, Formation.Line)).ToDictionary(p => p.Unit, p => p.At);
        Check(sim.MoveUnits(ids, to, Owners.Player, new Placement(North, 1.5f, Formation.Line)) == null, "refused");
        Check(ids.All(id => Vector2.Distance(Get(sim, id).Slot, plan[id]) < 0.1f), "the markers don't show where they go");
        // Spread out on the way as well, not in a heap until they arrive.
        float widest = 0;
        for (int s = 0; s < 240 && ids.Any(id => Get(sim, id).Mode == UnitMode.Moving); s++)
        {
            Run(sim, 1);
            var tank = ids.Where(id => Fights(TypeOf(sim, id))).Select(id => Get(sim, id)).ToList();
            var middle = tank.Aggregate(Vector2.Zero, (sum, u) => sum + u.Pos) / tank.Count;
            if (Vector2.Distance(middle, to) is < 170 or > 480) continue;
            var ahead = Vector2.Normalize(to - middle);
            var across = tank.Select(u => Vector2.Dot(u.Pos - middle, new Vector2(-ahead.Y, ahead.X))).ToList();
            widest = MathF.Max(widest, across.Max() - across.Min());
        }
        Check(widest > 70, $"the line was only {widest:0} m wide on the way");
        Check(ids.All(id => Vector2.Distance(Get(sim, id).Pos, plan[id]) < 8), "not all of them reached their places");
        Run(sim, 5);
        Check(ids.All(id => MathF.Abs(MathF.IEEERemainder(Get(sim, id).Heading, MathF.Tau)) < 0.1f), "they don't face where they were told to");

        // The next plain order, a halt and a newcomer all keep it, and so does a save.
        sim = SaveGame.Read(SaveGame.Write(sim), Data);
        sim.MoveUnits(ids, FromHq(sim, 500, 0), Owners.Player);
        Check(sim.ShapeOf(ids) == Formation.Line && Get(sim, ids[0]).Spread == 1.5f, "it forgot its formation");
        sim.StopUnits(ids, Owners.Player);
        Check(sim.ShapeOf(ids) == Formation.Line, "it forgot its formation on halting");
        int late = Put(sim, "main_battle_tank", FromHq(sim, 420, 60));
        sim.JoinCompany(late, 1, Owners.Player);
        Check(Get(sim, late).Shape == Formation.Line, "a newcomer has a formation of its own");
    }

    public static void AFormationIsChangedStandingAndOnTheMove()
    {
        var (sim, ids) = Gathered();
        var to = FromHq(sim, 800, 0);
        sim.AttackMove(ids, to, Owners.Player, new Placement(North, 0, Formation.Line));
        Run(sim, 5);
        Check(sim.SetFormation(ids, Formation.Wedge, Owners.Player) == null, "refused");
        var middle = ids.Aggregate(Vector2.Zero, (sum, id) => sum + Get(sim, id).Slot) / ids.Count;
        Check(ids.All(id => Get(sim, id) is { Shape: Formation.Wedge, Order: UnitOrder.AttackMove, Mode: UnitMode.Moving }), "the attack was called off, or some kept the old formation");
        Check(Vector2.Distance(middle, to) < 40, $"it goes {Vector2.Distance(middle, to):0} m from where it was sent");
        Check(MathF.Abs(MathF.IEEERemainder(Get(sim, ids[0]).Face, MathF.Tau)) < 0.01f, "it faces another way");
        for (int s = 0; s < 40 && ids.Any(id => Get(sim, id).Mode == UnitMode.Moving); s++) Run(sim, 5);

        // A short click moves it as it stands; a long one draws it up anew, facing the way it goes.
        var before = ids.ToDictionary(id => id, id => Get(sim, id).Slot);
        var at = ids.Aggregate(Vector2.Zero, (sum, id) => sum + Get(sim, id).Pos) / ids.Count;
        var by = new Vector2(24, 0);
        sim.MoveUnits(ids, at + by, Owners.Player, new Placement(Nudge: true));
        Check(ids.All(id => Vector2.Distance(Get(sim, id).Slot, before[id] + by) < 1.5f), "a short move rearranged it");
        for (int s = 0; s < 20 && ids.Any(id => Get(sim, id).Mode == UnitMode.Moving); s++) Run(sim, 2);
        sim.MoveUnits(ids, at + new Vector2(250, 0), Owners.Player, new Placement(Nudge: true));
        Check(MathF.Abs(MathF.IEEERemainder(Get(sim, ids[0]).Face + MathF.PI / 2, MathF.Tau)) < 0.5f, "a long move kept the old facing");

        // Standing, it draws up on the spot.
        sim.StopUnits(ids, Owners.Player);
        for (int s = 0; s < 20 && ids.Any(id => Get(sim, id).Mode == UnitMode.Moving); s++) Run(sim, 2);
        at = ids.Aggregate(Vector2.Zero, (sum, id) => sum + Get(sim, id).Pos) / ids.Count;
        sim.SetFormation(ids, Formation.Column, Owners.Player);
        Check(ids.All(id => Vector2.Distance(Get(sim, id).Slot, at) < 130) && ids.Any(id => Get(sim, id).Mode == UnitMode.Moving), "it doesn't draw up where it stands");
        // Vehicles in no company don't gather from all over the map for it.
        int loose = Put(sim, "main_battle_tank", FromHq(sim, 300, 200));
        sim.SetFormation(new[] { loose, ids[0] }, Formation.Line, Owners.Player);
        Check(Get(sim, loose) is { Shape: Formation.Line, Mode: UnitMode.Idle }, "a loose vehicle drove off");
    }

    public static void AFormationFitsTheGroundItIsPutOn()
    {
        var (sim, ids) = Gathered();
        var to = FromHq(sim, 700, 0);
        // Water on one side of the place: nobody is sent into it, or across it.
        float shore = to.X + 30;
        Flood(sim, shore);
        var plan = sim.PlanMove(ids, to, Owners.Player, new Placement(North, 2, Formation.Line));
        Check(plan.All(p => sim.Map.PassableAt(p.At) && p.At.X < shore + 8), "somebody would stand in the water or beyond it");
        Check(plan.Select(p => sim.Map.CellAt(p.At)).Distinct().Count() > ids.Count * 0.8f, "they are heaped up at the shore");
        // Woods close to the line's places are made use of.
        var fighters = plan.Where(p => Fights(TypeOf(sim, p.Unit))).ToList();
        Check(plan.All(p => !p.Hidden), "hidden without trees");
        foreach (var p in fighters.Where(p => p.At.X < to.X))
            sim.Map.GroundCells[sim.Map.Nearest(sim.Map.CellAt(p.At + new Vector2(0, -12)), 3, sim.Map.Passable)] = (byte)Ground.Forest;
        sim.Map.RebuildCosts();
        var hidden = sim.PlanMove(ids, to, Owners.Player, new Placement(North, 2, Formation.Line));
        Check(hidden.Count(p => p.Hidden) >= 3, $"only {hidden.Count(p => p.Hidden)} make use of the woods");
        var wedge = sim.PlanMove(ids, to, Owners.Player, new Placement(North, 2, Formation.Wedge));
        Check(wedge.All(p => sim.Map.PassableAt(p.At)), "a wedge reaches into the water");
    }

    public static void AFormationGetsThroughAGapAndWidensAgain()
    {
        var (sim, ids) = Gathered();
        // A wall of water across the way with one gap of two cells.
        float x = FromHq(sim, 520, 0).X;
        Flood(sim, x);
        int gap = (int)(FromHq(sim, 520, 0).Y / MapState.CellSize);
        for (int z = gap; z < gap + 2; z++)
            for (int k = 0; k < 3; k++) sim.Map.GroundCells[sim.Map.Index((int)(x / MapState.CellSize) + k, z)] = (byte)Ground.Grass;
        sim.Map.RebuildCosts();
        var to = FromHq(sim, 1000, 0);
        sim.MoveUnits(ids, to, Owners.Player, new Placement(default, 1.5f, Formation.Line));
        for (int s = 0; s < 80 && ids.Any(id => Get(sim, id).Mode == UnitMode.Moving); s++) Run(sim, 5);
        var late = ids.Where(id => Vector2.Distance(Get(sim, id).Pos, Get(sim, id).Slot) > 8).ToList();
        Check(late.Count == 0, $"{late.Count} didn't get to their places: {string.Join(", ", late.Select(id => $"{TypeOf(sim, id)} {Vector2.Distance(Get(sim, id).Pos, Get(sim, id).Slot):0} m"))}");
    }

    public static void SeveralCompaniesDrawUpSideBySide()
    {
        var (sim, first) = Gathered(1);
        var (_, second) = Gathered(2, 150, sim);
        sim.SetFormation(second, Formation.Wedge, Owners.Player);
        var to = FromHq(sim, 800, 60);
        var both = first.Concat(second).ToList();
        sim.MoveUnits(both, to, Owners.Player, new Placement(North));
        var (a, b) = (first.Select(id => Get(sim, id)).ToList(), second.Select(id => Get(sim, id)).ToList());
        Check(a.All(u => u.March == a[0].March && u.Shape == Formation.Block) && b.All(u => u.March == b[0].March && u.Shape == Formation.Wedge) && a[0].March != b[0].March,
            "they don't march as two companies, each in its own formation");
        Check(a.Max(u => u.Slot.X) < b.Min(u => u.Slot.X) || b.Max(u => u.Slot.X) < a.Min(u => u.Slot.X), "their places overlap");
    }
}
