namespace LogRts.Campaign;

public sealed partial class CampaignSim
{
    public const int MaxTransportLevel = 3;

    /// <summary>The highest level a facility can have in a place: the deposit's size for extraction.</summary>
    public int MaxFacilityLevel(int nation, int place, int building)
    {
        if (place == Home && Data.IsSolar(building)) return 0;
        var recipe = Stats(nation).Buildings[building].Recipe;
        if (recipe?.Deposit == null) return Data.Rules.Construction.MaxLevel;
        int[] deposits = place == Home ? Data.Nations[nation].Deposits : Data.Theater.Regions[place].Deposits;
        return Math.Min(deposits[Data.Game.Good(recipe.Deposit)], Data.Rules.Construction.MaxLevel);
    }

    /// <summary>The level a place has of what a project builds.</summary>
    public int LevelOf(int nation, int place, ProjectKind kind, int building) => kind switch
    {
        ProjectKind.Facility => FacilitiesAt(nation, place)[building],
        ProjectKind.Road => State.Regions[place].Road,
        ProjectKind.Rail => State.Regions[place].Rail,
        ProjectKind.Port => State.Regions[place].Port,
        ProjectKind.Lab => State.Regions[place].Lab,
        // Whole bridges are the one level there is.
        ProjectKind.Bridges => State.Regions[place].BridgesOut ? 0 : 1,
        _ => State.Regions[place].Fortification,
    };

    /// <summary>How many turns' work a project does in one: more in a region that is being built up.</summary>
    int PaceOf(Project project) => BuiltUp(project) ? Math.Min(project.TurnsLeft, Data.Rules.Operations.Buildup.Speed) : 1;
    bool BuiltUp(Project project) => project.Place != Home
        && State.Nations[project.Nation].Operation is { Kind: OperationKind.Buildup } op && op.Region == project.Place;

    /// <summary>What a project takes this turn if it goes forward, by good.</summary>
    public float[] Instalment(Project project)
    {
        float part = BuiltUp(project) ? PaceOf(project) * Data.Rules.Operations.Buildup.Cost : 1;
        return OneTurn(project).Select(g => g * part).ToArray();
    }

    float[] OneTurn(Project project)
    {
        var rules = Data.Rules.Construction;
        if (project.Kind == ProjectKind.Facility)
            return Stats(project.Nation).Buildings[project.Building].Cost.Select(c => c * rules.Factor / rules.Turns).ToArray();
        var works = WorksOf(project);
        var cost = Data.Game.Amounts(works.Cost);
        for (int g = 0; g < cost.Length; g++) cost[g] /= works.Turns;
        return cost;
    }

    /// <summary>What a project that isn't a facility costs in all, and its turns.</summary>
    WorksDef WorksOf(Project project) =>
        Data.Rules.Construction.Works(project.Kind, project.Level > 0 || project.Kind != ProjectKind.Rail ? project.Level : State.Regions[project.Place].Rail + 1);

    /// <summary>The turns a project takes from the start.</summary>
    public int TurnsFor(Project project) => project.Kind == ProjectKind.Facility ? Data.Rules.Construction.Turns : WorksOf(project).Turns;

    /// <summary>A project as it is when an order starts it.</summary>
    /// <param name="before">What is being built there by then.</param>
    internal Project Begin(int nation, Build order, IEnumerable<Project> before)
    {
        int building = order.Kind == ProjectKind.Facility ? order.Building : -1;
        var project = new Project { Nation = nation, Place = order.Region, Kind = order.Kind, Building = building };
        project.Level = LevelOf(nation, order.Region, order.Kind, order.Building) + 1
            + before.Count(p => p.Nation == nation && p.Place == order.Region && p.Kind == order.Kind && p.Building == building);
        project.TurnsLeft = TurnsFor(project);
        return project;
    }

    /// <summary>What mending a place would take this turn, by good, and nothing where nothing is damaged.</summary>
    float[] RepairNeeds(int nation, int place)
    {
        var needs = new float[Data.Game.Goods.Count];
        if (place == Home) return needs;
        var region = State.Regions[place];
        var rules = Data.Rules.Repair;
        for (int b = 0; b < region.Damage.Length; b++)
        {
            float part = Math.Min(region.Damage[b], rules.PerTurn);
            if (part <= 0 || region.Facilities[b] == 0) continue;
            var cost = Stats(nation).Buildings[b].Cost;
            for (int g = 0; g < needs.Length; g++) needs[g] += cost[g] * Data.Rules.Construction.Factor * region.Facilities[b] * part;
        }
        float lab = Math.Min(region.LabDamage, rules.PerTurn);
        if (lab > 0 && region.Lab > 0)
        {
            var cost = Data.Game.Amounts(Data.Rules.Construction.Lab.Cost);
            for (int g = 0; g < needs.Length; g++) needs[g] += cost[g] * lab;
        }
        // With all the bridges down nothing is mended: they have to be rebuilt by order.
        float transport = region.BridgesOut ? 0 : Math.Min(region.TransportDamage, rules.PerTurn);
        if (transport > 0)
        {
            var cost = Data.Game.Amounts(rules.Transport);
            for (int g = 0; g < needs.Length; g++) needs[g] += cost[g] * transport;
        }
        return needs;
    }

    /// <summary>Damage is mended a part at a time, as far as the goods there allow.</summary>
    void Repair()
    {
        for (int r = 0; r < State.Regions.Count; r++)
        {
            var region = State.Regions[r];
            if (region.TransportDamage <= 0 && !region.BridgesOut) region.Bridges.Clear();
            if (region.TransportDamage <= 0 && region.LabDamage <= 0 && region.Damage.All(d => d <= 0)) continue;
            var needs = RepairNeeds(region.Controller, r);
            float[] stock = StockAt(region.Controller, r), free = FreeAt(region.Controller, r, SupplyUse.Repairs);
            float part = 1;
            for (int g = 0; g < needs.Length; g++)
                if (needs[g] > 0) part = Math.Min(part, free[g] / needs[g]);
            for (int g = 0; g < needs.Length; g++) Note(region.Controller, SupplyUse.Repairs, g, needs[g], needs[g] * Math.Max(0, part), free[g] < needs[g] - 0.01f);
            if (part <= 0) continue;
            for (int g = 0; g < needs.Length; g++) TakeFrom(stock, r, g, needs[g] * part);
            float step = Data.Rules.Repair.PerTurn;
            for (int b = 0; b < region.Damage.Length; b++) region.Damage[b] = Math.Max(0, region.Damage[b] - Math.Min(region.Damage[b], step) * part);
            if (!region.BridgesOut) MendTransport(region, Math.Min(region.TransportDamage, step) * part);
            region.LabDamage = Math.Max(0, region.LabDamage - Math.Min(region.LabDamage, step) * part);
        }
    }

    /// <summary>All the map's bridges are whole again, and the damage their fall did to the roads is gone.</summary>
    void RebuildBridges(RegionState region)
    {
        region.BridgesOut = false;
        region.Bridges.Clear();
        region.TransportDamage = Math.Max(0, region.TransportDamage - Data.Rules.Operations.Played.Bridges);
    }

    /// <summary>Mends some of the damage to roads, rail and port, and the map's fallen and damaged bridges by the same share.</summary>
    static void MendTransport(RegionState region, float amount)
    {
        if (region.TransportDamage <= 0) return;
        float left = Math.Max(0, region.TransportDamage - amount) / region.TransportDamage;
        region.TransportDamage *= left;
        foreach (var bridge in region.Bridges) bridge.Health = 1 - (1 - bridge.Health) * left;
        // One that is down stays so until it is whole.
        region.Bridges.RemoveAll(b => b.Health >= 0.995f);
    }

    /// <summary>Each project takes a turn's goods and goes forward, or waits for them.</summary>
    void Construct()
    {
        // Those marked first before the others.
        foreach (var project in State.Projects.OrderBy(p => Turnwise(p.Priority)).ToList())
        {
            if (project.Place != Home && State.Regions[project.Place].Controller != project.Nation)
            {
                State.Projects.Remove(project); // what was built so far is lost with the region
                continue;
            }
            float[] stock = StockAt(project.Nation, project.Place), free = FreeAt(project.Nation, project.Place, SupplyUse.Construction);
            var needs = Instalment(project);
            int pace = PaceOf(project);
            int Lacking() => Array.FindLastIndex(needs.Select((v, g) => free[g] < v - 0.01f).ToArray(), l => l);
            int lacking = Lacking();
            if (lacking >= 0 && pace > 1)
            {
                // Not enough to speed it up: then it goes on as usual.
                (needs, pace) = (OneTurn(project), 1);
                lacking = Lacking();
            }
            for (int g = 0; g < needs.Length; g++) Note(project.Nation, SupplyUse.Construction, g, needs[g], lacking < 0 ? needs[g] : 0, free[g] < needs[g] - 0.01f);
            if (lacking >= 0)
            {
                Report(ReportKind.ProjectWaits, project.Nation, project.Place, lacking, item: project.Building, note: project.Kind.ToString());
                continue;
            }
            for (int g = 0; g < needs.Length; g++) TakeFrom(stock, project.Place, g, needs[g]);
            project.TurnsLeft -= pace;
            if (project.TurnsLeft > 0) continue;
            State.Projects.Remove(project);
            if (project.Kind == ProjectKind.Facility) FacilitiesAt(project.Nation, project.Place)[project.Building]++;
            else
            {
                var region = State.Regions[project.Place];
                if (project.Kind == ProjectKind.Road) region.Road++;
                else if (project.Kind == ProjectKind.Rail) region.Rail++;
                else if (project.Kind == ProjectKind.Port) region.Port++;
                else if (project.Kind == ProjectKind.Lab) (region.Lab, region.LabDamage) = (1, 0);
                else if (project.Kind == ProjectKind.Bridges) RebuildBridges(region);
                else region.Fortification++;
            }
            Report(ReportKind.Completed, project.Nation, project.Place, item: project.Building, note: project.Kind.ToString());
        }
    }
}
