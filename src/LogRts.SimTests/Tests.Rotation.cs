using LogRts.Sim;
using LogRts.Campaign;
using OperationKind = LogRts.Campaign.OperationKind;

namespace LogRts.SimTests;

// Turning a building when it is placed: its footprint, the way a factory grows and lets vehicles out, and what keeps the turn.
public static partial class Tests
{
    /// <summary>Places a turned factory beside the headquarters, where there is room for its highest level, and builds it.</summary>
    static Building TurnedFactory(BattleSim sim, string type, int turn)
    {
        Fill(sim);
        int t = Data.Building(type), n = sim.Map.Size;
        var def = Data.Buildings[t];
        var (w, h) = def.Footprint(1, turn);
        bool Room(int cell)
        {
            int x = cell % n, z = cell / n;
            if (sim.CheckPlacement(t, x, z, Owners.Player, turn: turn) != null) return false;
            var (gx, gz, gw, gh) = BattleSim.Grown(x, z, w, h, turn, def.SizeAt(def.MaxLevel)[1]);
            for (int cz = gz - 2; cz < gz + gh + 2; cz++)
                for (int cx = gx - 2; cx < gx + gw + 2; cx++)
                    if (!sim.Map.Passable(sim.Map.Index(cx, cz)) || sim.Map.RoadCells[sim.Map.Index(cx, cz)] != 0) return false;
            return true;
        }
        int spot = sim.Map.Nearest(HqCell(sim), 40, Room);
        Check(spot >= 0, $"no room for a {type} at turn {turn}");
        Check(sim.PlaceBuilding(t, spot % n, spot / n, Owners.Player, turn) == null, "placing failed");
        var b = sim.State.Buildings[^1];
        int engineer = Add(sim, "engineering_vehicle", Owners.Player, Beside(sim, b));
        Check(sim.AssignBuild(new[] { engineer }, b.Id, Owners.Player) == null, "couldn't assign the engineer");
        Run(sim, 60);
        Check(b.Complete, $"the {type} at turn {turn} wasn't built");
        return b;
    }

    /// <summary>The side of the footprint that stays where it is as it grows: the one away from its front.</summary>
    static int BackEdge(Building b) => b.Turn switch { 1 => b.X + b.W, 2 => b.Z + b.H, 3 => b.X, _ => b.Z };

    static void TurnedGrows(int turn)
    {
        var sim = Bare();
        var def = Data.Buildings[Data.Building(UpgShop)];
        var shop = TurnedFactory(sim, UpgShop, turn);
        bool across = turn % 2 == 1;
        int width = def.Size[0];
        (int W, int H) Expected(int depth) => across ? (depth, width) : (width, depth);
        Check(shop.Turn == turn && (shop.W, shop.H) == Expected(def.Size[1]), $"turn {turn}: placed {shop.W}x{shop.H}");
        int back = BackEdge(shop);
        for (int level = 2; level <= def.MaxLevel; level++)
        {
            Fill(sim);
            Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, $"turn {turn}: the upgrade to {level} was refused");
            UpgTo(sim, shop, level);
            Check((shop.W, shop.H) == Expected(def.SizeAt(level)[1]), $"turn {turn}: level {level} is {shop.W}x{shop.H}");
            Check(BackEdge(shop) == back, $"turn {turn}: the back moved as it grew");
        }
        int cells = 0;
        for (int i = 0; i < sim.Map.Occupant.Length; i++)
            if (sim.Map.Occupant[i] == shop.Id)
            {
                cells++;
                int x = i % sim.Map.Size, z = i / sim.Map.Size;
                Check(x >= shop.X && x < shop.X + shop.W && z >= shop.Z && z < shop.Z + shop.H, $"turn {turn}: a cell outside the footprint");
            }
        Check(cells == shop.W * shop.H, $"turn {turn}: {cells} cells of {shop.W * shop.H}");

        // A save keeps the turn and the footprint.
        var loaded = SaveGame.Read(SaveGame.Write(sim), Data).FindBuilding(shop.Id)!;
        Check((loaded.Turn, loaded.X, loaded.Z, loaded.W, loaded.H) == (turn, shop.X, shop.Z, shop.W, shop.H), $"turn {turn}: lost in a save");

        // The battle reports it, the campaign keeps it, and the next battle has it turned the same way.
        var built = sim.Result().BuildingsBuilt.Single(b => b.Type == UpgShop);
        Check(built.Turn == turn && built.X == shop.X && built.Z == shop.Z, $"turn {turn}: the result says turn {built.Turn}");
        var war = AtBattle(OperationKind.Offensive);
        var there = new BattleResult { Outcome = "victory", Seconds = 600 };
        there.BuildingsBuilt.Add(built);
        war.EndBattle(there);
        var kept = war.StandingIn(At("ashfields")).Single();
        Check(kept.Turn == turn, $"turn {turn}: the campaign kept turn {kept.Turn}");
        var setup = Setup("sandbox");
        setup.Forces.Clear();
        setup.Region.ExactDeposits = true;
        setup.Structures.Add(new StructureSpec { Owner = Owners.Player, Type = UpgShop, Tag = StructureSpec.RestoredTag, X = kept.X, Z = kept.Z, Turn = kept.Turn, Level = kept.Level });
        var next = BattleSim.New(Data, setup);
        var back2 = Restored(next).Single();
        Check((back2.Turn, back2.X, back2.Z, back2.W, back2.H) == (turn, shop.X, shop.Z, shop.W, shop.H), $"turn {turn}: restored as {back2.W}x{back2.H} at turn {back2.Turn}");
        var report = next.Result().Structures.Single(s => s.Tag == StructureSpec.RestoredTag);
        Check(report.Turn == turn && report.X == shop.X && report.Z == shop.Z, $"turn {turn}: the report of a restored building");
    }

    public static void ABuildingPlacedUnturnedGrowsSouthAndKeepsItsTurn() => TurnedGrows(0);
    public static void ABuildingPlacedAtAQuarterTurnGrowsWest() => TurnedGrows(1);
    public static void ABuildingPlacedAtAHalfTurnGrowsNorth() => TurnedGrows(2);
    public static void ABuildingPlacedAtAThreeQuarterTurnGrowsEast() => TurnedGrows(3);

    public static void ATurnedFactoryNeedsRoomOnItsFrontToGrow()
    {
        var sim = Bare();
        var shop = TurnedFactory(sim, UpgShop, 1);
        Check(sim.StartUpgrade(shop.Id, Owners.Player) == null, "the upgrade was refused");
        Check(sim.HasRoomToUpgrade(shop), "no room though it is open ground");
        sim.Map.Occupant[sim.Map.Index(shop.X - 1, shop.Z)] = 9999; // to the west, its front
        Check(!sim.HasRoomToUpgrade(shop), "it would grow into what stands in front of it");
    }

    public static void AQuarterTurnSwapsAFootprintsWidthAndDepth()
    {
        var def = Data.Buildings[Data.Building("refinery")];
        Check(def.Size[0] != def.Size[1], "a square building shows nothing");
        for (int turn = 0; turn < 4; turn++)
        {
            var sim = Bare();
            var b = TurnedFactory(sim, "refinery", turn);
            bool across = turn % 2 == 1;
            Check(b.W == def.Size[across ? 1 : 0] && b.H == def.Size[across ? 0 : 1], $"turn {turn}: {b.W}x{b.H}");
        }
    }

    public static void VehiclesComeOutOfATurnedFactoryAtItsFront()
    {
        for (int turn = 1; turn < 4; turn++)
        {
            var sim = Bare();
            var plant = TurnedFactory(sim, "vehicle_plant", turn);
            Fill(sim);
            int type = Data.Unit("recon_vehicle"), before = sim.State.UnitCount;
            Check(sim.QueueUnit(plant.Id, type, Owners.Player) == null, $"turn {turn}: the order was refused");
            for (int t = 0; sim.State.UnitCount == before; t++)
            {
                Check(t < 3000, $"turn {turn}: nothing came out");
                sim.Tick();
            }
            var at = sim.State.Units[sim.State.UnitCount - 1].Pos;
            float cell = MapState.CellSize;
            bool front = turn == 1 ? at.X < plant.X * cell : turn == 2 ? at.Y < plant.Z * cell : at.X > (plant.X + plant.W) * cell;
            Check(front, $"turn {turn}: the vehicle came out at {at}, not at the front of {plant.X},{plant.Z} {plant.W}x{plant.H}");
        }
    }
}
