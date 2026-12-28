namespace LogRts.Campaign;

/// <summary>When a work will be finished, as far as can be told: nothing else ordered, and no battle.</summary>
/// <param name="Id">The project's; for one that is only ordered, one it doesn't have yet.</param>
/// <param name="Level">The level it raises to.</param>
/// <param name="Turns">The turns that end before it stands; 0 when it isn't finished within <see cref="NationView.Horizon"/>.</param>
/// <param name="Waits">The good it goes without in the turn to come; -1 when it goes forward.</param>
/// <param name="Later">The first good it goes without later on, if it goes forward now; -1 for none.</param>
public sealed record WorkOutlook(int Id, ProjectKind Kind, int Building, int Level, int Turns, int Waits, int Later);

// When works are finished: copies of the campaign played on, turn by turn, as far as its own side of each turn goes.
public sealed partial class NationView
{
    /// <summary>How many turns ahead a work is looked for.</summary>
    public const int Horizon = 12;

    readonly Dictionary<(int Place, ProjectKind Kind, int Building), IReadOnlyList<WorkOutlook>> _outlooks = new();

    /// <summary>The works under way and ordered in a place of its own, with the waiting orders.</summary>
    public IReadOnlyList<WorkOutlook> WorkOutlooks(int place)
    {
        var key = (place, (ProjectKind)(-1), -1);
        if (!_outlooks.TryGetValue(key, out var known)) _outlooks[key] = known = PlayOn(place, null);
        return known;
    }

    /// <summary>The same for a work that hasn't been ordered, as if it were now; null when it can't be.</summary>
    public WorkOutlook? OutlookIf(Build order)
    {
        if (Refusal(order) != null) return null;
        var key = (order.Region, order.Kind, order.Building);
        if (!_outlooks.TryGetValue(key, out var known)) _outlooks[key] = known = PlayOn(order.Region, order);
        // The new one is the highest level of its kind.
        return known.Where(o => o.Kind == order.Kind && (order.Kind != ProjectKind.Facility || o.Building == order.Building)).MaxBy(o => o.Level);
    }

    IReadOnlyList<WorkOutlook> PlayOn(int place, Build? more)
    {
        var copy = CampaignSave.Read(CampaignSave.Write(_sim), Data);
        copy.State.Orders.RemoveAll(o => o.Nation != Nation);
        if (more != null) copy.State.Orders.Add(new PendingOrder { Nation = Nation, Order = more });
        var givenUp = copy.State.Orders.Select(o => o.Order).OfType<CancelProject>().Select(o => o.Project).ToHashSet();
        bool Here(Project p) => p.Nation == Nation && p.Place == place && !givenUp.Contains(p.Id);

        var works = copy.State.Projects.Where(Here).ToList();
        var left = works.ToDictionary(p => p, p => p.TurnsLeft);
        var finished = new Dictionary<Project, int>();
        var waits = new Dictionary<Project, int>();
        var later = new Dictionary<Project, int>();
        for (int turn = 1; turn <= Horizon; turn++)
        {
            copy.PlayOwnTurn();
            foreach (var p in copy.State.Projects.Where(Here))
                if (!left.ContainsKey(p))
                {
                    works.Add(p);
                    left[p] = copy.TurnsFor(p);
                }
            foreach (var p in works.Where(p => !finished.ContainsKey(p)))
            {
                if (!copy.State.Projects.Contains(p)) finished[p] = turn;
                else if (p.TurnsLeft == left[p]
                    && copy.State.Reports.FirstOrDefault(r => r.Kind == ReportKind.ProjectWaits && r.Nation == Nation && r.Region == place
                        && r.Item == p.Building && r.Note == p.Kind.ToString()) is { } report)
                    (turn == 1 ? waits : later).TryAdd(p, report.Good);
                left[p] = p.TurnsLeft;
            }
            if (works.All(finished.ContainsKey)) break;
            // The rest of the turn as far as it can be known: what was sent arrives, and the orders are done with.
            copy.Arrive();
            copy.State.Orders.Clear();
            foreach (var nation in copy.State.Nations) nation.Operation = null;
            copy.State.Turn++;
        }
        return works.Select(p => new WorkOutlook(p.Id, p.Kind, p.Building, p.Level, finished.GetValueOrDefault(p), waits.GetValueOrDefault(p, -1),
            later.GetValueOrDefault(p, -1))).ToList();
    }
}
