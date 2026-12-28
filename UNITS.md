# Units and Near-Future Warfare

Status: **First version.** This document defines the kinds of units in the game and the
near-future systems they fight through: the control network, electronic warfare, cyber, and
drones. Unit lists are **Draft** rosters to refine during development; the rules in
sections 1–5 are decisions (see section 10).

**In the game now (2026-12-23):** thirteen vehicles, the same for both sides: main battle tank, recon vehicle, armed robot, drone launch vehicle,
mobile command post, engineering vehicle, cargo truck, fuel tanker, supply truck, Field Maintenance Vehicle, jammer vehicle, signals-detection vehicle
and battery carrier. The cargo truck, recon vehicle and armed robot also come as hybrid and electric versions, the main battle tank as a hybrid (DESIGN.md, section 8.5).
The control network works, and strike drones are made, carried and launched.
Electronic warfare works, and the computer uses it on Normal and Hard (AI_OPPONENT.md, section 9):
- A **jammer** takes the enemy's network away within 250 m, strike drones' links included, and drives at 40% of its speed while it does.
- A **signals-detection vehicle** locates what transmits within 900 m, through woods: jammers, command posts, headquarters, and drone launch vehicles
  while their drones fly. One detector gives a place without a type, off by up to a fifth of the distance (at least 60 m). Two detectors, or one that
  has come 150 m since it first heard it, place it exactly. A place is kept for two minutes after it was last heard.
- **Silent mode** (jammers and command posts; M): not heard, and without effect.
- Both are crewed, unarmed, built at a vehicle plant, and belong in companies (one jammer and two detectors each). No technology holds them back yet.
  Scripted enemies (the sandbox) are always linked, and locate nothing.
In no build yet: aircraft, larger drones, artillery, air
defense, cyber and separate rosters (Phase 6); taking over enemy buildings (in no phase yet). Engineering vehicles repair damaged buildings but
the headquarters, and vehicles are repaired at a Vehicle Repair Depot (to 100%) and by a Field Maintenance Vehicle in the field (to 75%).
One that runs out goes to the nearest base with both steel and parts and comes back, also from a supply line's convoy (DESIGN.md, section 8.3).
New vehicles come with a full tank, their ammunition and their drones, drive to their building's rally point, and join their company by themselves (DESIGN.md, section 8.2).
Company vehicles that run short go to the support vehicles standing with their company by themselves (DESIGN.md, section 8.2).

---

## 1. Principles

- **Near-future warfare.** Battles reflect where warfare is heading: drones in the air and on
  the ground, sensors and data links everywhere, jamming, cyber attacks, and a premium on
  hiding and finding transmitters.
- **No dismounted troops.** Every unit is a vehicle, robot, drone, or aircraft. Crews are
  implied inside vehicles.
- **Capturing ground without infantry:**
  - **Objectives and zones** are captured by keeping any ground unit, crewed or robotic, in
    the zone without enemy ground units contesting it.
  - **Taking over enemy buildings** requires an engineering vehicle or an armed ground robot.
- **Manpower means crews.** Crewed vehicles and aircraft cost manpower (a strategic
  resource). Drones and robots cost almost none but need a lot of electronics. People versus
  parts is a real economic tradeoff.
- **Three lines to build, protect, and cut:** supply (goods), power (the grid), and control
  (the network).

## 2. The control network

- **Coverage:** Mobile command posts, relay mast vehicles, and drone ground stations project
  network coverage over part of the map. Some buildings (for example a headquarters) also
  provide it.
- **Losing coverage (out of range or jammed):**
  - **Drones and robots** fall back to **autonomous behavior**: they keep their last orders
    but fight less effectively (slower reactions, worse targeting, no new orders). The
    Autonomy tech branch makes autonomous behavior better. Robots that have stood cut off for 30 seconds,
    out of a fight, drive back to the nearest base; a move they were given before is finished first.
  - **Crewed units** keep fighting normally but lose shared targeting (they only see what
    they see themselves) and can't call artillery or receive drone spotting.
- **Network nodes are targets.** Command posts, relays, and ground stations are high-value
  targets for artillery, strike drones, and cyber operations.

## 3. Electronic warfare and detection

- **Jammers** project an area that blocks network coverage and drone control for the enemy.
- **Transmitting reveals you.** Jammers, command posts, relays, and drone ground stations
  emit signals. Enemy **signals-detection vehicles** can locate emitters, revealing them on
  the map and making them targets.
- **Emission control:** Emitting units can be switched to silent mode: hidden from signals
  detection, but not providing their function (no jamming, no coverage). Deciding when to
  transmit is a core decision.
- **GPS spoofing** degrades enemy precision-guided weapons (artillery, missiles, strike drones)
  in an area, making them less accurate.

## 4. Cyber operations

- **In battles:** A cyber operations vehicle or center generates **cyber capacity**, a
  recharging resource spent on timed operations against targets the player has detected:
  - temporarily hijack or crash enemy drones;
  - blind a radar or sensor;
  - stall an enemy convoy;
  - lock a forward operating base's stock for a time;
  - cut power to part of an enemy base;
  - plant false contacts in the enemy's view.
- **On the campaign map:** Cyber operations against enemy home production, trade, or theater
  infrastructure for a turn, balanced by investment in cyber defense.
- Cyber is visualized mostly through effects and interface (see the style guide), not models.

## 5. Drones

- **Small strike drones and loitering munitions are launched, not commanded.** Carrier and
  launcher vehicles launch them at a target area; they hunt enemies within a leash range on
  their own. The player orders the launcher, not each drone.
  Drones reach 500 m, more than twice as far as a tank's gun. On an attack-move a launcher stops
  as soon as an enemy its side can see is that near and launches as many as it takes, while the
  rest of its company fights on; it follows when they are gone. It sees only 150 m itself, so
  it needs others in the network to look ahead.
- **They are goods.** Strike drones are produced in the economy (Electronics + Parts +
  Explosives at a drone factory), carried to the front like ammunition, and used up when
  launched.
- **Larger drones are units.** Recon quadcopters, long-endurance drones, cargo drones,
  loyal-wingman drones, and ground robots are normal controllable units.
- **Network dependent.** All drones follow the control network rules in section 2.
- **Simulation budget:** Small drones are simulated as lightweight objects with their own
  budget (draft: up to ~300 at once) on top of the 500–1,000 unit target.

## 6. Roster by role

Both factions cover every role; they differ in how (section 7). Through the Energy tech
branch, vehicles gain hybrid and battery-electric variants of the same models (visual
differences: no exhaust stacks, battery pods, charging ports); see [DESIGN.md](DESIGN.md),
section 8.5. Many units are variants on
shared vehicle bodies to keep the model count manageable. Target: ~30 unit types per faction.

| Role | Units (Draft) |
|---|---|
| **Command and network** | Mobile command post; relay mast vehicle; drone ground station |
| **Crewed ground combat** | Main battle tank; heavy combat vehicle (autocannon + missiles); wheeled recon vehicle; missile tank destroyer |
| **Artillery** | Self-propelled howitzer; rocket artillery; mortar carrier |
| **Air defense and counter-drone** | Gun-based anti-drone vehicle; short-range missile system; medium-range missile system; laser anti-drone system (late tech, needs lots of power) |
| **Ground robots** | Armed robot vehicle (scouting, holding ground, capturing; fills the role infantry would); explosive kamikaze robot; mine-clearing robot; self-driving supply vehicle |
| **Air drones** | Small recon quadcopter (launched from vehicles); small strike drones and loitering munitions (goods, section 5); drone launch vehicle; large long-endurance recon/strike drone (flies from airfields); cargo drone; loyal-wingman drone (flies with jets) |
| **Crewed aircraft** | Cargo helicopter; fighter; ground-attack jet |
| **Electronic warfare** | Jammer vehicle; signals-detection vehicle; GPS spoofer |
| **Cyber** | Cyber operations vehicle (and a fixed cyber center building) |
| **Logistics** | Cargo truck; fuel tanker; ammunition carrier; battery carrier truck (charge, later with battery swapping); recovery vehicle |
| **Engineering and support** | Engineering vehicle (builds, repairs, takes over buildings); Field Maintenance Vehicle (repairs vehicles in the field, built); bridging vehicle; mine layer; mobile diesel generator |
| **Energy** | Tactical solar array kit (deployed into a solar field with battery storage); reactor module transporter (delivers and sets up a small modular reactor, late tech) |
| **Sensors** | Air-search radar; counter-artillery radar |

## 7. Faction differences

| | US-inspired nation | Chinese-inspired nation |
|---|---|---|
| **Overall** | Fewer, expensive, highly networked units | Mass and firepower |
| **Network and EW** | Largest network coverage; strongest jamming and signals detection | Standard network; tougher, more numerous relays |
| **Cyber** | Strongest cyber capacity and operations | Basic cyber |
| **Drones** | Large long-endurance strike drones; loyal-wingman drones; fewer, smarter small drones | Mass swarms of cheap strike drones; swarm launcher trucks; many cheap ground robots |
| **Ground forces** | Heavy tank with active protection; high-quality crewed vehicles | Large wheeled vehicle family on shared bodies |
| **Fires and defense** | Precision artillery | Heavy, long-range rocket artillery; layered air defense (gun-missile combo vehicles) |
| **Economy feel** | Electronics- and rare-earth-hungry | Parts-, explosives-, and volume-hungry |
| **Energy** | Hybrid drives and transportable reactors come earlier | Cheaper batteries and solar; electrifies earlier and more cheaply |

## 8. Tech tree branches

The removal of infantry and the near-future focus change the draft branches (see
[CAMPAIGN.md](CAMPAIGN.md), section 5):

- Armor
- Artillery and Air Defense (including directed energy, late tier)
- Aviation (crewed aircraft and loyal wingmen)
- **Autonomy and Drones** (drone types, swarm size, autonomous behavior when out of network)
- **Networks and Electronic Warfare** (coverage, jamming, detection, emission control, spoofing)
- **Cyber** (battle operations, campaign operations, cyber defense)
- Logistics
- **Energy** (hybrid and electric drives, charging and battery swapping, tactical solar,
  small modular reactors)
- Industry and Extraction

How technologies work in a battle (built 2026-12-22):

- Each side fights with its own technologies. In a campaign battle they are those of its nation, traits
  included; where several nations defend together, the enemy has those of the strongest one there. A setup
  without `EnemyTech` gives both sides the same.
- Something that a technology unlocks can't be ordered or placed by a side that has none of the technologies
  that unlock it. Its entry stays in the menu, grayed, and names the technology. What a side brings to the
  battle, or has standing when it begins, isn't limited.
- The computer opponent leaves out what it can't make: in its opening, its groups and everything it asks for later.
- The campaign and the battles use the same rule and the same figures. No technology unlocks anything yet.

## 9. Open questions

1. Final unit names and the exact roster per faction.
2. Whether unmanned naval vessels appear on the campaign map.
3. Counter-drone balance: how much jamming, guns, missiles, and lasers each contribute.
4. How strong cyber operations are and how often they can be used.

## 10. Decisions log

| Question | Decision |
|---|---|
| Dismounted troops | None; all units are vehicles, robots, drones, or aircraft |
| Losing the network | Mainly affects drones (autonomous fallback); crewed units lose shared targeting and spotting |
| Small strike drones | Launched from vehicles and auto-target within a leash range |
| Cyber | In both battles and the campaign |
| Drone goods and rare earths | Strike drones are produced, transported goods; rare earths added as a raw resource feeding electronics |
| Crewed aircraft | Cargo helicopter, fighter, ground-attack jet (no attack helicopter) |
| Directed energy | Late-tier tech; needs lots of power |
| Energy transition | Start on diesel; tech adds hybrid and electric vehicle variants, tactical solar, and small modular reactors; aircraft stay on fuel |
| Faction split | US-inspired: networked quality, cyber, large drones. Chinese-inspired: mass drones, rocket artillery, air defense |
