namespace LogRts.Campaign;

/// <summary>What keeps a plant's line from making all it could.</summary>
public enum LineHold { None, Unpaid, Off, NoCrews, Short, Building }

/// <summary>What one plant's line will have finished when this turn ends, as things and the orders waiting stand.</summary>
/// <param name="Count">The vehicles that go into the reserves; 0 when none is ready.</param>
/// <param name="Good">The good that is short, when that is what holds it; -1 otherwise.</param>
/// <param name="Turns">When nothing is ready: the turns until the first is, at this turn's pace.</param>
public sealed record NextLine(int Place, int Unit, int Count, LineHold Hold, int Good, int Turns);

public sealed partial class NationView
{
    /// <summary>What the nation's plants finish next turn. It is worked out on a copy of the campaign, so it costs about as much as a save.</summary>
    public IReadOnlyList<NextLine> NextVehicles() => _sim.Rehearse(Nation);
}

public sealed partial class CampaignSim
{
    /// <summary>
    /// Runs a copy of the campaign as far as the vehicle plants, with this nation's orders only, so that the answer is the turn's own and
    /// not a second sum that could differ from it. The computer's orders aren't in it: they aren't given yet.
    /// </summary>
    internal IReadOnlyList<NextLine> Rehearse(int nation)
    {
        if (State.Over) return Array.Empty<NextLine>();
        var copy = CampaignSave.Read(CampaignSave.Write(this), Data);
        copy.State.Reports.Clear();
        copy.State.Results.Clear();
        copy.State.Orders.RemoveAll(o => o.Nation != nation);
        var before = copy.State.Lines.Where(l => l.Nation == nation).ToDictionary(l => (l.Place, l.Unit), l => l.Progress);
        copy.Run(TurnStep.Orders, () => { });
        copy.Run(TurnStep.Production, copy.Produce);
        copy.Run(TurnStep.Research, copy.Research);
        copy.Run(TurnStep.Trade, copy.Trade);
        copy.Run(TurnStep.Supply, copy.Supply);
        copy.Run(TurnStep.Upkeep, copy.Upkeep);

        var next = new List<NextLine>();
        foreach (var line in copy.State.Lines.Where(l => l.Nation == nation && l.Share > 0).OrderBy(l => l.Place).ThenBy(l => l.Unit))
        {
            int place = line.Place, unit = line.Unit;
            if (place != Home && copy.State.Regions[place].Controller != nation) continue;
            int plant = copy.PlantFor(nation, place, unit);
            if (plant < 0) continue;
            var reports = copy.State.Reports.Where(r => r.Nation == nation && r.Region == place).ToList();
            int count = (int)reports.Where(r => r.Kind == ReportKind.Built && r.Item == unit).Sum(r => r.Amount);
            var shortage = reports.FirstOrDefault(r => r.Kind == ReportKind.Short && r.Item == plant);
            int good = -1, turns = 0;
            var hold = LineHold.None;
            if (copy.State.Nations[nation].CrewsUnpaid > 0) hold = LineHold.Unpaid;
            else if (copy.PrioritiesAt(nation, place)[plant] == Priority.Off) hold = LineHold.Off;
            else if (reports.Any(r => r.Kind == ReportKind.NoCrews && r.Item == unit)) hold = LineHold.NoCrews;
            else if (shortage != null) (hold, good) = (LineHold.Short, shortage.Good);
            else if (count == 0)
            {
                float gain = line.Progress - before.GetValueOrDefault((place, unit));
                (hold, turns) = (LineHold.Building, gain > 0.0001f ? (int)MathF.Ceiling((1 - line.Progress) / gain) : 0);
            }
            next.Add(new NextLine(place, unit, count, hold, good, turns));
        }
        return next;
    }
}
