# AI Opponent (real-time battles)

Status: **Milestones 1 to 6 built, the old scripted raids removed; the duel checks for milestones 4 to 6 are open and don't block anything (see AI_TASKS.md).** The enemy knows only what it
has seen. It builds and runs an economy, scouts, defends, raids convoys, and plans supplied assaults that withdraw
when losing. [AI_TASKS.md](AI_TASKS.md) says what is still open. This document says what the opponent does and how its code is put
together. [AI_TASKS.md](AI_TASKS.md) splits the work into tasks. The turn-based strategic AI is not
covered here ([CAMPAIGN.md](CAMPAIGN.md), section 11).

Figures are starting values to tune, unless a section calls them a rule.

---

## 1. Decisions

| Question | Decision |
|---|---|
| Economy | Real but simplified: it builds real bases, mines, forward operating bases and convoys and pays real costs. It follows prepared build orders and gets a small, logged rescue when it stalls |
| Knowledge | Only what its own side has seen, plus a vague hint after a long time without finding anything |
| Battle | Even start, base against base; in campaign battles, forces and goods come from the campaign. Destroying the enemy headquarters wins; losing yours loses |
| Field rules | Fuel, ammunition, the control network and engineers bind it as they bind the player |
| Length | 60–90 minutes; small raids from about 8 minutes, the first real attack at about 20–25 |
| Character | A believable commander that gives a good fight, rather than the strongest possible player |
| Difficulty | Easy and Normal differ in skill only. Hard adds an economic bonus, and the menu says so |
| Scripted raids | Removed, with the buildup operation, in the last task |
| Technology | Plain C# in the simulation. No behavior-tree library (LimboAI needs Godot, and the simulation runs without it) and no machine learning |
| Units | Only those in the game today. Turrets would be a separate decision, for both sides. It repairs its buildings and vehicles by the player's rules (section 7) |
| Surrender | Never; it fights to the end |

## 2. Rules the opponent must keep

1. **Same orders.** It acts only through the order methods the player's interface uses, with its own
   owner number. It never changes the battle state directly. The one exception is the rescue (section 7).
2. **Same eyes.** It reads the battle only through `SideView` (section 4), which gives it its own side
   and what that side has seen. The hint (section 8) comes through `SideView` too.
3. **Either side.** Nothing in it assumes it is the enemy. It must be able to play owner 1, so that two
   of them can fight without a player.
4. **Everything serializes.** Whatever it remembers is in `CommanderState` and is saved. A loaded battle
   goes on exactly as the original would have.
5. **Repeatable.** It draws random numbers only from the generator in its own state. It uses no clock,
   no `Random`, and no order that depends on how a dictionary or set happens to be laid out.
6. **Cheap.** Its thinking is spread over ticks and averages under 0.5 ms a tick with 200 units a side.
   Path fields are shared with the player and only two are built a tick, so it gives at most two group
   orders in any ten ticks.
7. **Explains itself.** Every decision of note is written to its log with a reason.

## 3. What it does in a normal battle

| Time | Behavior on Normal |
|---|---|
| 0–8 min | Builds its base from an opening, sends scouts, keeps its army at home |
| 8–20 min | Raids convoys and remote mines with small groups; claims contested deposits with forward operating bases |
| 20–25 min | First assault, with its supply along; sometimes a feint |
| 25–60 min | Larger assaults, changing approach when one fails; rebuilds what it loses |
| 60–90 min | Commits most of its force to a decisive push |

Times are when it may start, not a script. It goes when it is strong and supplied enough.

## 4. Code structure

All of it goes in `src/LogRts.Sim/Ai/`, namespace `LogRts.Sim.Ai`, one class per file.

```
BattleSim.Tick
  └─ Commander (one per AI side)        thinks on its own rhythm
       ├─ Strategist      stance                           every 10 s
       ├─ Quartermaster   what to build next               every 2 s
       ├─ BasePlanner     where it goes                    when asked
       ├─ Repairs         buildings, damaged vehicles      every 2 s
       ├─ Drives          hybrid or electric, charging     when asked
       ├─ ElectronicWarfare  jammers, located transmitters  every 1 s
       ├─ Scouts          where to look                    every 5 s
       └─ Operations      raids, defense, assaults         every 1 s
            └─ handlers, one for each kind of operation
  reads through SideView, acts through Orders, remembers in CommanderState
  Mission          what the battle's goal asks of this side; nothing without one (section 11, Goals)
```

### 4.1 Interfaces

These names are fixed: tasks refer to them. Members may be added. Changing or removing one is an Opus
job, because other tasks depend on it.

```csharp
// In BattleSetup: "commanders": [ { "owner": 2, "difficulty": "normal" } ]
public sealed class CommanderSpec
{
    public int Owner { get; set; } = 2;
    public string Difficulty { get; set; } = "normal";
    public string? Opening { get; set; }   // unset: picked at random
    public int? Seed { get; set; }         // unset: from the map's seed
}

// In BattleState.Commanders. Plain data only.
public sealed class CommanderState
{
    public int Owner { get; set; }
    public string Difficulty { get; set; } = "normal";
    public string Opening { get; set; } = "";
    public Rng Rng { get; set; } = new();
    public Stance Stance { get; set; }
    public long StanceSince { get; set; }
    public List<Operation> Operations { get; set; } = new();
    public List<LogEntry> Log { get; set; } = new();      // newest last, at most 400
    public List<Rescue> Rescues { get; set; } = new();
    // Each part adds its own fields here.
}

public enum Stance : byte { Open, Expand, Harass, BuildUp, Assault, Defend, Recover }

public sealed class Commander
{
    public Commander(BattleSim sim, CommanderState state);
    public void Think();        // called once a tick; does only the work that is due
}

/// What one side may know. Read-only.
public sealed class SideView
{
    int Owner; long Tick; float Seconds;
    GameData Data; ResolvedStats Stats; AiRules Rules;
    GoalSpec? Goal; float? SecondsLeft; Mission Mission;  // null, null and an empty one in a battle on its own
    Vector2 Home; Vector2 EnemyHome;                      // both sides know both starting corners
    IReadOnlyList<Unit> Own;                              // copies, refreshed when the commander thinks
    IReadOnlyList<Building> OwnBuildings;
    IReadOnlyList<ConvoyRoute> OwnRoutes;
    IReadOnlyList<Contact> Contacts;                      // enemy vehicles seen now or remembered
    IReadOnlyList<BuildingContact> EnemyBuildings;        // as last seen
    IReadOnlyList<SignalContact> Signals, ReactedSignals; // transmitters its detectors have located, and those it has had time to react to
    IEnumerable<Vector2> EnemyDrones;                     // those in sight
    bool Jammed(Unit own);                                // the sign a player sees on it
    bool Explored(int cell); bool InSight(int cell);
    float Stock(int good);                                // in all its bases together
    Building? BaseNear(Vector2 at);
    string? CheckPlacement(int type, int x, int z);
    // Ground, entry points and towns: everyone knows the geography.
    int Deposit(int cell);                                // only where it has explored
    // Roads as this side knows them.
}

public readonly record struct Contact(int Id, int Type, Vector2 Pos, float Health, long SeenAt, bool Live);
public readonly record struct BuildingContact(int Id, int Type, Vector2 Center, float Health, bool Complete, bool Live);

/// The order methods, with the owner filled in. Returns the simulation's own error text, or null.
public sealed class Orders { /* PlaceBuilding, QueueUnit, BuildRoad, CreateRoute, SetDesign, AddConvoy, FormCompany, Move, AttackMove, Attack, Strike, AssignBuild, Demolish... */ }

public enum OperationKind : byte { Scout, Raid, Defend, Assault, Feint }
public enum OperationPhase : byte { Gather, Approach, Strike, Withdraw, Done }

public sealed class Operation
{
    public int Id { get; set; }
    public OperationKind Kind { get; set; }
    public OperationPhase Phase { get; set; }
    public long PhaseSince { get; set; }
    public int Company { get; set; }                      // the group doing it
    public int TargetBuilding { get; set; }
    public Vector2 Target { get; set; }
    public Vector2 Staging { get; set; }
    public List<Vector2> Waypoints { get; set; } = new();
    public int NextWaypoint { get; set; }
    public float StrengthAtStart { get; set; }
    public string Why { get; set; } = "";
}

public sealed class LogEntry { long Tick; string Part; string Text; Vector2? At; int Count; }   // repeats are counted, not listed
public sealed class Rescue { long Tick; string Good; float Amount; string Why; }
```

- **Who may touch the simulation:** only `SideView`, `Orders` and `Commander` mention `BattleSim` or
  `BattleState`. A test searches the other files for those words.
- **Figures** live in `game/data/ai.json`, read into `AiRules` by `GameData`: openings, difficulty
  levels, and the numbers in this document. No tuning number is written into code.

### 4.2 Full sides

Skirmish guards and many tests use enemies with no base to supply them. They keep today's exemptions: no
fuel or ammunition use, always linked, no fog.

`BattleSim.FullSide(int owner)` is the only place that decides this: true for the player, and for anyone
when the setup says `"equalSides": true`. Rules that ask today whether the owner is the player ask
`FullSide` instead. Rules about what the interface shows keep asking for the player.

## 5. The battle: base against base

- **Setup file:** `base_vs_base.json`, with `"equalSides": true`, both headquarters, the same starting
  goods, forces and supply for both, and one commander.
- **Map layout `even`** (a new setting; existing setups keep theirs):
  - oil and iron inside each headquarters' reach, and one more of each 22–48 cells away (`exactDeposits` leaves those out)
  - copper and rare earths 26–80 cells from each, nearer to their own headquarters than to the other
  - one oil and one iron deposit in the contested middle
  - a road and a rail entry point for each side: west and south for owner 1, east and north for owner 2
- **Fair** means the driving distance to each matching deposit and entry point differs by no more than a
  third between the sides.
- **Supply from home** is rolled once, and both sides get the same.
- **How fairness is reached:** the enemy starts across the map's middle from the player, entry points are
  level with their owner's headquarters, and deposits are placed after the roads, where the driving distance
  is known. A seed that still comes out unfair is varied up to eight times.

## 6. Facts the plans rest on

From `units.json`, `buildings.json` and `recipes.json`. When those change, check these.

**Production of one building at full speed, per minute:**

| Building | Uses | Makes |
|---|---|---|
| Oil well | | 30 crude oil |
| Iron mine | | 37.5 iron ore |
| Copper mine | | 24 copper |
| Rare earth mine | | 8 rare earths |
| Refinery | 30 crude oil | 24 fuel, 6 chemicals |
| Steel mill | 37.5 iron ore | 22.5 steel |
| Machine shop | 20 steel | 15 parts |
| Electronics plant | 12 copper, 4 rare earths | 8 electronics |
| Chemical plant | 12 chemicals | 9 explosives |
| Munitions factory | 10 steel, 5 explosives | 20 ammunition |
| Drone factory | 4 electronics, 2 parts, 2 explosives | 4 strike drones |

- **Mines** make less when part of their footprint is off the deposit.
- **A machine shop eats nearly all the steel of one mill.** Supply from home already brings about 25
  parts a minute, so the shop comes after the mill, and after a second source of steel if steel is short.
- **Power:** a headquarters makes 8. Well, mine, refinery, mill and shop use 16 together, so the first
  generator (12) belongs near the start.
- **Electronics limit the army.** Every combat vehicle needs them: 8 for a tank or robot, 3 for a recon
  vehicle, 10 for a drone launcher. The starting 60 is seven tanks, and home sends more on only some maps.
- **One refinery's chemicals** are enough for about 18 ammunition a minute.

**Attacking:**

- The headquarters has 6,000 health; buildings have no armor. A tank's full load does 720 damage, a
  robot's 400, a recon vehicle's 480, a launcher's rack 1,200. Killing a headquarters takes over eight
  full tank loads even if nobody defends it.
- A supply truck carries 60 ammunition: 3,600 damage from tanks.
- A forward operating base has 800 health, a Vehicle Repair Depot 700, and most other buildings 500.
- A tank's range is 3 km. The headquarters are about 1 to 2 km apart in a straight line, and farther by
  road, so tanks arrive but often can't return without fuel.
- A tank sees 190 m and shoots 220 m; a recon vehicle sees 400 m. Every attacking group needs a scout.
- Robots need the network. Beyond the headquarters' 500 m they need a command post with them (350 m).
- A repair costs half of what the lost health cost in steel and parts. A Vehicle Repair Depot works on two vehicles at three times the field speed, up to full health;
  a Field Maintenance Vehicle on one at a time, up to 75%. Buildings take steel only, and a headquarters can't be repaired.
- Its vehicles fetch fuel and ammunition by the same rule as the player's (DESIGN.md, section 8.2), but only from a tanker or supply truck that isn't on its
  group's supply line, which is seldom. Its orders end such a trip.

## 7. Economy

**Openings** (`ai.json`): an ordered list of things to have. Three to start with:

| Opening | Idea |
|---|---|
| `standard` | Oil and iron, generator, refinery, steel mill, vehicle plant; then copper, rare earths, electronics; then ammunition |
| `fast_armor` | Vehicle plant early, spends the starting electronics on tanks, electronics later |
| `expander` | Forward operating bases and remote mines first, with fewer vehicles |

**Quartermaster.** It keeps a list of wants, most important first: the rest of the opening, then what the
stance asks for. Every two seconds:

1. Drop wants that are met or under way.
2. Take the first want. If a base can pay, hand it to the base planner or a plant.
3. If not, find the good that will take longest to collect at today's income. Over 120 seconds, and
   something that makes it could be built: put that in front, unless it is under way already. The search
   goes at most six steps down the chain and never asks twice for the same thing.
4. The first want reserves its goods. Later wants may use only what is left over.
5. Before anything that uses power, add a generator if use would pass 90% of supply.
6. Keep a reserve: fuel 100 and steel 40, from the fifth minute on. Generators and the mill come first.

**Upkeep of the chain:** wants for trucks, engineers (two, then three after the first forward operating base), tankers
and supply trucks come from the same list, so they compete fairly with tanks.

**Base planner.** It tries legal spots and scores them by rules, not by a drawn plan:

- plants near the headquarters, warehouses and generators behind them, seen from the enemy
- mines where the most cells are on the deposit; only on deposits that aren't a longer drive for it than for the enemy, or, if all of them
  are, on the one that comes closest to that
- one free cell around every building, and no building on the straight line between the headquarters'
  gate and the nearest road
- forward operating bases beside contested deposits or along the approach to the enemy, on ground that isn't seen

**Roads and convoys.** Connect every forward operating base and remote mine with the shortest road it can afford. Such a
road, and the repair of a bridge on a route, may use what the first want is saving for: a mine without its
road wastes all it cost. Only the reserve is kept. Create one route for each good an entry point offers,
one good at a time, most needed first. Add escorts to routes that have been raided. While a group waits for
a tanker or truck, routes take on no more of that kind (they would take it first), and a remote route gives
haulers back when its destination is full. Haulers let go in the open drive back to a base.

**Expansion.** When the opening is done, take the best next site: the good it needs most, near home, and
not near known enemies. A mine or well with less than 60% of its ground left to dig is replaced while its
good is under 150 in store: one that covers four cells digs at three quarters, then half, so waiting for
20% would wait for an empty one.

**Goods that are made.** Below 300 fuel or 100 ammunition in store, it wants whatever brings more: another
refinery (up to five) or munitions factory (one), or, if the ones it has stand idle for want of
something, what makes that, down to the mine or well (at most five working oil wells, three of other kinds). A building
waiting to be rebuilt is left to the rebuilding rule.

**Rebuilding.** A destroyed building that was part of the opening becomes a want again after 60 seconds,
and only if no enemy is near its site. It goes to the head of the list, ahead of vehicles and other
buildings that wait for their goods. A lost mine or base stays on the list until its
replacement is begun, for at most ten minutes (`rebuildWaitSeconds`): an enemy that drives by drops the want, but not the plan.

**Rescue.** If nothing has been paid for or finished in 180 seconds, and the first want can't be paid, it
is given what is missing: at most 60 of each good, at most once in five minutes, and at most four times a
battle. Each rescue is logged. Many rescues in test battles mean a planning bug: fix that, don't raise
the limit.

### Repairs

`Repairs` (figures: `repairs` in `ai.json`) gives the orders a player would give, at the player's prices.

- **Buildings.** One engineer at a time repairs buildings below 75% of their health, bases first and then the worst damaged. It
  goes only when the building hasn't been hit lately, no armed enemy has been seen within 250 m of it in the last minute, and
  its base has a full load of steel above the reserve. It is called off when an enemy comes near or the reserve is reached.
- **Vehicle Repair Depot.** Wanted once the opening is done and the damage to its vehicles would take 30 steel to repair. It
  goes to the end of the list of wants, so it never holds up what is there already. It builds one, and another only if that is lost.
- **The reserve.** A repair depot draws goods from its base as a factory does. The opponent sets the base's minimum of steel to the
  reserve (40), as a player can. This also keeps the factories of that base from using the last 40.
- **Vehicles.** Those of idle groups below 90% health go to the depot, at most half of a group at once, so that someone is
  always there to meet an attack. If the depot runs out of goods, those with at least half their health go back to their group.
- **A badly damaged group** of the main force (below 70% of its health, each vehicle counted for its strength) is held back from
  attacks until it is at 90%, for at most four minutes. That is done only if the depot gives the lost health back sooner than its
  plants could as new vehicles. For each, it takes the longer of the work itself and the wait for the goods that are missing.
- **Field Maintenance Vehicle.** One in the plan of each main force group, asked for once the group has four fighting vehicles and
  its base can also fill it without touching the reserve.

Those away at repairs or fetching supplies are left out of repeated orders, and aren't waited for where a group must stand still or
be gathered (`Squads.Present`).

### Hybrid and electric vehicles

`Drives` (figures: `drives` in `ai.json`) decides which version of a vehicle is made. A side without the technologies, as in battles on
their own, does none of it.

- **Out of plenty only.** A hybrid or electric version, a charging station and a battery carrier are ordered only while the headquarters
  holds twice their price beyond the reserve. Otherwise it makes the plain vehicle, so nothing waits for them.
- **The charging station first.** No electric vehicle is ordered until a finished station has power. If it was sent electric vehicles, the station goes to
  the front of the list of wants. One station; if it is lost, another.
- **No group is stranded.** A group takes at most five electric vehicles for each battery carrier it has, and the home guard, which
  stands beside the station, six. Others wait at the base, and a carrier is ordered for them. If it can't make carriers, they join any group. One carrier each for up to
  two main force groups with four fighting vehicles is ordered beforehand. Carriers come on top of a group's plan, and one drives in its
  convoy beside the tanker and the supply truck.
- **Charge counts like fuel** when it asks whether vehicles are full before an operation and whether they can reach a target.
- **Solar instead of a generator** when a base that needs more power has less than 150 fuel and what a solar field costs.

## 8. Knowledge and scouting

- It remembers vehicles and buildings as last seen, as the player does. A remembered vehicle counts for
  less as time passes: full strength for 30 seconds, down to nothing at five minutes.
- It knows a deposit only once it has explored the ground it is in, as the player does. While some good has no working mine
  (or too little of it) and no deposit it knows of to put one on, one scout place at a time is a spot it has never seen,
  its own side of the map first. A deposit found joins the scouting rounds.
- Two recon vehicles scout from the start: first its own deposits and the middle, then the enemy's likely
  forward operating base sites, then around the enemy base. They turn back when they see armed enemies.
- Before an operation, a scout looks at the target. Without a look in the last three minutes it adds 30%
  to its estimate of the defense.
- **Transmitters** it knows only from its signals-detection vehicles, as a place that may be rough and says nothing of what stands
  there. It reacts to a new one after the level's delay, as to anything it sees.
- **Hint:** if it has found no enemy building by minute 10, or has lost sight of everything for six
  minutes, it is told a point within 300 m of a random enemy building. It sends a scout there. The hint
  never gives a target. It is logged.

## 9. Fighting

### Groups

It uses companies, with their formations and automatic supply lines:

| Company | Purpose | Made of |
|---|---|---|
| 1 | Home guard | 3–4 tanks and robots; never leaves the base area |
| 2, 3 | Raiders | 4 recon vehicles, a tank, a fuel tanker and a supply truck |
| 4, 5, 6 | Main force | Tanks and robots, 1 scout, a command post, a tanker, a supply truck and a Field Maintenance Vehicle |
| 7 | Feint | Borrowed from the others when needed |

Every order to more than one vehicle names a formation, the same four as the player's, and all who get it draw up as one body, whatever
groups they are from. All levels of difficulty use them:

| Formation | For |
|---|---|
| **Line** | The home guard where it waits, facing the enemy's headquarters; every defense; a force that guards a forward operating base, up to `orders.longestLine` vehicles; a feint where it shows itself |
| **Wedge** | The fighting vehicles of an assault, from one waypoint to the next and into the target; a raid on its last stretch and at its target |
| **Column** | Raids and feints on the way there and back; more groups coming up to the look-out |
| **Block** | Where a force gathers, the groups that wait side by side at home, support vehicles, and going home from an assault |

New vehicles join the group farthest below its planned size: the home guard first, then the raiders,
then the main force. A group's tanker and supply truck are asked for once it has three fighting vehicles,
and they run its supply line, so that a raid can go far.

By the game's rules (`DESIGN.md`, section 8.2) a vehicle put in a group drives to it by itself, and new ones come with full supplies,
the opponent's as the player's. It uses no rally points: it picks a group for each vehicle as it comes out. While a
group is out on a raid or an assault (after gathering, before it is over), a new vehicle joins it on paper and
stays at the base, because it would cross the map alone. A group that is waiting isn't sent to its waiting place again for the sake of one that is still coming.

### Strength

One vehicle: `√(damage per second × health × (1 + armor ÷ 10))`, times its health share. With today's
figures a tank is about 110, a recon vehicle 50, a robot 36. A group's strength is the sum. A fight is
worth it at **1.3 times** the enemy's estimated strength, and a group pulls back below **0.6 times**. An assault
wants **1.7 times** and pulls back below **0.4 times** the enemy near it, or with a quarter of what it set out with
(`assaults` in `ai.json`, raised 2026-12-22).
The difficulty level adds an error to every estimate of the enemy.

A loaded launcher counts as 60, an empty one and unarmed vehicles as nothing.

### Operations

Each one moves through gather, approach, strike, and withdraw or done. Rules for all:

- **Gather first.** Nobody leaves the staging point until 80% of the group is within 120 m of it, or 90
  seconds have passed with at least 60% there.
- **Approach** by one of the map's two or three routes (section 10), by attack-move from point to point.
  Raiders go their own quiet way instead: see below.
- **Never in dribs and drabs.** Stragglers wait at the staging point for the next operation.
- **Withdraw** below the strength limit, when under 25% ammunition with no supply truck, or when the goal
  is gone. Move, don't attack-move, to the nearest base.

| Kind | Goal | Starts when |
|---|---|---|
| **Scout** | Look somewhere | All the time |
| **Raid** | A convoy road, remote mine or forward operating base seen or guessed | From minute 8, a raider group is ready, and 3–5 minutes since the last |
| **Defend** | Enemies near a base, mine or route | At once, with the nearest groups that are strong enough together |
| **Assault** | A forward operating base first, the headquarters when strong enough | Stance is Assault and the supply check passes |
| **Feint** | Be seen somewhere else | One assault in three, 60–90 seconds before it |

**Repairs in an operation.** An assault waits up to 60 seconds for vehicles that are at repairs, then goes without them. The Field
Maintenance Vehicle keeps behind the line with the command post. Vehicles below 35% health go back to it, at most a
quarter of the line at a time, and return at 70%. After a win, a badly damaged force goes home to be repaired instead of going
on, and one that withdraws goes to the base with the repair depot if everyone has the fuel. A raid leaves behind those
below half their health while there is a depot to repair them.

### Raids

- **Targets**, by worth: trucks seen on a road in the last minutes (100), a forward operating base (90), a remote mine (80),
  and, as a guess, a point every 100 m along the enemy's supply road from its entry points to its
  headquarters (80). Minus 0.02 for each meter away, and 0.25 for each meter closer than 400 m to the
  enemy headquarters, whose guard is always near.
- **Range.** Only the vehicles with the fuel to get there go, 1.4 times the straight distance. A group
  without its tanker and supply truck on its supply line must have the fuel to come back as well.
- **The quiet way.** It gathers at its own waiting place and goes round the enemy headquarters, its forward operating bases
  and the guns seen lately, keeping 350 m clear where it can.
- At an empty road it attacks trucks that come within 250 m. One that finds no trucks forgets that place.

### Electronic warfare

`ElectronicWarfare`, on Normal and Hard; Easy uses none. The figures are `electronic` in `ai.json`, the rules of the vehicles are in
[UNITS.md](UNITS.md), section 3.

- **What it makes:** at most two jammers and two signals-detection vehicles, one of each to a main force group with at least five
  fighting vehicles, and only while its headquarters holds twice the price beyond the reserve. They come on top of a
  group's plan, so no group waits for them. It takes the technologies Signal discipline and Sensor fusion; without them (as in battles on their own) it
  asks for neither, but uses what it was sent or has captured.
- **When a jammer transmits:** it goes with its group, in an assault or a defense, silent. It starts when the group fights and an armed enemy is
  within 300 m, keeps 90 m behind the line (farther back its circle wouldn't reach), and falls silent 10 seconds after the last. Strike drones seen
  within 350 m silence it for 12 seconds. Its command posts never go silent: its robots need them.
- **Located transmitters** are raid targets (95, between trucks and a forward operating base) when they are known to within 100 m, were heard in the
  last 30 seconds and lie more than 300 m from the enemy headquarters. A raid on one follows it when it moves, and takes it to be guarded with
  strength 100 if nobody has looked. A loaded drone launcher within its range sends a salvo there, one every 20 seconds.
- **Being jammed:** with a fifth of a force cut off, that force shoots at a jammer it sees within 250 m before anything else. For ten minutes after it was
  jammed it wants detectors before jammers.
- **Detectors** go with an assault behind the line. Between operations they listen in front of the base nearest the enemy, 160 m apart, so that
  the two of them place exactly what they hear.
- **Measured** (2026-12-23, 32 battles of 90 minutes, with it against without it): no difference beyond chance. Won 2 against 1,
  29 undecided; built 128.5 against 129.8, lost 90.1 against 93.8. No raid in them went for a transmitter. Raising its value
  to 130 and allowing fixes of 180 m made it 1 raid of about 114 and no measurable difference, so that isn't kept.

### Supply check for an assault

All must hold before the group leaves staging:

- everyone has at least 90% fuel and ammunition
- the group has a tanker and a supply truck, two supply trucks if the goal is the headquarters, and its
  supply line has a convoy design
- the base it draws on holds at least 150 fuel and 60 ammunition after filling everyone
- if the way to the goal from its nearest base is over 1,800 m (`forwardMeters`; 1,200 until 2026-12-22), a forward
  forward operating base is built on the way first

### Danger map

A coarse grid (64 m squares). Losses add to the squares around them, and the figure halves every five
minutes. Routes through high squares cost more, so it stops walking into the same ambush. A raid that
went well leaves a low figure there, so it comes back.

### Crossings

Code: `Ai/Crossings.cs`; figures: `crossings` and `danger.engineerAtCrossing` in `ai.json`.

- **What it knows:** the map's bridges stand until one of its own vehicles has seen one down. A bridge the player built counts once it has been seen.
- **Which way:** the usual one, unless a bridge on it is known to be down or strongly watched (enemies worth 150 or more within 200 m). Else another bridge or the ford, if that costs at most
  1.5 times as much; else a pontoon bridge; else the long way round. With none of these the assault is called off.
- **On the way** it plans again when it sees that a bridge ahead has fallen. If the last one falls while it is going in, it breaks off. Raids do the same, without pontoons.
- **Engineers:** up to two go along, behind the fighting vehicles, only when the way needs a pontoon. The force stops 40 m short of the bank, and work begins once no armed enemy has been
  seen within 250 m for 10 seconds.
- **Giving a crossing up:** an engineer lost there, or the bank not held for 90 seconds (180 once work has begun). That place is left alone for 10 minutes. After two pontoons shot down
  the assault lays no more.
- **An engineer lost by the water** counts 120 in the danger map. Above 60, or with an armed enemy near, none is sent there, also not for mending or roads.
- **Limit:** a force already across doesn't lay a bridge to get home.

## 10. Reading the map

Worked out once, at the start, from geography both sides know:

- two or three **approach routes** between the two headquarters: the best path, then the best path with
  the first made expensive, and again
- **crossings**: the bridges on those routes (water can't be driven through, except slowly at the map's one ford)
- **staging points**: open ground with trees or distance between it and the enemy, about a third and two
  thirds of the way
- **sites**: each entry point and each deposit found so far (worked out again as more are), its distance to both sides, and whose side it is on

## 11. Strategist

Every ten seconds it scores the stances and takes the best. It keeps one for at least 90 seconds, except
that Defend can come at any time.

| Stance | Chosen when | What it changes |
|---|---|---|
| **Open** | Until the opening is done or minute 12 | Follows the opening |
| **Expand** | Income of a needed good is low, and the army isn't clearly weaker | Forward operating bases, mines and escorts first |
| **Harass** | Enemy convoys or remote mines are known and raiders are ready | More raiders |
| **BuildUp** | Economy is steady and the army is below what the next assault needs | Tanks, tankers and ammunition first |
| **Assault** | Estimated strength is at least 1.7 times the defense, and the time allows it | Starts an assault |
| **Defend** | An enemy force near a base that matters (a tank's strength or more) is stronger than what it has there: the home guard and groups waiting by it, or an assault gathering at a forward operating base. A base matters if it is the headquarters, has plants or factories within 350 m (`defense.matters`: materials and arms), or is a forward operating base an assault waits at or gathers by; a forward operating base out on its own doesn't, and base defense meets enemies there without calling everyone home | All groups come home |
| **Recover** | It has lost 40% of its army in five minutes, or the last assault failed | Fills up groups before anything else |

Every assault needs more strength than the last: what the last target turned out to hold, times 1.7.
After a failed assault it prefers another route or target.

**Pacing.** At least eight minutes between assaults on Normal. From minute 60 the gap shrinks to four, the
home guard shrinks to two vehicles, and the goal is always the headquarters.

**As built (milestone 5).** Where the code differs from sections 9 to 11:
- `Strategist` replaced `Schedule`, which is gone. While building up or recovering, new vehicles fill the main
  force before the raiders.
- An assault gathers and fills up inside the reach of a base, so that everyone can refuel and rearm there: the base
  nearest the target that can fill the force, else the headquarters. The map's staging points serve as forward
  forward operating base sites.
- A forward operating base (changed 2026-12-21, after the duels showed forces emptying their own forward operating bases): the force fills up
  at home, tankers and supply trucks loaded, while the forward operating base is begun and built. Then it guards the forward operating base from
  1.5 times its reach out, toward home, so that it doesn't fill up from it, while the convoys stock it. It moves up
  only once the forward operating base has a road home and holds what the whole force will take there (what it burns on the way,
  what anyone lacks, and what its tankers and supply trucks give out) and its reserve (60 fuel, 40 ammunition), at
  most 90% of what the forward operating base can store. While an assault waits for a forward operating base, that forward operating base's routes get three trucks and
  its road comes first, and routes to other forward operating bases stand down so that their trucks are free. The site is about
  800 m short of the target (`depotShort`). It is chosen only where the base planner finds room for a forward operating base, and
  armed enemies seen there count only if the force couldn't clear them at 1.3 to 1. A site that couldn't be begun
  within 90 seconds isn't chosen again within 150 m for ten minutes (`CommanderState.FailedSites`). Targets that
  would need a forward operating base are worth 30 less, so nearer ones come first.
- An assault still filling up at a base, not yet moved up to its forward operating base, isn't called off when the stance
  turns to Defend: base defense takes the groups it needs from it, and the rest stay ready.
- At the look-out it waits up to 90 seconds for a scout to look, when it can't see the target itself, and calls the
  nearest scout off its rounds for it.
- On the last leg, a defense that has grown too strong is weighed at the look-out (wait, turn elsewhere, or call off)
  unless the force is already under fire.
- Ammunition shares for following up and pulling back are weighted by each vehicle's strength.

**As built (milestone 6).** Where the code differs from sections 9 to 12:
- **Reaction delay** filters what the strategist and the operations read: `SideView.Reacted` and `ReactedBuildings` hold
  the contacts and buildings whose delay has passed. A delay is drawn once for each id the first time it is seen and kept
  in `CommanderState.Noticed`. Scouts, expansion, the base planner and the vehicles themselves still use the immediate
  lists, so a vehicle shoots back at once. A lost building isn't a separate trigger: rebuilding already waits longer than
  any delay, and the loss is noticed through the enemy that caused it.
- **Strength error** is drawn once for each group of enemies within 200 m and kept for two minutes
  (`CommanderState.Judgments`). The level `exact` (no delay, no error, no feints) is for tests only and isn't offered in
  the menu; the tests of single rules play at it, and the tests of the levels use the others.
- **Hard's goods** apply to each side's starting goods and to each supply line from home, by its commander's level.
- **Feints** (`FeintHandler`) take two to four recon vehicles from an idle raider group into company 7, send them down
  the map's route that lies farthest from the assault's, and stop at the edge of what it knows of the enemy's ground.
  The assault waits for its feint to have been out for the lead (60–90 s) and no longer. A feint takes one of the
  operations places, so on Normal (two) it only happens when no raid is running.
- **Pacing:** from minute 60 only the headquarters is a goal, the gap between assaults is halved (`gapShare`), the
  home guard keeps two tanks and the rest join the main force, and no raid starts within 60 s of a failed assault.
- **Timeline:** `CommanderState.Timeline` keeps at most 12 main moves in plain words (the first two and the latest),
  written by the quartermaster (base done), the raid handler (first raid), the assault handler (each assault's
  outcome, with its feint) and the strategist (big losses, at most one in ten minutes). `BattleResult` carries it with the
  level and the number of rescues, and the result screen lists it.

### Goals

A campaign battle has a goal: an attacker with a time limit, who has to destroy the headquarters, or in a raid a number of forward
operating bases. `SideView` hands the commander that goal and the time left, which both sides know; nothing else is new knowledge.
`Mission` works out the side's role from it, and the role's figures are in `ai.json` under `roles`. **Without a goal there is no role,
and it plays exactly as described above.**

| Role | What it does |
|---|---|
| **attacker** | Plans backward from the limit. Its last hour comes when what is left is the time to get ready (`prepareMinutes`), the drive between the headquarters at `pace`, and the fight (`strikeMinutes`). Until then it builds only what pays off in time (`paybackMinutes`) and attacks early if it is strong enough for the headquarters and for the most it has seen of their army (`countsArmy`), at odds that fall from `odds` to `lastOdds`. Then everything goes, nothing calls it back, and new vehicles follow. In the last `onlyGoalMinutes` it shoots at the headquarters alone |
| **defender** | Only has to hold: a bigger home guard, repairs, no raids. It attacks only when its army is `counterOdds` times the most it has seen of theirs within `counterMinutes`, and starts nothing that won't pay off in time |
| **raider** | One force, no economy (`builds`). It goes straight for the forward operating bases that count and never for the headquarters or the base of the region's own industry. Those it hasn't seen it looks for at the places in `search`, which are the same on every map. It doesn't wait at the look-out for a scout. It turns back at `pullBack` and `fewLeft`, earlier than in an assault, and stays home below `stopBelow` of what it came with |
| **raided** | Like the defender, with one main force group fewer |

- **A campaign's army is there from the start**, up to 175 vehicles, not the twenty of an even battle. With `everyone`, vehicles no group has
  a place for join the smallest main force group, and all groups go together. A force of more than `crowdFrom` vehicles gets more room to
  gather and arrive in, by the square root of its size; otherwise it would never be all there. One that has
  come to a stop with half of it around a waypoint goes on.
- **No long preparations:** no forward operating base for an assault (`forward`), and a force that has gathered leaves after
  `readySeconds` whatever it still lacks.
- **An attacker knows where the headquarters is**, as both sides know both corners, and can set out for it unseen. The building itself becomes the
  target once it has been seen.
- **The region's own industry** (`SideView.OfTheSite`) doesn't stand in for the buildings of the opening, and one of its works that stands idle
  is no reason not to build another. What it makes still counts as income.
- The groups come from `Mission.Groups`: the role's, or those in `forces`.

## 12. Difficulty

| | Easy | Normal | Hard |
|---|---|---|---|
| Delay before reacting to something new | 20–40 s | 8–15 s | 3–6 s |
| Error in judging enemy strength | ±35% | ±20% | ±10% |
| Operations at once, besides scouting and defense | 1 | 2 | 3 |
| Earliest raid | 12 min | 8 min | 7 min |
| Earliest assault | 30 min | 20 min | 18 min |
| Least time between assaults | 12 min | 8 min | 6 min |
| Feints | never | one in three | one in two |
| Electronic warfare | none | yes | yes |
| Starting goods and supply from home | as yours | as yours | 25% more (battles on their own; in a campaign its nation makes 10% more at home instead) |

Mistakes come from delay and misjudgment, never from random bad orders.

In a battle with a goal the levels count on top of the role: `firstAssault` and `assaultGap` of a role are shares of the level's
minutes, and delay, error, operations at once and goods stay the level's.

## 13. Where it will be hard, and the shortcut

| Difficulty | Shortcut |
|---|---|
| Economies that lock up, such as no steel to build the steel mill | Tested openings, reserves, and the rescue |
| Good-looking bases | Scoring rules and spare room, not layouts |
| Supplying an attack | The player's company supply lines do the driving; the check decides whether to go |
| Reading terrain | Routes and staging points worked out once |
| Units arriving one at a time | The gather rule |
| Seeming cunning | Feints and another route after a failure |
| Seeming experienced | The danger map |
| Seeming human | Delays and misjudged strength |
| Not finding the player | The hint |
| Showing its intelligence | The timeline on the result screen |
| Judging whether it is fun | Tests can't. Playtest from milestone 3 on |

## 14. Testing

- **Rules** get headless tests as usual, on the smallest battle that shows them. The suite had 89 tests
  and took 18 seconds when this was written, close to the 20-second limit in [CLAUDE.md](CLAUDE.md), so
  **whole battles don't go in it**.
- **Whole battles** are played by `dotnet run --project src/LogRts.SimTests -- duel`: two commanders,
  several seeds, side by side. It prints a table and fails on the limits below.
- **Fairness test:** two copies of a battle differ only in something the commander hasn't seen. Its orders
  must be identical.
- **Battles with a goal:** `campaigns --battles --kind=attack|defense|raid|raided --seeds=1-24 --stop=500` plays battles of one kind out of
  campaigns (`raided`: the enemy raids the player). It says whether the attacker reached the enemy's base (three armed vehicles within 300 m of
  the headquarters, or of a base that counts), and `--log=FOLDER` writes what each side did.
- **Debug view** (F4): its stance, wants, operations, what it knows, and its log, drawn over the map.

**Limits for `duel` at the end of each milestone** (Normal against Normal; eight seeds, 80 for milestone 3):

| After | Must hold |
|---|---|
| 3 | The opening is finished by minute 15 in at least 70 of 80 (7 of 8 until 2026-12-22); at most one rescue a side on average; no refused order repeated more than 20 times |
| 4 | Both sides lose trucks to raids in at least 6 of 8 |
| 5 | The first assault leaves between minutes 18 and 28 in at least 6 of 8; at least 6 end with a headquarters destroyed by minute 120 |
| 6 | Half the battles last 55–95 minutes; Hard beats Easy in at least 7 of 8 |

- **The opening check wants everything standing at once.** A side that has built all of its opening and lost a truck or a mine again before
  minute 15 counts as late. For each late side the printout names what it lacked and whether it had every part once.
- **What is left is fighting, not planning** (looked at 2026-12-22). In 8 late battles of 80, five had built everything once and
  lost trucks, tanks, engineers or a mine again, two had a mine shot while it was being built, and one was short of steel. It raids more
  often before minute 20 than it did before the logistics changes (1.35 raids a side, 0.36 before), so more is lost by then. Production speed isn't behind
  it: with the slower mills, seeds 41 to 80 gave 34 of 40, not 38.
- **`--check=3` plays 80 battles**, by the user's decision of 2026-12-22: with the true rate at nine in ten, about one run of eight in five
  missed the limit of 7. Seeds 1 to 8 go to minute 90, for the rescues and refused orders, and seeds 9 to 80 stop at minute 20. It takes
  five to six minutes and stands at 71 of 80 (74 before the logistics changes, 72 before free supplies). With `--seeds` or `--minutes` all battles are the same length.
- **New vehicles with full supplies** (2026-12-22, seeds 1 to 8, 90 minutes, a side): 97 built by minute 60 instead of 86, 58 lost instead of 49, 63
  alive instead of 60. By minute 20 it is 30 built instead of 23 and 46 alive instead of 40. Joining by itself came in with it, so the two aren't told apart. Not tuned for.

## 15. Accepted limits

- It can't reason about bridges as targets. It repairs those it needs and never plans to destroy one.
- Placing a building on ground where something unseen stands is refused, which tells either side that
  something is there.
- Ground leveled for an unseen building can be noticed on the terrain.
- It doesn't recognize bluffs or deliberate bait beyond the danger map.

## 16. Later

- An enemy already dug in.
- Turrets, if the game gets them.
- Named commander personalities, as sets of figures in `ai.json`.
- Using cyber and aircraft once they exist.
- Silencing its own command posts when drones come for them.
