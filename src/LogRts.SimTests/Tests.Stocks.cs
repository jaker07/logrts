using LogRts.Sim;

namespace LogRts.SimTests;

// What the panels say a building has, needs and lacks.
public static partial class Tests
{
    public static void AStoppedFactoryNamesTheGoodItLacks()
    {
        var sim = Sandbox();
        Fill(sim, 200);
        var plant = Place(sim, "electronics_plant", HqCell(sim));
        // Together they need more power than the headquarters makes by itself.
        foreach (string b in new[] { "diesel_generator", "steel_mill", "machine_shop" }) Place(sim, b, HqCell(sim));
        Run(sim, 80);
        var hq = Hq(sim);
        int copper = Data.Good("copper"), rare = Data.Good("rare_earths");
        Check(plant.Status == BuildingStatus.Working && sim.LacksOf(plant).Count == 0, $"{plant.Status}, and lacks something");
        var (made, used) = sim.FlowOf(hq, copper);
        Check(made == 0 && used > 1, $"uses {used} copper a minute");
        Check(sim.FlowOf(hq, Data.Good("electronics")).Made > 1 && sim.FlowOf(hq, Data.Good("fuel")).Used > 0, "neither its product nor the generator's fuel is counted");

        // Only one of the two inputs runs out.
        hq.Stock[copper] = plant.Stock[copper] = 0;
        Run(sim, 40);
        Check(sim.LacksOf(plant).SequenceEqual(new[] { copper }), $"lacks {string.Join(",", sim.LacksOf(plant).Select(g => Data.Goods[g].Id))}");
        Check(sim.WhyLacking(plant, copper) == LackReason.BaseHasNone, $"{sim.WhyLacking(plant, copper)}");
        hq.Stock[copper] = 80;
        sim.SetMinimum(hq.Id, copper, 100, Owners.Player);
        Run(sim, 1);
        Check(sim.WhyLacking(plant, copper) == LackReason.BaseKeepsIt, "the base's minimum isn't given as the reason");
        sim.SetMinimum(hq.Id, copper, 0, Owners.Player);
        Run(sim, 5);
        Check(sim.LacksOf(plant).Count == 0 && plant.Working, "still lacks it");

        hq.Stock[copper] = hq.Stock[rare] = plant.Stock[copper] = plant.Stock[rare] = 0;
        Run(sim, 40);
        Check(sim.LacksOf(plant).Count == 2, "doesn't name both");
        sim.SetPaused(plant.Id, true, Owners.Player);
        Check(sim.LacksOf(plant).Count == 0, "a paused plant lacks nothing");
    }

    public static void WhatAFactoryTakesAndMakesIsWhatItDoes()
    {
        var sim = Sandbox();
        Fill(sim, 300);
        Place(sim, "diesel_generator", HqCell(sim));
        var mill = Place(sim, "steel_mill", HqCell(sim));
        Run(sim, 60);
        int ore = Data.Good("iron_ore"), steel = Data.Good("steel");
        var hq = Hq(sim);
        float before = hq.Stock[ore] + mill.Stock[ore], had = hq.Stock[steel] + mill.Stock[steel];
        var (input, output) = (sim.InputsOf(mill).Single(), sim.OutputsOf(mill).Single());
        Check(input.Good == ore && input.Batch == 10 && output.Good == steel && output.Batch == 6, "not its recipe");
        Run(sim, 160);
        Near(before - hq.Stock[ore] - mill.Stock[ore], input.PerMinute * 160 / 60, 10.1f, "ore used");
        Near(hq.Stock[steel] + mill.Stock[steel] - had, output.PerMinute * 160 / 60, 6.1f, "steel made");
    }

    public static void AGeneratorWithoutFuelAndADepotWithoutPartsSaySo()
    {
        var sim = Sandbox();
        Fill(sim, 200);
        var generator = Place(sim, "diesel_generator", HqCell(sim));
        var depot = Place(sim, "vehicle_repair_depot", HqCell(sim));
        Run(sim, 80);
        Check(sim.LacksOf(generator).Count == 0 && sim.LacksOf(depot).Count == 0, "lacks something with a full base");
        int fuel = Data.Good("fuel"), parts = Data.Good("parts");
        var hq = Hq(sim);
        hq.Stock[fuel] = generator.Stock[fuel] = hq.Stock[parts] = depot.Stock[parts] = 0;
        Run(sim, 1);
        Check(sim.LacksOf(generator).SequenceEqual(new[] { fuel }), "the generator doesn't name fuel");
        Check(sim.LacksOf(depot).SequenceEqual(new[] { parts }), "the depot doesn't name parts");
    }
}
