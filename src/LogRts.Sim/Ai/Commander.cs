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
        Log = new CommanderLog(state, View);
        Orders = new Orders(sim, state, Log);
        Strength = new Strength(View);
        var sites = new BasePlanner(View, () => Map, Log);
        Quartermaster = new Quartermaster(state, View, Orders, Log, sites);
        Logistics = new Logistics(state, View, Orders, Log, Quartermaster);
        Expansion = new Expansion(state, View, Quartermaster, () => Map, sites);
        Rescues = new RescueRule(state, View, Orders, Log, Quartermaster);
        Operations = new OperationRunner(state, View, Log);
        var squads = new Squads(View);
        Scouts = new Scouts(state, View, Orders, Log, squads, () => Map, Operations);
        Forces = new Forces(state, View, Orders, Log, squads, Quartermaster, Scouts);
        Defense = new DefendHandler(state, View, Orders, Log, squads, Strength, Logistics, Operations);
        Raids = new RaidHandler(state, View, Orders, squads, Strength, Scouts, () => Map, Operations);
        Schedule = new Schedule(state, View, Raids);
        // 5.1 to 6.1 add their handlers too.
        Operations.Add(Scouts);
        Operations.Add(Defense);
        Operations.Add(Raids);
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
    public Scouts Scouts { get; }
    public Forces Forces { get; }
    public DefendHandler Defense { get; }
    public RaidHandler Raids { get; }
    public Schedule Schedule { get; }
    /// <summary>Worked out the first time it is wanted.</summary>
    public MapAnalysis Map => _map ??= new MapAnalysis(View);

    /// <summary>Called once a tick; does only the work that is due.</summary>
    public void Think()
    {
        var rhythm = View.Rules.Rhythm;
        if (View.Tick == 0) Log.Write($"Takes command: {State.Difficulty}, opening '{State.Opening}'", View.Home);
        Orders.SendWaiting();
        if (Due(rhythm.Operations, OperationsTick))
        {
            Turn("Defense", Defense.Watch);
            Turn("Raids", Schedule.Think);
            Turn("Operations", Operations.Tick);
        }
        // 5.1: if (Due(rhythm.Strategist, StrategistTick)) Turn("Strategist", Strategist.Think);
        if (Due(rhythm.Quartermaster, QuartermasterTick))
        {
            Turn("Forces", Forces.Think);
            Turn("Quartermaster", Quartermaster.Think);
        }
        if (Due(rhythm.Logistics, LogisticsTick))
        {
            Turn("Logistics", Logistics.Think);
            Turn("Expansion", Expansion.Think);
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
