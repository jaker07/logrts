using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, C3: what each terrain type looks like. Only to be looked at, after the campaign section.
public sealed partial class InputTest
{
    /// <summary>Photographs the battle map of one region of each terrain type, from high up and close by, without fog or interface.</summary>
    async Task Terrains()
    {
        _main.StartCampaign(1);
        await Frames(10);
        await RaidUs();
        var war = _main.Campaign!.Sim;
        var regions = war.Data.Theater.Regions;
        foreach (var type in Enumerable.Range(0, regions.Count).GroupBy(r => regions[r].Def.Terrain))
        {
            war.BattleOperation!.Target = type.First();
            war.State.Regions[type.First()].Controller = war.State.PlayerNation;
            foreach (var force in war.State.Forces.Where(f => f.Nation == war.State.PlayerNation)) force.Region = type.First();
            _main.StartBattle(war);
            _main.Paused = true;
            _main.Hud.Visible = false;
            foreach (var fog in _main.FindChildren("*", "", true, false).OfType<FogView>()) fog.Visible = false;
            var map = Sim.Map;
            _main.Rig.LookAtPoint(new Vector2(map.Size, map.Size * (type.Key == "coast" ? 1.35f : 1)) * MapState.CellSize / 2);
            _main.Rig.Set(1500, 0);
            await Snap($"terrain_{type.Key}");
            // Close by, where there is most of what the type is known for.
            float Telling(int cell) => type.Key switch
            {
                "forest" => map.GroundAt(cell) == Ground.Forest ? 1 : 0,
                "coast" => map.GroundAt(cell) == Ground.Water ? 1 : 0,
                "hills" => map.HeightAt(map.Center(cell)) / 40,
                "plains" => map.GroundAt(cell) is Ground.Grass or Ground.DryGrass ? 1 : 0,
                _ => map.GroundAt(cell) == Ground.Urban ? 1 : 0,
            };
            var spots = from z in Enumerable.Range(2, map.Size / 16 - 4) from x in Enumerable.Range(2, map.Size / 16 - 4) select (X: x * 16, Z: z * 16);
            var best = spots.MaxBy(s =>
            {
                float sum = 0;
                for (int z = -20; z <= 20; z += 2)
                    for (int x = -20; x <= 20; x += 2) sum += Telling(map.Index(s.X + x, s.Z + z));
                return sum;
            });
            // The shore, not the open sea.
            if (type.Key == "coast") best = (best.X + (map.Size / 2 - best.X) / 3, best.Z + (map.Size / 2 - best.Z) / 3);
            var at = map.Center(map.Index(best.X, best.Z));
            _main.Rig.LookAtPoint(new Vector2(at.X, at.Y));
            _main.Rig.Set(520, 0);
            await Snap($"terrain_{type.Key}_near");
            float near = await FrameTime();
            _main.Rig.Set(1500, 0);
            GD.Print($"      {type.Key}: {near:0.0} ms a frame close by, {await FrameTime():0.0} ms from high up");
        }
        _main.Hud.Visible = true;
    }

    /// <summary>Milliseconds a frame takes with nothing holding it back to the screen's rate.</summary>
    async Task<float> FrameTime()
    {
        var before = DisplayServer.WindowGetVsyncMode();
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        await Frames(30);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Frames(100);
        float each = (float)clock.Elapsed.TotalMilliseconds / 100;
        DisplayServer.WindowSetVsyncMode(before);
        return each;
    }
}
