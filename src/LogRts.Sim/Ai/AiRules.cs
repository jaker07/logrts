namespace LogRts.Sim.Ai;

/// <summary>The figures the commander goes by, from ai.json. Every number to tune belongs there, not in code.</summary>
public sealed class AiRules
{
    public RhythmRules Rhythm { get; set; } = new();
    public OrderRules Orders { get; set; } = new();
    public StrengthRules Strength { get; set; } = new();
    public EconomyRules Economy { get; set; } = new();
    public PlannerRules Planner { get; set; } = new();
    public LogisticsRules Logistics { get; set; } = new();
    public ExpansionRules Expansion { get; set; } = new();
    public RescueRules Rescue { get; set; } = new();
    public RepairRules Repairs { get; set; } = new();
    public ScoutingRules Scouting { get; set; } = new();
    public ForceRules Forces { get; set; } = new();
    public DefenseRules Defense { get; set; } = new();
    public RaidRules Raids { get; set; } = new();
    public StrategistRules Strategist { get; set; } = new();
    public AssaultRules Assaults { get; set; } = new();
    public DangerRules Danger { get; set; } = new();
    public CrossingRules Crossings { get; set; } = new();
    public JudgmentRules Judgment { get; set; } = new();
    public FeintRules Feints { get; set; } = new();
    public ElectronicRules Electronic { get; set; } = new();
    public DriveRules Drives { get; set; } = new();
    public PacingRules Pacing { get; set; } = new();
    public TimelineRules Timeline { get; set; } = new();
    /// <summary>What changes for a side when the battle has a goal: "attacker", "defender", "raider" and "raided".</summary>
    public Dictionary<string, RoleDef> Roles { get; set; } = new();
    /// <summary>"easy", "normal" and "hard", and any a test names.</summary>
    public Dictionary<string, DifficultyDef> Difficulties { get; set; } = new();
    public Dictionary<string, OpeningDef> Openings { get; set; } = new();

    public sealed class RhythmRules
    {
        // Whole seconds between the turns of each part.
        public int Strategist { get; set; } = 10;
        public int Quartermaster { get; set; } = 2;
        public int Scouts { get; set; } = 5;
        public int Operations { get; set; } = 1;
        public int Logistics { get; set; } = 2;
    }

    public sealed class OrderRules
    {
        /// <summary>Most group orders that go out within so many ticks.</summary>
        public int Groups { get; set; } = 2;
        public int WithinTicks { get; set; } = 10;
        /// <summary>A force larger than this doesn't draw up in a line where it waits: it would be too wide to count as gathered.</summary>
        public int LongestLine { get; set; } = 16;
    }

    public sealed class StrengthRules
    {
        public float LoadedLauncher { get; set; } = 60;
        /// <summary>How long an enemy out of sight counts in full, and after how long not at all.</summary>
        public float ContactFullSeconds { get; set; } = 30;
        public float ContactGoneSeconds { get; set; } = 300;
    }

    public sealed class EconomyRules
    {
        /// <summary>A good that takes longer than this to collect is worth building something to make it.</summary>
        public float CollectSeconds { get; set; } = 120;
        /// <summary>How far down the chain of goods the search goes.</summary>
        public int ChainSteps { get; set; } = 6;
        /// <summary>Share of a base's power in use above which it gets another generator first.</summary>
        public float PowerShare { get; set; } = 0.9f;
        /// <summary>Vehicles waiting in one plant at most.</summary>
        public int QueueAhead { get; set; } = 2;
        /// <summary>Goods every base keeps back from this minute on, and the buildings that may use them all the same.</summary>
        public float ReserveFromMinute { get; set; } = 5;
        public Dictionary<string, float> Reserve { get; set; } = new();
        public List<string> ReserveExempt { get; set; } = new();
    }

    /// <summary>How the base planner weighs one spot against another (section 7).</summary>
    public sealed class PlannerRules
    {
        /// <summary>Most spots looked at for one request, and most of the best that are checked for a way out.</summary>
        public int Candidates { get; set; } = 400;
        public int Checks { get; set; } = 8;
        /// <summary>Score per meter: closer to the base, and farther behind it as seen from the enemy.</summary>
        public float Near { get; set; } = 1;
        public float Behind { get; set; } = 1;
        /// <summary>Score for a mine wholly on its deposit, and the least share that will do.</summary>
        public float Deposit { get; set; } = 1000;
        public float MinDepositShare { get; set; } = 0.25f;
        /// <summary>No mine or depot within this of an armed enemy or an enemy building.</summary>
        public float SafeMeters { get; set; } = 200;
    }

    public sealed class LogisticsRules
    {
        public int TrucksPerRoute { get; set; } = 2;
        public int MostTrucksPerRoute { get; set; } = 4;
        /// <summary>Goods waiting at an entry point above this call for another truck.</summary>
        public float PileUp { get; set; } = 120;
        public float AdjustSeconds { get; set; } = 30;
        /// <summary>Ore waiting at a remote site from this much calls for another truck.</summary>
        public float RemotePileUp { get; set; } = 70;
        /// <summary>A route short of trucks for this long gets one made.</summary>
        public float ShortSeconds { get; set; } = 60;
        /// <summary>A route that lost a truck keeps its escort this long.</summary>
        public float RaidedSeconds { get; set; } = 600;
        public int Escorts { get; set; } = 1;
        /// <summary>Trucks held for an enemy on their road wait until it has been clear this long.</summary>
        public float HoldSeconds { get; set; } = 30;
        public int ConvoyTrucks { get; set; } = 3;
        /// <summary>What is carried out to depots, and what the headquarters keeps of it first.</summary>
        public List<string> DepotGoods { get; set; } = new();
        public float DepotKeep { get; set; } = 80;
        /// <summary>Trucks on each route to a depot that an assault waits to fill up at.</summary>
        public int ForwardTrucks { get; set; } = 3;
        /// <summary>Carried also to a depot with buildings round it, which pay from its stock.</summary>
        public List<string> BuildGoods { get; set; } = new();
        /// <summary>Anything else collecting in a depot above this is brought home.</summary>
        public float DepotSurplus { get; set; } = 30;
        public int Engineers { get; set; } = 2;
        public int EngineersWithDepot { get; set; } = 3;
        public int Tankers { get; set; } = 1;
        /// <summary>It makes no more haulers of a kind than this for short routes.</summary>
        public int MostTrucks { get; set; } = 24;
        /// <summary>Tankers burn what they carry: fewer of those.</summary>
        public int MostTankers { get; set; } = 4;
        public int SupplyTrucks { get; set; } = 1;
    }

    public sealed class ExpansionRules
    {
        /// <summary>A mine with less than this share of its ground left is worth replacing.</summary>
        public float EmptyShare { get; set; } = 0.6f;
        public float EverySeconds { get; set; } = 60;
        public int MinesPerGood { get; set; } = 3;
        /// <summary>Goods that are made and that the army lives on: below this stock it wants more of what makes them,
        /// up to so many buildings. What vehicles burn and shoot isn't in the income, so only the stock tells.</summary>
        public Dictionary<string, MadeGood> Made { get; set; } = new();
        /// <summary>A good stocked above this needs no new mine.</summary>
        public float Plenty { get; set; } = 150;
        public float RebuildSeconds { get; set; } = 60;
        public float RebuildSafeMeters { get; set; } = 200;
        /// <summary>How long a lost mine or base waits for its place to be free before it is given up.</summary>
        public float RebuildWaitSeconds { get; set; } = 600;
    }

    public sealed class RescueRules
    {
        public float StuckSeconds { get; set; } = 180;
        public float PerGood { get; set; } = 60;
        public float GapSeconds { get; set; } = 300;
        public int Most { get; set; } = 4;
    }

    /// <summary>Repairs of buildings and vehicles (section 7).</summary>
    public sealed class RepairRules
    {
        /// <summary>The building that repairs vehicles, wanted after the opening once the damage to its vehicles would take
        /// so much steel to repair.</summary>
        public string Depot { get; set; } = "vehicle_repair_depot";
        public float DepotFromSteel { get; set; } = 30;
        /// <summary>Engineers repairing at once; the others are left for building.</summary>
        public int Engineers { get; set; } = 1;
        /// <summary>Buildings below this share of their health are repaired, with no armed enemy seen so near for so long.</summary>
        public float BuildingsBelow { get; set; } = 0.75f;
        public float SafeMeters { get; set; } = 250;
        public float SafeSeconds { get; set; } = 60;
        /// <summary>Vehicles of idle groups below this share of their health are sent to the depot, at most this share of a group
        /// at a time, and only while it has at least so much steel and so many parts to draw on.</summary>
        public float SendBelow { get; set; } = 0.9f;
        public float AwayShare { get; set; } = 0.5f;
        public float LeastGoods { get; set; } = 10;
        /// <summary>One waiting so long at a depot that has run out goes back to its group if it has this share of its health.</summary>
        public float ReleaseSeconds { get; set; } = 30;
        public float FitHealth { get; set; } = 0.5f;
        /// <summary>A group of the main force below this share of its health is repaired before it attacks again, up to the
        /// other share, for at most so long.</summary>
        public float GroupBelow { get; set; } = 0.7f;
        public float GroupReady { get; set; } = 0.9f;
        public float WaitSeconds { get; set; } = 240;
        /// <summary>An assault getting ready waits at most so long for those still at repairs.</summary>
        public float GatherSeconds { get; set; } = 60;
        /// <summary>A group gets its field maintenance vehicle once it has this many fighting vehicles.</summary>
        public int FieldFrom { get; set; } = 4;
        /// <summary>In an assault, one below this share of its health goes back to the maintenance vehicle, and returns above the
        /// other; at most this share of the line at a time.</summary>
        public float BackBelow { get; set; } = 0.35f;
        public float BackAbove { get; set; } = 0.7f;
        public float BackShare { get; set; } = 0.25f;
    }

    /// <summary>Looking about (section 8).</summary>
    public sealed class ScoutingRules
    {
        public string Unit { get; set; } = "recon_vehicle";
        public int Count { get; set; } = 2;
        /// <summary>How much farther than an enemy's reach a scout stays.</summary>
        public float Margin { get; set; } = 60;
        /// <summary>A place seen within this needs no visit, and one a scout was driven off is left alone this long.</summary>
        public float FreshSeconds { get; set; } = 90;
        public float AvoidSeconds { get; set; } = 180;
        public float GiveUpSeconds { get; set; } = 240;
        public float BackSeconds { get; set; } = 30;
        public float SamePlace { get; set; } = 80;
        /// <summary>How far out from the enemy's base the rounds of it go, each way.</summary>
        public float RoundBase { get; set; } = 180;
        /// <summary>A report comes if nothing of theirs is found by this minute, or nothing seen for so long, within so far of a building.</summary>
        public float HintMinute { get; set; } = 10;
        public float BlindMinutes { get; set; } = 6;
        public float HintMeters { get; set; } = 300;
    }

    public sealed class MadeGood
    {
        public float Below { get; set; }
        public int Most { get; set; } = 1;
        /// <summary>Working mines or wells of each kind its makers draw on; unset for the usual number of a kind.</summary>
        public int? Mines { get; set; }
    }

    /// <summary>The groups and where they wait (section 9).</summary>
    public sealed class ForceRules
    {
        public List<GroupDef> Groups { get; set; } = new();
        /// <summary>A group with this share of its planned number is ready.</summary>
        public float ReadyShare { get; set; } = 0.6f;
        /// <summary>No more army vehicles are ordered with less fuel than this in its bases.</summary>
        public float FuelToGrow { get; set; } = 150;
        public float PostMeters { get; set; } = 80;
        public float PostSpacing { get; set; } = 50;
        /// <summary>How far from its place an idle group may be before it is sent back.</summary>
        public float Drift { get; set; } = 40;
    }

    public sealed class GroupDef
    {
        public int Company { get; set; }
        /// <summary>"guard", "raid" or "main".</summary>
        public string Purpose { get; set; } = "";
        /// <summary>Vehicles of each type it should have.</summary>
        public Dictionary<string, int> Plan { get; set; } = new();
    }

    public sealed class DefenseRules
    {
        /// <summary>Enemies this close to a base, mine or road are a threat, and those this close to each other one threat.</summary>
        public float Reach { get; set; } = 350;
        public float Together { get; set; } = 150;
        /// <summary>A threat this close to an old one is the same.</summary>
        public float Same { get; set; } = 200;
        /// <summary>How many times its strength goes to meet it.</summary>
        public float Odds { get; set; } = 1.3f;
        public float ForgetSeconds { get; set; } = 30;
        public float QuietSeconds { get; set; } = 30;
        public float Chase { get; set; } = 400;
        public float LastStand { get; set; } = 250;
        public float Reorder { get; set; } = 60;
        /// <summary>A threat this close to a route's road holds its trucks.</summary>
        public float RoadReach { get; set; } = 150;
        /// <summary>Plants and factories of these categories make the base they stand by worth calling the assaults
        /// home for, like the headquarters; a depot out on its own isn't.</summary>
        public string[] Matters { get; set; } = { "materials", "arms" };
    }

    public sealed class RaidRules
    {
        public float[] GapMinutes { get; set; } = { 3, 5 };
        public int FewestVehicles { get; set; } = 3;
        /// <summary>Only vehicles with this share of a full tank go on a raid.</summary>
        public float FuelToGo { get; set; } = 0.6f;
        public float TruckValue { get; set; } = 100;
        public float DepotValue { get; set; } = 90;
        public float MineValue { get; set; } = 80;
        public float GuessValue { get; set; } = 50;
        public float RemoteMeters { get; set; } = 250;
        /// <summary>Their army waits round their headquarters: a place nearer to it than this is worth less for every meter.</summary>
        public float OutsideMeters { get; set; } = 400;
        public float PerMeterInside { get; set; } = 0.25f;
        /// <summary>How far apart the places are where a supply road is watched, and how near to one a truck counts as on the road.</summary>
        public float SupplyRoadStep { get; set; } = 100;
        public float OnRoadMeters { get; set; } = 12;
        /// <summary>On the way there it keeps this far from their headquarters, depots and guns if it can; how much
        /// farther it would drive rather than pass right by one, as a multiple.</summary>
        public float KeepClearMeters { get; set; } = 350;
        public float KeepClear { get; set; } = 5;
        /// <summary>How much farther than in a straight line a raid drives, for the fuel it needs to come back.</summary>
        public float Detour { get; set; } = 1.4f;
        public float RememberSeconds { get; set; } = 600;
        public float StaleSeconds { get; set; } = 600;
        public float PerSecondUnvisited { get; set; } = 0.05f;
        public float PerMeter { get; set; } = 0.02f;
        public float Same { get; set; } = 80;
        public float GuardReach { get; set; } = 200;
        public float LookSeconds { get; set; } = 180;
        /// <summary>Added to the guess at a defense nobody has looked at lately.</summary>
        public float Unseen { get; set; } = 0.3f;
        public float Odds { get; set; } = 1.3f;
        public float LeaveBelow { get; set; } = 0.6f;
        public float LowAmmo { get; set; } = 0.25f;
        public float GatherShare { get; set; } = 0.8f;
        public float LateShare { get; set; } = 0.6f;
        public float GatherMeters { get; set; } = 120;
        public float GatherSeconds { get; set; } = 90;
        public float WaypointMeters { get; set; } = 150;
        public float Reached { get; set; } = 70;
        public float ApproachSeconds { get; set; } = 600;
        public float AmbushMeters { get; set; } = 150;
        public float ChaseMeters { get; set; } = 250;
        public float AfterSeconds { get; set; } = 30;
        public float WaitSeconds { get; set; } = 180;
        public float HomeSeconds { get; set; } = 90;
    }

    /// <summary>Which stance it takes and what each stance asks of the other parts (section 11).</summary>
    public sealed class StrategistRules
    {
        /// <summary>Each stance's score when what it is for is the case; the highest is taken. Every stance needs one.</summary>
        public Dictionary<string, float> Scores { get; set; } = new();
        /// <summary>A stance is kept at least this long, Defend apart, which comes and goes when it must.</summary>
        public float HoldSeconds { get; set; } = 90;
        /// <summary>Open lasts until the opening is done or this minute.</summary>
        public float OpenMinutes { get; set; } = 12;
        /// <summary>Defend is for an enemy force near one of its bases: at least this strong, about a tank.</summary>
        public float DefendLeast { get; set; } = 100;
        /// <summary>Recover after losing this share of its fighting vehicles within so many minutes, if at least so
        /// many; and for so long after an assault failed.</summary>
        public float LossShare { get; set; } = 0.4f;
        public float LossMinutes { get; set; } = 5;
        public int LossFewest { get; set; } = 3;
        public float FailedMinutes { get; set; } = 5;
        /// <summary>Expand while one of these comes in at less than so much a minute and is short in store, unless its
        /// army is weaker than this share of the enemy's as far as it knows it.</summary>
        public List<string> NeededGoods { get; set; } = new();
        public float LowIncome { get; set; } = 6;
        public float Weaker { get; set; } = 0.8f;
        /// <summary>While expanding, it looks for new sites this often instead of the expansion's usual.</summary>
        public float ExpandSeconds { get; set; } = 30;
        /// <summary>While harassing, the gap between raids.</summary>
        public float[] HarassGapMinutes { get; set; } = { 2, 3 };
        /// <summary>While building up, it wants more of what makes ammunition, and fuel, below these in store.</summary>
        public float BuildUpAmmunition { get; set; } = 200;
        public float BuildUpFuel { get; set; } = 300;
        /// <summary>After an assault that never got going, how long before it tries again.</summary>
        public float RetryMinutes { get; set; } = 2;
        /// <summary>How many past assaults it keeps in mind.</summary>
        public int Remember { get; set; } = 12;
    }

    /// <summary>Assaults (section 9 and 11): what to go for, how to get there and when to give up.</summary>
    public sealed class AssaultRules
    {
        /// <summary>It goes with this many times the defense, and pulls back below this share of the enemy near it or
        /// of its own strength at the start.</summary>
        public float Odds { get; set; } = 1.3f;
        public float PullBack { get; set; } = 0.6f;
        public float FewLeft { get; set; } = 0.4f;
        public float LowAmmo { get; set; } = 0.25f;
        /// <summary>What a target is worth, less so much for each meter away and each point of strength guarding it,
        /// for not having been looked at lately, and for having beaten it off before.</summary>
        public float HeadquartersValue { get; set; } = 150;
        public float DepotValue { get; set; } = 100;
        public float MineValue { get; set; } = 80;
        public float BuildingValue { get; set; } = 60;
        public float PerMeter { get; set; } = 0.03f;
        public float PerStrength { get; set; } = 0.05f;
        public float StaleValue { get; set; } = 20;
        public float FailedValue { get; set; } = 40;
        public float FarValue { get; set; } = 30;
        /// <summary>Enemies this close to a target count as its defense; their headquarters is taken to have at least so much.</summary>
        public float DefenseReach { get; set; } = 300;
        public float HomeGuard { get; set; } = 300;
        /// <summary>A defense not looked at for this long is guessed so much stronger.</summary>
        public float LookSeconds { get; set; } = 180;
        public float Unseen { get; set; } = 0.3f;
        /// <summary>The least strength that sets out at all.</summary>
        public float Fewest { get; set; } = 200;
        // The way there
        public float WaypointMeters { get; set; } = 250;
        /// <summary>It stops this far short to look again before going in.</summary>
        public float LookMeters { get; set; } = 320;
        /// <summary>How long it waits there for a scout to look, when it can't see the place itself.</summary>
        public float LookWaitSeconds { get; set; } = 90;
        public float Reached { get; set; } = 80;
        /// <summary>Share of the force at a waypoint before it goes on: the slowest set the pace.</summary>
        public float Arrived { get; set; } = 0.85f;
        public float WaypointSeconds { get; set; } = 150;
        /// <summary>Ground within this of the way a failed assault took costs so much more to cross next time.</summary>
        public float FailedWayMeters { get; set; } = 150;
        public float FailedWayCost { get; set; } = 3;
        /// <summary>How long it waits at the look-out for more groups when the defense has grown.</summary>
        public float WaitForMoreSeconds { get; set; } = 120;
        // Gathering and supply (section 9, supply check)
        public float GatherShare { get; set; } = 0.8f;
        public float LateShare { get; set; } = 0.6f;
        public float GatherMeters { get; set; } = 120;
        public float GatherSeconds { get; set; } = 90;
        /// <summary>It gives up getting ready after this long, or this long with a forward depot to build first.</summary>
        public float ReadySeconds { get; set; } = 300;
        public float DepotSeconds { get; set; } = 720;
        /// <summary>It gives up on a forward depot that hasn't been begun this long after asking.</summary>
        public float DepotBeginSeconds { get; set; } = 90;
        public float FullShare { get; set; } = 0.9f;
        public float BaseFuel { get; set; } = 150;
        public float BaseAmmunition { get; set; } = 60;
        /// <summary>The same for a forward depot, which only tops the force up after a short drive.</summary>
        public float DepotFuel { get; set; } = 60;
        public float DepotAmmunition { get; set; } = 40;
        public int HeadquartersSupplyTrucks { get; set; } = 2;
        /// <summary>A target farther than this by the way it goes from the base it draws on needs a forward depot first,
        /// which stands about so far short of the target and at least so far from anything of the enemy's.</summary>
        public float ForwardMeters { get; set; } = 1200;
        public float DepotShort { get; set; } = 550;
        public float DepotSafe { get; set; } = 300;
        /// <summary>A forward depot site that couldn't be begun isn't chosen again within so many meters for so long.</summary>
        public float FailedSiteMeters { get; set; } = 150;
        public float FailedSiteMinutes { get; set; } = 10;
        /// <summary>While its forward depot is stocked, the force waits so many of the depot's reach out from it, toward home.</summary>
        public float DepotGuardRadii { get; set; } = 1.5f;
        /// <summary>The ammunition it carries must do this many times the damage the target and its defenders take.</summary>
        public float AmmoMargin { get; set; } = 1.2f;
        // At the target
        public float StrikeReach { get; set; } = 350;
        /// <summary>The command post and launchers keep this far behind the front.</summary>
        public float BehindMeters { get; set; } = 200;
        /// <summary>Below this share of ammunition a vehicle goes back to the supply truck, and returns above the other.</summary>
        public float RestShare { get; set; } = 0.2f;
        public float BackShare { get; set; } = 0.7f;
        /// <summary>A fight with nothing of the target's left to shoot at goes on so long before it counts as over.</summary>
        public float StrikeSeconds { get; set; } = 600;
        // Withdrawing and following up (section 9)
        public float RearguardSeconds { get; set; } = 12;
        public float HomeSeconds { get; set; } = 300;
        /// <summary>It withdraws to the nearest base with at least so much fuel and ammunition.</summary>
        public float WithdrawFuel { get; set; } = 60;
        public float WithdrawAmmunition { get; set; } = 20;
        /// <summary>After a win it goes on with at least this share of its ammunition, or holds so long for its supply.</summary>
        public float FollowAmmo { get; set; } = 0.5f;
        public float HoldSeconds { get; set; } = 120;
        /// <summary>How much farther than straight it drives, for the fuel to get somewhere.</summary>
        public float Detour { get; set; } = 1.4f;
    }

    /// <summary>Where it has lost vehicles (section 9, danger map): a figure for each square that halves as time goes by.</summary>
    public sealed class CrossingRules
    {
        /// <summary>A bridge with so much of the enemy's strength this close to it is strongly watched, and costs so much more to use.</summary>
        public float WatchMeters { get; set; } = 200;
        public float WatchStrength { get; set; } = 150;
        public float WatchCost { get; set; } = 10;
        /// <summary>Another crossing will do up to so many times the usual way; beyond that it lays a pontoon bridge.</summary>
        public float Detour { get; set; } = 1.5f;
        /// <summary>What a cell of a pontoon bridge counts for on a way, in cells of open ground: few can be on it at once. And the work of laying it.</summary>
        public float PontoonCell { get; set; } = 8;
        public float PontoonWork { get; set; } = 40;
        public int Tries { get; set; } = 40;
        /// <summary>Engineers that go with an assault that needs one, and how long it waits for the first.</summary>
        public int Engineers { get; set; } = 2;
        public float EngineerSeconds { get; set; } = 120;
        /// <summary>The bank is held when no enemy that shoots has been seen so near for so long.</summary>
        public float ClearMeters { get; set; } = 250;
        public float ClearSeconds { get; set; } = 10;
        /// <summary>How long a force tries to hold a bank before it gives the place up, twice that once work has begun.</summary>
        public float BankSeconds { get; set; } = 90;
        /// <summary>It stops so far short of the bank, and draws up again so far beyond the other.</summary>
        public float BankMeters { get; set; } = 40;
        public float BeyondMeters { get; set; } = 80;
        /// <summary>A place given up isn't tried again within so many meters for so long.</summary>
        public float FailedMeters { get; set; } = 150;
        public float FailedMinutes { get; set; } = 10;
        /// <summary>An assault lays no more once so many were shot down.</summary>
        public int MostSunk { get; set; } = 2;
        /// <summary>From so much danger no engineer is sent to a crossing.</summary>
        public float EngineersAvoid { get; set; } = 60;
    }

    public sealed class DangerRules
    {
        public float Square { get; set; } = 64;
        public float HalfLifeSeconds { get; set; } = 300;
        /// <summary>A loss counts for the vehicle's strength, at least this much; the squares round it for this share.</summary>
        public float LeastLoss { get; set; } = 30;
        public float Around { get; set; } = 0.5f;
        /// <summary>What an engineer lost within so many meters of water counts for.</summary>
        public float EngineerAtCrossing { get; set; } = 120;
        public float CrossingMeters { get; set; } = 60;
        /// <summary>A loss older than this is forgotten.</summary>
        public float ForgetMinutes { get; set; } = 40;
        /// <summary>How much dearer a way is for each point of danger on it.</summary>
        public float WayCost { get; set; } = 0.03f;
        /// <summary>From so much danger scouts keep away, and a convoy road gets an escort.</summary>
        public float ScoutsAvoid { get; set; } = 80;
        public float Escort { get; set; } = 80;
        /// <summary>What a raid target loses for each point of danger there.</summary>
        public float RaidPerPoint { get; set; } = 0.2f;
    }

    /// <summary>How it misjudges what it sees (section 12): one error for each group of enemies, kept for a while.</summary>
    public sealed class JudgmentRules
    {
        public float KeepSeconds { get; set; } = 120;
        /// <summary>Enemies this close to each other are one group, and share an error.</summary>
        public float GroupMeters { get; set; } = 200;
    }

    /// <summary>A feint (sections 9 and 12): a few fast vehicles that go down another way ahead of an assault and are seen.</summary>
    public sealed class FeintRules
    {
        public string Unit { get; set; } = "recon_vehicle";
        /// <summary>The company number the borrowed vehicles are put in.</summary>
        public int Company { get; set; } = 7;
        public int Fewest { get; set; } = 2;
        public int Most { get; set; } = 4;
        /// <summary>It goes this long before the assault does: the assault waits for that, and never for longer.</summary>
        public float[] LeadSeconds { get; set; } = { 60, 90 };
        /// <summary>It goes this near the enemy's nearest building it knows of, where it is sure to be seen.</summary>
        public float EdgeMeters { get; set; } = 220;
        /// <summary>The way it takes keeps at least this far from the assault's on average.</summary>
        public float Different { get; set; } = 150;
        public float StaySeconds { get; set; } = 45;
        public float WaypointMeters { get; set; } = 250;
        public float Reached { get; set; } = 70;
        public float ApproachSeconds { get; set; } = 420;
        public float HomeSeconds { get; set; } = 120;
        /// <summary>It leaves when this share of what it set out with is left, or enemies this near are at least twice as strong.</summary>
        public float LeaveBelow { get; set; } = 0.5f;
        public float ThreatMeters { get; set; } = 250;
    }

    /// <summary>Jammers and signals detection (section 9, electronic warfare).</summary>
    public sealed class ElectronicRules
    {
        public string Jammer { get; set; } = "jammer_vehicle";
        public string Detector { get; set; } = "signals_vehicle";
        /// <summary>At most so many of each, one to a main force group that has this many fighting vehicles.</summary>
        public int Jammers { get; set; } = 2;
        public int Detectors { get; set; } = 2;
        public int FightingFrom { get; set; } = 5;
        /// <summary>One is made only while its base has this many times its price beyond the reserve.</summary>
        public float AffordTimes { get; set; } = 2;
        /// <summary>Jammed within so many minutes, it wants detectors before jammers.</summary>
        public float JammedMinutes { get; set; } = 10;
        /// <summary>A jammer keeps so far behind the line, give or take the drift, and transmits in a fight with an armed enemy
        /// this near to it, and for so long after the last.</summary>
        public float BehindMeters { get; set; } = 90;
        public float DriftMeters { get; set; } = 40;
        public float JamMeters { get; set; } = 300;
        public float KeepSeconds { get; set; } = 10;
        /// <summary>Drones seen this near silence it for so long.</summary>
        public float DroneMeters { get; set; } = 350;
        public float QuietSeconds { get; set; } = 12;
        /// <summary>With this share of a force cut off, it goes for a jammer it sees within so far.</summary>
        public float JammedShare { get; set; } = 0.2f;
        public float HuntMeters { get; set; } = 250;
        /// <summary>A located transmitter is worth going after if it was heard within so long, and surely lies farther than this
        /// from the enemy's headquarters: that transmits as well, and there is no getting at what stands around it.</summary>
        public float FreshSeconds { get; set; } = 30;
        public float HomeMeters { get; set; } = 300;
        /// <summary>What one is worth to a raid, how closely it has to be known, and the guard it is taken to have if nobody has looked.
        /// One heard again this near to where it was counts as the same.</summary>
        public float RaidValue { get; set; } = 95;
        public float RaidError { get; set; } = 100;
        public float RaidGuard { get; set; } = 100;
        public float SameMeters { get; set; } = 200;
        /// <summary>The same for a salvo of drones, and how often one goes.</summary>
        public float StrikeError { get; set; } = 100;
        public float StrikeSeconds { get; set; } = 20;
        /// <summary>Where idle detectors listen: so far in front of the base nearest the enemy, and so far from each other.</summary>
        public float ListenMeters { get; set; } = 80;
        public float ListenApart { get; set; } = 160;
    }

    /// <summary>Hybrid and electric vehicles (section 7).</summary>
    public sealed class DriveRules
    {
        public string Station { get; set; } = "charging_station";
        public string Carrier { get; set; } = "battery_carrier";
        /// <summary>Anything of this is made only while its base has so many times its price beyond the reserve.</summary>
        public float AffordTimes { get; set; } = 2;
        /// <summary>Electric vehicles that the home guard can have beside a station, and any other group for each battery carrier.</summary>
        public int ByStation { get; set; } = 6;
        public int ByCarrier { get; set; } = 5;
        /// <summary>At most so many battery carriers while no electric vehicle wants one, each for a main force group with this many fighting vehicles.</summary>
        public int Carriers { get; set; } = 2;
        public int CarrierFrom { get; set; } = 4;
        /// <summary>With less fuel than this in a base that needs more power, it builds a solar field in place of a generator.</summary>
        public float SolarBelowFuel { get; set; } = 150;
    }

    /// <summary>The long game (section 11, pacing).</summary>
    public sealed class PacingRules
    {
        /// <summary>From this minute: the gap between assaults shrinks to this share, the home guard to the plan below, and the goal is the headquarters.</summary>
        public float PushMinute { get; set; } = 60;
        public float GapShare { get; set; } = 0.5f;
        public Dictionary<string, int> Guard { get; set; } = new();
        /// <summary>After one of its assaults is beaten off, no raid for this long.</summary>
        public float NoRaidSeconds { get; set; } = 60;
    }

    /// <summary>The enemy's main moves, kept for the result screen (task 6.4).</summary>
    public sealed class TimelineRules
    {
        /// <summary>The result shows at most this many: the first few and the latest.</summary>
        public int Most { get; set; } = 12;
        public int KeepFirst { get; set; } = 2;
        /// <summary>Heavy losses are noted at most this often.</summary>
        public float LossGapMinutes { get; set; } = 10;
    }

    /// <summary>
    /// How a side plays that has a goal (section 11, Goals). Whatever a role leaves out stays as in an even battle, so an
    /// empty one changes nothing. The levels count on top: a role only stretches or shortens their times.
    /// </summary>
    public sealed class RoleDef
    {
        /// <summary>The groups it forms instead of the usual ones.</summary>
        public List<GroupDef> Groups { get; set; } = new();
        /// <summary>Fighting vehicles that no group has a place for join the main force: a campaign's army is all there from the start.</summary>
        public bool Everyone { get; set; }
        /// <summary>A force of more than this many vehicles is given more room to gather and arrive in; 0 for no such rule.</summary>
        public float CrowdFrom { get; set; }
        /// <summary>Whether it builds and makes anything at all, and whether raider groups go out.</summary>
        public bool Builds { get; set; } = true;
        public bool SmallRaids { get; set; } = true;
        /// <summary>No building is begun with less than this left; 0 for no such rule.</summary>
        public float PaybackMinutes { get; set; }
        /// <summary>Instead of the strategist's openMinutes.</summary>
        public float? OpenMinutes { get; set; }
        /// <summary>Shares of the level's firstAssaultMinute and assaultGapMinutes.</summary>
        public float FirstAssault { get; set; } = 1;
        public float AssaultGap { get; set; } = 1;
        /// <summary>Instead of those of the assaults; the odds go from the first to the last as the last hour comes nearer.</summary>
        public float? Odds { get; set; }
        public float? LastOdds { get; set; }
        public float? PullBack { get; set; }
        public float? FewLeft { get; set; }
        /// <summary>Whether an assault far off gets a forward depot first.</summary>
        public bool Forward { get; set; } = true;
        /// <summary>An assault that has gathered goes after this long, whatever it still lacks; 0 to wait until it lacks nothing.</summary>
        public float ReadySeconds { get; set; }
        /// <summary>Its last hour is so long before the limit: to get ready, to drive there at this pace in meters a second,
        /// and to fight. With strikeMinutes at 0 it has none.</summary>
        public float PrepareMinutes { get; set; }
        public float StrikeMinutes { get; set; }
        public float Pace { get; set; } = 7;
        /// <summary>In its last hour nothing calls it back.</summary>
        public bool ToTheEnd { get; set; }
        /// <summary>It attacks only when its army is this many times the most it has seen of the enemy's within so many minutes; 0 for no such rule.</summary>
        public float CounterOdds { get; set; }
        public float CounterMinutes { get; set; } = 10;
        /// <summary>An assault needs its odds against the most it has seen of the enemy's army within counterMinutes, not only against what stands by the target.</summary>
        public bool CountsArmy { get; set; }
        /// <summary>With no more than this left it shoots at the headquarters alone and leaves the defenders be; 0 for no such rule.</summary>
        public float OnlyGoalMinutes { get; set; }
        /// <summary>With less than this share of the strength it came with, it stays at home.</summary>
        public float StopBelow { get; set; }
        /// <summary>Where to look for the bases a raid is after: how far along the line between the headquarters, and how far to
        /// one side of it, as shares of its length.</summary>
        public List<float[]> Search { get; set; } = new();
    }

    /// <summary>How well it plays (AI_OPPONENT.md, section 12).</summary>
    public sealed class DifficultyDef
    {
        /// <summary>Shortest and longest delay before it reacts to something new.</summary>
        public float[] ReactSeconds { get; set; } = Array.Empty<float>();
        /// <summary>How far off its judgment of enemy strength can be, as a share.</summary>
        public float StrengthError { get; set; }
        /// <summary>Operations at once, besides scouting and defense.</summary>
        public int Operations { get; set; } = 1;
        public float FirstRaidMinute { get; set; }
        public float FirstAssaultMinute { get; set; }
        public float AssaultGapMinutes { get; set; }
        /// <summary>Share of assaults that come with a feint.</summary>
        public float FeintShare { get; set; }
        /// <summary>Whether it uses jammers and signals detection at all.</summary>
        public bool Electronic { get; set; }
        /// <summary>Extra starting goods and supply from home, as a share.</summary>
        public float GoodsBonus { get; set; }
        /// <summary>What the menu says of the level. A level with "menu": false isn't offered there.</summary>
        public string Blurb { get; set; } = "";
        public bool Menu { get; set; } = true;
    }

    public sealed class OpeningDef
    {
        /// <summary>How likely it is to be drawn against the others. Zero: only when a setup names it.</summary>
        public float Weight { get; set; } = 1;
        public List<OpeningStep> Steps { get; set; } = new();
    }

    /// <summary>A building or a vehicle to have, and how many in all.</summary>
    public sealed class OpeningStep
    {
        public string? Building { get; set; }
        public string? Unit { get; set; }
        public int Count { get; set; } = 1;
    }

    public string DrawOpening(Rng rng)
    {
        // By name, so that the draw doesn't depend on how the dictionary is laid out.
        var names = Openings.Keys.Where(k => Openings[k].Weight > 0).Order(StringComparer.Ordinal).ToList();
        float at = rng.Range(0, names.Sum(k => Openings[k].Weight));
        foreach (string name in names)
            if ((at -= Openings[name].Weight) < 0) return name;
        return names[^1];
    }

    /// <summary>Called when the data is loaded, after everything the ids refer to.</summary>
    public void Validate(GameData data)
    {
        static void Need(bool ok, string what) { if (!ok) throw new InvalidDataException("ai.json: " + what); }
        Need(new[] { Rhythm.Strategist, Rhythm.Quartermaster, Rhythm.Scouts, Rhythm.Operations, Rhythm.Logistics }.Min() >= 1, "every rhythm needs at least a second");
        Need(Orders.Groups > 0 && Orders.WithinTicks > 0, "orders need room for at least one group");
        Need(Strength.ContactGoneSeconds > Strength.ContactFullSeconds, "contacts must be forgotten after they stop counting in full");
        Need(Economy.CollectSeconds > 0 && Economy.ChainSteps > 0 && Economy.PowerShare > 0 && Economy.QueueAhead > 0, "economy needs figures above zero");
        data.Amounts(Economy.Reserve);
        foreach (string id in Logistics.DepotGoods.Concat(Logistics.BuildGoods)) data.Good(id);
        Need(Planner.Candidates > 0 && Planner.Checks > 0, "the planner needs spots to look at");
        Need(Logistics.TrucksPerRoute > 0 && Logistics.MostTrucksPerRoute >= Logistics.TrucksPerRoute, "routes need trucks");
        foreach (string id in Economy.ReserveExempt) data.Building(id);
        data.Unit(Scouting.Unit);
        void Groups(List<GroupDef> groups)
        {
            Need(groups.Select(g => g.Company).Distinct().Count() == groups.Count, "each group needs a number of its own");
            foreach (var group in groups)
            {
                Need(group.Company is >= 1 and <= 10 && group.Purpose is "guard" or "raid" or "main", $"group {group.Company} needs a number from 1 to 10 and a purpose");
                foreach (string id in group.Plan.Keys) data.Unit(id);
            }
        }
        Groups(Forces.Groups);
        foreach (var (name, role) in Roles)
        {
            Need(name is "attacker" or "defender" or "raider" or "raided", $"'{name}' is no role a goal gives");
            Groups(role.Groups);
            Need(role.Groups.Count == 0 || role.Groups.Exists(g => g.Purpose == "main") && !role.Groups.Exists(g => g.Company == Feints.Company), $"role '{name}' needs a main force group, and the feints' company number left free");
            Need(role.Pace > 0 && role.FirstAssault >= 0 && role.AssaultGap >= 0 && role.Search.All(s => s.Length == 2), $"role '{name}' has a figure out of range");
        }
        Need(Raids.GapMinutes.Length == 2 && Raids.GapMinutes[0] <= Raids.GapMinutes[1], "raids need gapMinutes [shortest, longest]");
        foreach (var stance in Enum.GetValues<Stance>())
            Need(Strategist.Scores.ContainsKey(stance.ToString().ToLowerInvariant()), $"strategist needs a score for {stance}");
        Need(Strategist.HarassGapMinutes.Length == 2 && Strategist.HarassGapMinutes[0] <= Strategist.HarassGapMinutes[1], "harassGapMinutes needs [shortest, longest]");
        foreach (string id in Strategist.NeededGoods) data.Good(id);
        Need(Assaults.Odds > 1 && Assaults.PullBack is > 0 and < 1 && Assaults.WaypointMeters > Assaults.Reached, "assaults need odds above 1, pullBack under 1 and waypoints farther apart than reached");
        Need(Danger.Square > 0 && Danger.HalfLifeSeconds > 0, "the danger map needs squares and a half-life");
        Need(Judgment.KeepSeconds > 0 && Judgment.GroupMeters > 0, "judgment needs keepSeconds and groupMeters above zero");
        data.Unit(Feints.Unit);
        Need(data.Buildings[data.Building(Repairs.Depot)] is { Buildable: true, Repair: not null }, $"repairs: {Repairs.Depot} can't repair vehicles, or can't be built");
        Need(Repairs.GroupReady > Repairs.GroupBelow && Repairs.BackAbove > Repairs.BackBelow, "repairs need groupReady above groupBelow and backAbove above backBelow");
        Need(Feints.Fewest >= 1 && Feints.Most >= Feints.Fewest && Feints.Company is >= 1 and <= 10 && !Forces.Groups.Exists(g => g.Company == Feints.Company), "feints need a company number that no group has, and fewest at most most");
        Need(Feints.LeadSeconds.Length == 2 && Feints.LeadSeconds[0] <= Feints.LeadSeconds[1] && Feints.LeadSeconds[1] <= 90, "feints need leadSeconds [shortest, longest], at most 90");
        Need(data.Units[data.Unit(Electronic.Jammer)].Jammer != null, $"electronic: {Electronic.Jammer} can't jam");
        Need(data.Units[data.Unit(Electronic.Detector)].Detector != null, $"electronic: {Electronic.Detector} can't locate anything");
        Need(Electronic.JammedShare is > 0 and <= 1 && Electronic.AffordTimes >= 1 && Electronic.StrikeSeconds > 0, "electronic needs jammedShare above 0 and at most 1, affordTimes from 1 and strikeSeconds above 0");
        Need(data.Buildings[data.Building(Drives.Station)].Charging != null, $"drives: {Drives.Station} can't charge anything");
        Need(data.Units[data.Unit(Drives.Carrier)].Role == "battery", $"drives: {Drives.Carrier} carries no charge");
        Need(Drives.AffordTimes >= 1 && Drives.ByCarrier >= 1, "drives needs affordTimes and byCarrier from 1");
        foreach (string id in Pacing.Guard.Keys) data.Unit(id);
        Need(Pacing.GapShare > 0 && Pacing.Guard.Count > 0, "pacing needs a gapShare above zero and a guard plan");
        Need(Timeline.Most > Timeline.KeepFirst && Timeline.KeepFirst >= 0, "the timeline keeps fewer first moves than it shows");
        foreach (string level in new[] { "easy", "normal", "hard" })
        {
            Need(Difficulties.TryGetValue(level, out var d), $"no difficulty '{level}'");
            Need(d!.ReactSeconds.Length == 2 && d.ReactSeconds[0] <= d.ReactSeconds[1], $"difficulty '{level}' needs reactSeconds [shortest, longest]");
        }
        foreach (var (level, d) in Difficulties)
            Need(d.StrengthError is >= 0 and < 1 && d.FeintShare is >= 0 and <= 1 && d.GoodsBonus >= 0 && d.Operations >= 1, $"difficulty '{level}' has a figure out of range");
        Need(Openings.Values.Any(o => o.Weight > 0), "no opening can be drawn");
        foreach (var (name, opening) in Openings)
        {
            Need(opening.Steps.Count > 0, $"opening '{name}' is empty");
            foreach (var step in opening.Steps)
            {
                Need(step.Building == null != (step.Unit == null) && step.Count > 0, $"a step of opening '{name}' needs a building or a unit, and a count above zero");
                if (step.Building != null) Need(data.Buildings[data.Building(step.Building)].Buildable, $"opening '{name}': {step.Building} can't be built");
                if (step.Unit != null) data.Unit(step.Unit);
            }
        }
    }
}
