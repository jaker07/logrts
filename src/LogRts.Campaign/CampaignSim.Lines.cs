namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    /// <returns>The building in a place that makes a unit, or -1.</returns>
    public int PlantFor(int nation, int place, int unit)
    {
        int[] levels = FacilitiesAt(nation, place);
        string id = Data.Game.Units[unit].Id;
        for (int b = 0; b < levels.Length; b++)
            if (levels[b] > 0 && Data.Game.Buildings[b].Produces.Contains(id)) return b;
        return -1;
    }

    /// <summary>The lines working in a place, under the plant that runs them.</summary>
    IEnumerable<(int Plant, List<ProductionLine> Lines)> LinesAt(int nation, int place) =>
        State.Lines.Where(l => l.Nation == nation && l.Place == place && l.Share > 0)
            .GroupBy(l => PlantFor(nation, place, l.Unit))
            .Where(g => g.Key >= 0 && PrioritiesAt(nation, place)[g.Key] != Priority.Off)
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, g.OrderBy(l => l.Unit).ToList()));

    /// <summary>The vehicles a plant's lines could make in a turn with everything they ask for.</summary>
    float[] Capacity(int nation, int place, int plant, List<ProductionLine> lines)
    {
        float seconds = FacilitiesAt(nation, place)[plant] * (1 - DamageAt(place, plant)) * TurnSeconds * Stats(nation).Buildings[plant].ProductionSpeed;
        float total = lines.Sum(l => l.Share);
        return lines.Select(l => seconds * l.Share / total / Data.Game.Units[l.Unit].BuildSeconds).ToArray();
    }

    /// <summary>How many vehicles the lines can be crewed for, out of those they could make, shared among the lines that need people.</summary>
    /// <param name="noCrews">Lines that were held back for want of people are added to this, if given.</param>
    float[] Crewed(int nation, List<ProductionLine> lines, float[] make, List<int>? noCrews = null)
    {
        var owner = State.Nations[nation];
        make = (float[])make.Clone();
        float crews = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            int crew = Data.Game.Units[lines[i].Unit].Crew;
            if (crew == 0) continue;
            float room = Math.Max(0, MathF.Floor(owner.Manpower / crew) - lines[i].Progress);
            if (room < make[i])
            {
                make[i] = room;
                noCrews?.Add(i);
            }
            crews += (make[i] + lines[i].Progress) * crew;
        }
        if (crews > owner.Manpower && crews > 0)
            for (int i = 0; i < lines.Count; i++)
                if (Data.Game.Units[lines[i].Unit].Crew > 0) make[i] *= owner.Manpower / crews;
        return make;
    }

    /// <summary>What each plant of a place asks for in a turn with full power, by good.</summary>
    IEnumerable<(int Plant, float[] Needs)> LineNeeds(int nation, int place)
    {
        var stats = Stats(nation);
        foreach (var (plant, lines) in LinesAt(nation, place))
        {
            var needs = new float[Data.Game.Goods.Count];
            needs[Data.FuelGood] = FacilitiesAt(nation, place)[plant] * (1 - DamageAt(place, plant)) * PowerFuel(nation, plant, place);
            var make = Crewed(nation, lines, Capacity(nation, place, plant, lines));
            for (int i = 0; i < lines.Count; i++)
                for (int g = 0; g < needs.Length; g++) needs[g] += stats.UnitCosts[lines[i].Unit][g] * make[i];
            yield return (plant, needs);
        }
    }

    void ProduceLines(int nation, int place, Priority rank)
    {
        var stats = Stats(nation);
        var stock = StockAt(nation, place);
        var owner = State.Nations[nation];
        foreach (var (plant, lines) in LinesAt(nation, place).Where(p => PrioritiesAt(nation, place)[p.Plant] == rank).ToList())
        {
            float fuel = FacilitiesAt(nation, place)[plant] * (1 - DamageAt(place, plant)) * PowerFuel(nation, plant, place);
            float powered = fuel > 0 ? Math.Min(1, FreeAt(nation, place, SupplyUse.Plants)[Data.FuelGood] / fuel) : 1;
            Note(nation, SupplyUse.Plants, Data.FuelGood, fuel, fuel * powered);
            stock[Data.FuelGood] = Math.Max(0, stock[Data.FuelGood] - fuel * powered);
            if (powered < 0.999f) Report(ReportKind.Short, nation, place, Data.FuelGood, powered, item: plant);

            var make = Capacity(nation, place, plant, lines).Select(v => v * powered).ToArray();

            // No more than can be crewed.
            var noCrews = new List<int>();
            make = Crewed(nation, lines, make, noCrews);
            foreach (int i in noCrews) Report(ReportKind.NoCrews, nation, place, item: lines[i].Unit);

            var free = FreeAt(nation, place, SupplyUse.Plants);

            // Goods are shared in proportion to what each line wants of them.
            var wanted = new float[stock.Length];
            for (int i = 0; i < lines.Count; i++)
                for (int g = 0; g < stock.Length; g++)
                    wanted[g] += stats.UnitCosts[lines[i].Unit][g] * make[i];
            var part = new float[lines.Count];
            var lacking = new int[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                part[i] = 1;
                lacking[i] = -1;
                for (int g = 0; g < stock.Length; g++)
                    if (stats.UnitCosts[lines[i].Unit][g] > 0 && wanted[g] > 0 && free[g] / wanted[g] < part[i])
                    {
                        part[i] = Math.Max(0, free[g] / wanted[g]);
                        lacking[i] = g;
                    }
            }

            // One report for a plant and a good, whatever the number of its lines that ran short of it.
            foreach (var short_ in Enumerable.Range(0, lines.Count).Where(i => lacking[i] >= 0).GroupBy(i => lacking[i]))
                Report(ReportKind.Short, nation, place, short_.Key, short_.Min(i => part[i]), item: plant);

            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var cost = stats.UnitCosts[line.Unit];
                float made = make[i] * part[i];
                for (int g = 0; g < stock.Length; g++) Note(nation, SupplyUse.Plants, g, cost[g] * make[i], cost[g] * made, cost[g] > 0 && free[g] < wanted[g] - 0.01f);
                for (int g = 0; g < stock.Length; g++) stock[g] = Math.Max(0, stock[g] - cost[g] * made);

                line.Progress += made;
                int crew = Data.Game.Units[line.Unit].Crew;
                int done = (int)(line.Progress + 0.001f);
                if (crew > 0) done = Math.Min(done, (int)(owner.Manpower / crew));
                if (done == 0) continue;
                line.Progress = Math.Max(0, line.Progress - done);
                ChangeManpower(nation, -done * crew, LedgerCause.Crews);
                owner.Pool[line.Unit] += done;
                Report(ReportKind.Built, nation, place, amount: done, item: line.Unit);
            }
        }
    }
}
