namespace LogRts.Campaign;

// The computer's railways (CROSSINGS_AND_RAIL.md, R7): which regions it brings onto the rail grid, fallen bridges, and who goes first with a good that is short.
public sealed partial class StrategicAi
{
    /// <summary>Rebuilds bridges whose fall cut something off, then lays rail to where it brings the most. Both have places of their own among the works.</summary>
    void Rails()
    {
        foreach (var (region, joins) in _view.Regions.Where(_view.BridgesOut).Select(r => (r, _view.JoinsWithBridges(r))).Where(b => b.Item2.Count > 0)
            .OrderByDescending(b => b.Item2.Sum(RailWorth)).ThenBy(b => b.r).ToList())
            Start(new Build { Region = region, Kind = ProjectKind.Bridges }, "The fallen bridges cut the rail grid", _rules.Rails.AtOnce + 1);
        foreach (var project in _view.Projects.Where(p => p.Kind == ProjectKind.Bridges && _view.ProjectPriority(p.Id) != Priority.High).ToList())
            Order(new SetProjectPriority { Project = project.Id, Priority = Priority.High });

        var ways = _view.Regions.Where(r => _view.Region(r)!.Unsettled == 0 && !Laying(r)).Select(r => (Region: r, Worth: _view.JoinsWithRail(r) is { Count: > 0 } joins ? joins.Sum(RailWorth) + Beyond(joins) : 0))
            .Where(w => w.Worth >= _rules.Rails.Least).OrderByDescending(w => w.Worth).ThenBy(w => w.Region).ToList();
        foreach (var (region, _) in ways)
            if (!Start(new Build { Region = region, Kind = ProjectKind.Rail }, "Joins the rail grid", _rules.Rails.AtOnce)) break;
    }

    bool Laying(int region) => _view.Projects.Any(p => p.Kind == ProjectKind.Rail && p.Place == region) || _view.WaitingFor<Build>().Any(o => o.Kind == ProjectKind.Rail && o.Region == region);

    /// <summary>What it brings to have a region on the grid: its mines and factories first, then the forces at the front.</summary>
    float RailWorth(int region)
    {
        var map = _view.Map(region);
        float worth = _rules.Rails.Deposit * map.Deposits.Sum() + _rules.Rails.Facility * _view.FacilitiesOf(region).Sum();
        if (IsFront(region)) worth += _rules.Rails.Front;
        if (region == Memory.From) worth += _rules.Rails.Gathers;
        return worth;
    }

    /// <summary>A part of the best that the next rail could reach from there.</summary>
    float Beyond(IReadOnlyList<int> joins) =>
        _rules.Rails.Beyond * joins.SelectMany(r => _view.Map(r).Neighbors).Where(n => _view.Controller(n) == _view.Nation && !_view.OnGrid(n) && !joins.Contains(n))
            .Select(RailWorth).DefaultIfEmpty(0).Max();

    /// <summary>
    /// A good whose lack stopped factories goes to them before repairs and works, as long as the forces get theirs; otherwise the usual order holds.
    /// </summary>
    void SetUses()
    {
        for (int g = 0; g < Goods; g++)
        {
            bool hungry = _view.Reports.Any(r => r.Kind == ReportKind.Unsupplied && r.Nation == _view.Nation && r.Good == g);
            bool stopped = _view.Reports.Any(r => r.Kind == ReportKind.Short && r.Nation == _view.Nation && r.Good == g && r.Item >= 0 && Data.Game.Buildings[r.Item].Recipe != null);
            bool raised = !_view.UseOrderOf(g).SequenceEqual(CampaignSim.DefaultUseOrder);
            if (stopped && !hungry && !raised)
                Order(new SetUseOrder { Good = g, Order = FactoriesFirst }, $"Factories go before repairs for {GoodName(g)}");
            else if (raised && (hungry || !stopped && _view.Own.Goods[g] > _takes[g]))
                Order(new SetUseOrder { Good = g }, $"The usual order again for {GoodName(g)}");
        }
    }

    static readonly SupplyUse[] FactoriesFirst = { SupplyUse.Operation, SupplyUse.Forces, SupplyUse.Factories, SupplyUse.Repairs, SupplyUse.Construction, SupplyUse.Plants };
}
