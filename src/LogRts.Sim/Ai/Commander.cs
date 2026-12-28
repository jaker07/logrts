namespace LogRts.Sim.Ai;

/// <summary>
/// The opponent: one for each side that isn't played by a person. Puts its parts together and gives each its turn.
/// All it remembers is in its <see cref="CommanderState"/>; whatever else its parts hold must follow from that and
/// from what the side can see, since they are made afresh when a battle is loaded.
/// </summary>
public sealed class Commander
{
    /// <summary>
    /// Turns come on different ticks: of every ten, one commander has the first five and the other the last five,
    /// and each part has a place of its own in them. That needs rhythms of whole seconds, which AiRules are.
    /// </summary>
    const int TicksASecond = 10, TicksEach = 5;
    const int OperationsTick = 0, StrategistTick = 1, QuartermasterTick = 2, LogisticsTick = 3, ScoutsTick = 4;
    MapAnalysis? _map;

    readonly int _first;

    /// <param name="index">Its place among the battle's commanders.</param>
    public Commander(BattleSim sim, CommanderState state, int index = 0)
    {
        if (!sim.FullSide(state.Owner)) throw new InvalidDataException("A commander needs a side with an economy: set \"equalSides\" in the battle setup");
        State = state;
        _first = index * TicksEach;
        View = new SideView(sim, state.Owner);
        View.Reaction = new Reaction(state, View);
        Log = new CommanderLog(state, View);
        Orders = new Orders(sim, state, Log);
        Strength = new Strength(View, state);
        var sites = new BasePlanner(View, () => Map, Log, Strength);
        Quartermaster = new Quartermaster(state, View, Orders, Log, sites);
        Danger = new DangerMap(state, View);
        var squads = new Squads(View);
        Crossings = new Crossings(state, View, Orders, Log, squads, Strength, Danger, Quartermaster, () => Map);
        Logistics = new Logistics(state, View, Orders, Log, Quartermaster, Danger, Crossings);
        Expansion = new Expansion(state, View, Quartermaster, () => Map, sites);
        Rescues = new RescueRule(state, View, Orders, Log, Quartermaster);
        Operations = new OperationRunner(state, View, Log);
        Electronic = new ElectronicWarfare(state, View, Orders, Log, squads);
        Repairs = new Repairs(state, View, Orders, Log, squads, Strength, Quartermaster);
        Scouts = new Scouts(state, View, Orders, Log, squads, () => Map, Operations, Danger);
        Drives = new Drives(state, View, squads, Quartermaster);
        Forces = new Forces(state, View, Orders, Log, squads, Quartermaster, Scouts, Repairs, Electronic, Drives);
        Defense = new DefendHandler(state, View, Orders, Log, squads, Strength, Logistics, Operations, Electronic);
        Raids = new RaidHandler(state, View, Orders, Log, squads, Strength, Scouts, () => Map, Operations, Danger, Repairs, Electronic, Crossings);
        Targets = new Targets(state, View, Strength, squads);
        Staging = new Staging(state, View, Orders, squads, Quartermaster, () => Map, sites);
        Feints = new FeintHandler(state, View, Orders, Log, squads, Strength, () => Map, Operations);
        Assaults = new AssaultHandler(state, View, Orders, Log, squads, Strength, Targets, Staging, Danger, Quartermaster, Scouts, Feints, Operations, Repairs, Electronic, Crossings);
        sites.Guards = Assaults.Guarding;
        Strategist = new Strategist(state, View, Log, squads, Strength, Raids, Assaults, Feints, Quartermaster, Operations);
        Operations.Add(Scouts);
        Operations.Add(Defense);
        Operations.Add(Raids);
        Operations.Add(Assaults);
        Operations.Add(Feints);
    }

    // For the debug view, the tests and the parts that later milestones add.
    public CommanderState State { get; }
    public SideView View { get; }
    public CommanderLog Log { get; }
    public Orders Orders { get; }
    public Strength Strength { get; }
    public Quartermaster Quartermaster { get; }
    public OperationRunner Operations { get; }
    public Logistics Logistics { get; }
    public Expansion Expansion { get; }
    public RescueRule Rescues { get; }
    public Repairs Repairs { get; }
    public ElectronicWarfare Electronic { get; }
    public Drives Drives { get; }
    public Scouts Scouts { get; }
    public Forces Forces { get; }
    public DefendHandler Defense { get; }
    public RaidHandler Raids { get; }
    public DangerMap Danger { get; }
    public Crossings Crossings { get; }
    public Targets Targets { get; }
    public Staging Staging { get; }
    public AssaultHandler Assaults { get; }
    public FeintHandler Feints { get; }
    public Strategist Strategist { get; }
    /// <summary>Worked out the first time it is wanted.</summary>
    public MapAnalysis Map => _map ??= new MapAnalysis(View);

    /// <summary>Called once a tick; does only the work that is due.</summary>
    public void Think()
    {
        var rhythm = View.Rules.Rhythm;
        if (View.Tick == 0)
        {
            Log.Write($"Takes command: {State.Difficulty}, opening '{State.Opening}'{(View.Mission.Name == "" ? "" : $", as {View.Mission.Name}")}", View.Home);
            Quartermaster.Begin();
        }
        Orders.SendWaiting();
        if (Due(rhythm.Operations, OperationsTick))
        {
            // Losses and trucks are only noted: they need no look of their own.
            Turn("Defense", () => { Strategist.Watch(); Defense.Watch(); Raids.Watch(); });
            Turn("Operations", () => { Operations.Tick(); Crossings.Tidy(); });
            Turn("Electronic", Electronic.Think);
        }
        if (Due(rhythm.Strategist, StrategistTick)) Turn("Strategist", Strategist.Think);
        if (Due(rhythm.Quartermaster, QuartermasterTick))
        {
            Turn("Forces", Forces.Think);
            Turn("Quartermaster", Quartermaster.Think);
        }
        if (Due(rhythm.Logistics, LogisticsTick))
        {
            Turn("Logistics", Logistics.Think);
            Turn("Expansion", Expansion.Think);
            Turn("Repairs", Repairs.Think);
            Turn("Rescue", Rescues.Think);
        }
        if (Due(rhythm.Scouts, ScoutsTick)) Turn("Scouts", Scouts.Think);
    }

    bool Due(int seconds, int tick) => View.Tick % (seconds * TicksASecond) == _first + tick;

    void Turn(string part, Action think)
    {
        View.Refresh();
        Log.Part = part;
        think();
        Log.Part = "Commander";
    }
}
