using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.Game;

// Phase 5, B3: what the player builds in a region stands there in the next battle, and the region's panel says so. In the campaign section.
public sealed partial class InputTest
{
    async Task WhatWasBuiltStays()
    {
        int target = await RaidUs();
        await ClickNamed("BattleFight");
        await Frames(20);
        _main.Paused = true;
        var map = Sim.Map;
        var built = new List<(string Type, int X, int Z)>();
        Building Put(string id, int near)
        {
            int type = Sim.Data.Building(id);
            System.Array.Fill(Sim.Hubs.First(h => h.Owner == Owners.Player && Sim.Def(h).Id == "headquarters").Stock, 5000);
            int spot = map.Nearest(near, 40, i => Sim.CheckPlacement(type, i % map.Size, i / map.Size, Owners.Player) == null);
            string? refused = spot < 0 ? "no room" : Sim.PlaceBuilding(type, spot % map.Size, spot / map.Size, Owners.Player);
            Check(refused == null, $"{id} can be put up ({refused})");
            var b = Sim.State.Buildings[^1];
            (b.Complete, b.Progress) = (true, 1);
            built.Add((id, b.X, b.Z));
            return b;
        }
        int home = map.Index(map.StartX, map.StartZ);
        foreach (string id in new[] { "steel_mill", "vehicle_plant", "warehouse", "warehouse" }) Put(id, home + 8);
        Put("vehicle_repair_depot", home - 8).Health = 0.4f;
        Sim.State.Outcome = BattleOutcome.Victory;
        await Frames(20);
        await ClickNamed("ResultCampaign");
        await Frames(20);
        await PassNews();
        await Press(Key.Escape);

        var screen = _main.Campaign!;
        await Click(screen.View.OnScreen(target));
        await Frames(5);
        var row = (Control?)screen.FindChild("RegionBuilt", true, false);
        Check(row != null && row.TooltipText.Contains("2 × Warehouse") && row.TooltipText.Contains("Vehicle Repair Depot, 40"), $"the region's panel says what stands there ({row?.TooltipText})");
        var bar = ((Control)screen.FindChild("CampaignBar", true, false)).GetGlobalRect();
        Check(row != null && bar.Encloses(row.GetGlobalRect()) && row.GetGlobalRect().Size.X <= 220 && bar.Size.Y <= 200, $"and it fits the bar ({row?.GetGlobalRect()} in {bar})");
        await Snap("region_built");
        if (Looking && row != null)
        {
            await Move(row.GetGlobalRect().GetCenter());
            await Frames(60); // the tooltip waits a moment
            await Snap("region_built_tooltip");
            await Move(screen.View.Size / 2);
        }

        Check(await RaidUs() == target, "the same region is raided again");
        GiveThemAMill();
        await ClickNamed("BattleFight");
        await Frames(20);
        var stands = Sim.State.Buildings.Where(b => Sim.Restored(b.Id)).Select(b => (Sim.Def(b).Id, b.X, b.Z));
        Check(stands.SequenceEqual(built), $"the next battle there begins with them ({string.Join(", ", stands)})");
        if (Looking)
        {
            _main.Paused = true;
            _main.Rig.LookAtPoint(new Vector2(map.StartX, map.StartZ) * MapState.CellSize);
            _main.Rig.Set(260, 0);
            await Snap("restored_base");
        }
        _main.Paused = false;
        await WreckIndustry(Owners.Player);
        Sim.State.Outcome = BattleOutcome.Victory;
        await Frames(20);
        await ClickNamed("ResultCampaign");
        await Frames(20);
        await PassNews();
        await Press(Key.Escape);
        await BothPanelRowsFit(_main.Campaign!, target);
    }
}
