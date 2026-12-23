using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, A4: what stands in a region. Only to be looked at, after the campaign section.
public sealed partial class InputTest
{
    /// <summary>Photographs six regions as their holder's battle, from high up and at the industry; one of them fortified and with the best roads and rails.</summary>
    async Task WhatStandsThere()
    {
        _main.StartCampaign(1);
        await Frames(10);
        await RaidUs();
        var war = _main.Campaign!.Sim;
        foreach (string id in new[] { "ironmoor", "vessle", "merrow", "averil", "ursk", "valdoro" })
        {
            int region = war.Data.Theater.Region(id);
            war.BattleOperation!.Target = region;
            var state = war.State.Regions[region];
            state.Controller = war.State.PlayerNation;
            bool builtUp = id == "merrow";
            if (builtUp) (state.Road, state.Rail, state.Fortification) = (3, 3, 4);
            foreach (var force in war.State.Forces.Where(f => f.Nation == war.State.PlayerNation)) force.Region = region;
            _main.StartBattle(war);
            _main.Paused = true;
            _main.Hud.Visible = false;
            foreach (var fog in _main.FindChildren("*", "", true, false).OfType<FogView>()) fog.Visible = false;
            float middle = Sim.Map.Size * MapState.CellSize / 2;
            _main.Rig.LookAtPoint(new Vector2(middle, middle));
            _main.Rig.Set(1500, 0);
            await Snap($"region_{id}");
            var stands = Sim.State.Structures.Select(s => Sim.FindBuilding(s.Id)!).ToList();
            async Task Near(string name, string type, float distance)
            {
                if (stands.Find(b => Sim.Def(b).Id == type) is not { } b) return;
                _main.Rig.LookAtPoint(new Vector2(b.Center.X, b.Center.Y));
                _main.Rig.Set(distance, 0);
                await Snap($"region_{id}_{name}");
            }
            await Near("site", "depot", 330);
            if (!builtUp) continue;
            await Near("bunker", "bunker", 160);
            _main.Hud.Visible = true;
            await Click(OnScreen(stands.Find(b => Sim.Def(b).Id == "bunker")!.Center));
            await Snap($"region_{id}_bunker_panel");
        }
        _main.Hud.Visible = true;
    }
}
