namespace LogRts.Campaign;

// The sections of rules.json about forces, fights and the end of the war.

public sealed class ForceRules
{
    /// <summary>Regions a force can cross in a turn along rail.</summary>
    public int RailSteps { get; set; }
    /// <summary>The most health mended in a turn, of 1.</summary>
    public float RepairPerTurn { get; set; }
    /// <summary>What making a wreck whole again would take, as a share of a new vehicle's cost.</summary>
    public float RepairCost { get; set; }
}

public sealed class ViewRules
{
    /// <summary>How wrong a nation can be about the strength of forces next door, as a share.</summary>
    public float Error { get; set; }
    /// <summary>The error is divided by one plus this for each recon vehicle near them.</summary>
    public float Recon { get; set; }
}

/// <summary>Auto-resolve (<see cref="AutoResolve"/>).</summary>
public sealed class CombatRules
{
    /// <summary>The losses of two sides, as shares, differ by the ratio of their effect to this power.</summary>
    public float Exponent { get; set; }
    /// <summary>The effect of a side with no supply at all, of 1.</summary>
    public float Unsupplied { get; set; }
    /// <summary>What equal sides lose of what they have in a round.</summary>
    public float RoundLoss { get; set; }
    /// <summary>Rounds a fight goes on at most, and that a fully supplied side can fight.</summary>
    public int Rounds { get; set; }
    /// <summary>Rounds even a side without supply can fight.</summary>
    public int LeastRounds { get; set; }
    /// <summary>The loss at which a side retreats.</summary>
    public float BreakAt { get; set; }
    /// <summary>The minutes for which the free goods of a battle that is played arrive in one that is worked out.</summary>
    public float FreeMinutes { get; set; }
    /// <summary>The spread of each side's luck for a whole fight.</summary>
    public float Luck { get; set; }
    /// <summary>What ground does for the defender's effect, by terrain.</summary>
    public Dictionary<string, float> Terrain { get; set; } = new();
    /// <summary>What each level of fortification adds to that.</summary>
    public float Fortification { get; set; }
    /// <summary>The part of the strength lost that is vehicles destroyed; the rest is damage to the others.</summary>
    public float Destroyed { get; set; }
    /// <summary>How hard unarmed vehicles are hit, against armed ones.</summary>
    public float SupportLoss { get; set; }
    /// <summary>What a side loses of what is left when it is driven off.</summary>
    public float Pursuit { get; set; }
    /// <summary>The most the winner may have lost for the win to be decisive.</summary>
    public float Decisive { get; set; }
    /// <summary>Fights played out for a forecast.</summary>
    public int Forecasts { get; set; }
}

public sealed class OperationRules
{
    /// <summary>What an operation takes besides upkeep: full tanks and full loads.</summary>
    public float Tanks { get; set; }
    public float Loads { get; set; }
    /// <summary>The share of a wreck's crew that is lost.</summary>
    public float Casualties { get; set; }
    public BuildupRules Buildup { get; set; } = new();
    public RaidRules Raid { get; set; } = new();
    public PlayedRules Played { get; set; } = new();
    public CaptureRules Capture { get; set; } = new();
    public ClashRules Clashes { get; set; } = new();
    public AggressionRules Aggression { get; set; } = new();
    public BattleRules Battle { get; set; } = new();
    public HelpRules Help { get; set; } = new();
}

/// <summary>Help for a region that is attacked: reserves, and forces next door.</summary>
public sealed class HelpRules
{
    /// <summary>When it reaches a battle, in minutes after it began.</summary>
    public float Minutes { get; set; }
    /// <summary>The part of its strength that counts in a fight that is worked out, because it comes late: against an offensive and against a raid.</summary>
    public float Worth { get; set; }
    public float RaidWorth { get; set; }
    /// <summary>What an attacker expects: this share of the strength seen next door to the target, and for reserves this share of all of the enemy's that has been seen.</summary>
    public float Neighbors { get; set; }
    public float Reserves { get; set; }

    public float WorthFor(OperationKind kind) => kind == OperationKind.Raid ? RaidWorth : Worth;
}

/// <summary>What a battle that is played starts with, and how long it may take.</summary>
public sealed class BattleRules
{
    /// <summary>Minutes the attacker has: the player's offensives, the enemy's, and raids.</summary>
    public float Attack { get; set; }
    public float Defense { get; set; }
    public float Raid { get; set; }
    /// <summary>The depots a raid finds, and how many it has to destroy.</summary>
    public int Depots { get; set; }
    public int DepotsToDestroy { get; set; }
    /// <summary>Lent to each side for the battle and not counted afterwards: at least so many of each.</summary>
    public Dictionary<string, int> Support { get; set; } = new();
    /// <summary>What each headquarters has besides the goods brought for the operation, as far as its region has them in stock.</summary>
    public Dictionary<string, float> Goods { get; set; } = new();
    /// <summary>What usually arrives in a minute, by good, and the least and the most of that which links and stocks can make of it.
    /// The least is free, and holds for what a headquarters starts with too.</summary>
    public Dictionary<string, float> Supply { get; set; } = new();
    public float LeastSupply { get; set; }
    public float MostSupply { get; set; }
    /// <summary>What can be bought for a battle: by good, the most of it as a share of what usually arrives, and the price as a share of the market's.</summary>
    public Dictionary<string, float> Buy { get; set; } = new();
    public float BuyPrice { get; set; }
}

public sealed class BuildupRules
{
    /// <summary>What projects cost there, of 1.</summary>
    public float Cost { get; set; }
    /// <summary>How many turns' work they do in one.</summary>
    public int Speed { get; set; }
}

public sealed class RaidRules
{
    /// <summary>The most that go.</summary>
    public int Vehicles { get; set; }
    /// <summary>The part of the defenders that meets them.</summary>
    public float Met { get; set; }
    /// <summary>How many facilities a raid that gets through damages, and how badly.</summary>
    public int Facilities { get; set; }
    public float Damage { get; set; }
    /// <summary>The same for roads, rail and port.</summary>
    public float Transport { get; set; }
    /// <summary>The share of the stock that is burned.</summary>
    public float Stock { get; set; }
}

/// <summary>What the wreckage of a battle that was played comes to.</summary>
public sealed class PlayedRules
{
    /// <summary>The damage to roads, rail and port when every bridge of the map is down.</summary>
    public float Bridges { get; set; }
    /// <summary>The share of the stock burned by a raid that gets through and leaves the industry alone.</summary>
    public float RaidStock { get; set; }
}

public sealed class CaptureRules
{
    /// <summary>The least and most damage to each facility.</summary>
    public float[] Damage { get; set; } = Array.Empty<float>();
    public float Transport { get; set; }
    /// <summary>The share of the stock that is taken whole.</summary>
    public float Stock { get; set; }
    /// <summary>The share of the enemy's wrecks a victor can use again.</summary>
    public float Vehicles { get; set; }
    /// <summary>Turns until a region gives its new controller all it can, and what it gives of that at first.</summary>
    public int Turns { get; set; }
    public float Yield { get; set; }
    /// <summary>Of those turns, the ones in which no offensive can start from the region: its new holder digs in first.</summary>
    public int Hold { get; set; }
}

public sealed class ClashRules
{
    public int Least { get; set; }
    public int Most { get; set; }
    /// <summary>The part of each side's force that is in it.</summary>
    public float Share { get; set; }
    public int Rounds { get; set; }
    /// <summary>What it uses of what an operation of the same size would.</summary>
    public float Goods { get; set; }
    /// <summary>The chance that a side beaten decisively at twice the odds loses its region.</summary>
    public float Breakthrough { get; set; }
}

public sealed class AggressionRules
{
    /// <summary>What attacking one local nation does to relations with the others.</summary>
    public int Relations { get; set; }
    public float WarSupport { get; set; }
}

public sealed class GarrisonRules
{
    public float Regrow { get; set; }
}

public sealed class WarSupportRules
{
    public float Start { get; set; }
    /// <summary>Where it drifts to when nothing happens, and how fast.</summary>
    public float Middle { get; set; }
    public float Drift { get; set; }
    /// <summary>For each hundred people lost.</summary>
    public float Casualties { get; set; }
    /// <summary>For each of the goods that is at nothing at home.</summary>
    public float Shortage { get; set; }
    public List<string> Goods { get; set; } = new();
    public float RegionLost { get; set; }
    public float KeyLost { get; set; }
    public float RegionTaken { get; set; }
    public float KeyTaken { get; set; }
    public float Win { get; set; }
    public float DecisiveWin { get; set; }
    public float Loss { get; set; }
    public float DecisiveLoss { get; set; }
}

public sealed class VictoryRules
{
    /// <summary>Key regions to hold, and the turns in a row.</summary>
    public int Keys { get; set; }
    public int Turns { get; set; }
    /// <summary>The turn after which an armistice ends the war.</summary>
    public int LastTurn { get; set; }
    /// <summary>The figures of a short war, chosen at the start.</summary>
    public ShortWarRules Short { get; set; } = new();
}

public sealed class ShortWarRules
{
    public int Turns { get; set; }
    public int LastTurn { get; set; }
}

/// <summary>Figures of a custom battle.</summary>
public sealed class CustomRules
{
    /// <summary>The vehicles of an army by id, for "small", "medium" and "large".</summary>
    public Dictionary<string, Dictionary<string, int>> Armies { get; set; } = new();
}

public sealed class EventRules
{
    /// <summary>The chance each turn for each major nation.</summary>
    public float Chance { get; set; }
    /// <summary>Turns before the same event can come to a nation again.</summary>
    public int Again { get; set; }
}

/// <summary>campaign/ai.json.</summary>
public sealed class StrategicAiRules
{
    public Dictionary<string, LevelRules> Levels { get; set; } = new();
    public EconomySection Economy { get; set; } = new();
    public RailSection Rails { get; set; } = new();
    public ArmySection Army { get; set; } = new();
    public TargetSection Targets { get; set; } = new();

    public sealed class LevelRules
    {
        public float Error { get; set; }
        public float Chance { get; set; }
        /// <summary>What home makes on top, as a share.</summary>
        public float Goods { get; set; }
        /// <summary>Said to the player when choosing a level.</summary>
        public string Blurb { get; set; } = "";
    }

    public sealed class EconomySection
    {
        public int Projects { get; set; }
        public float CoverTurns { get; set; }
        public float Spend { get; set; }
        public float Reserve { get; set; }
        /// <summary>Turns of crew pay, beyond what comes in, that it keeps in hand and builds no vehicles without.</summary>
        public float PayTurns { get; set; }
        public float SellAbove { get; set; }
        public float SellTurns { get; set; }
        public float FullLink { get; set; }
        /// <summary>How badly fuel, or electronics, must be missed for it to change its mind about drives.</summary>
        public float DriveShort { get; set; }
        /// <summary>A solar field is built where it saves at least this much fuel a turn.</summary>
        public float SolarSaves { get; set; }
        /// <summary>A gift of this much goes to a local nation when at least <see cref="GiftSpare"/> is free to spend, to one with
        /// relations of at least <see cref="GiftFrom"/>, and not again for <see cref="GiftEvery"/> turns.</summary>
        public float Gift { get; set; }
        public float GiftSpare { get; set; }
        public int GiftFrom { get; set; }
        public int GiftEvery { get; set; }
        /// <summary>No research laboratory is begun with fewer turns of war than this left.</summary>
        public int LabTurns { get; set; }
    }

    /// <summary>What it is worth to the computer to bring a region onto the rail grid.</summary>
    public sealed class RailSection
    {
        /// <summary>Rails laid at once, besides its other works; bridges get one place more.</summary>
        public int AtOnce { get; set; }
        /// <summary>For each deposit, and each level of industry.</summary>
        public float Deposit { get; set; }
        public float Facility { get; set; }
        /// <summary>Next to an enemy, and where it gathers for an attack.</summary>
        public float Front { get; set; }
        public float Gathers { get; set; }
        /// <summary>The part that counts of the best region that could come next.</summary>
        public float Beyond { get; set; }
        /// <summary>Below this it lays no rail.</summary>
        public float Least { get; set; }
    }

    public sealed class ArmySection
    {
        public float Least { get; set; }
        public float Guard { get; set; }
        public float Odds { get; set; }
        public float Leave { get; set; }
        /// <summary>The part of the force it gathers whose attack it makes and buys goods for.</summary>
        public float Attack { get; set; }
        /// <summary>The parts of a force it considers sending on an offensive, largest first.</summary>
        public float[] Parts { get; set; } = Array.Empty<float>();
        /// <summary>It sends no more vehicles to where forces had less supply than this.</summary>
        public float Fed { get; set; }
        public int PoolFull { get; set; }
        public int PoolLow { get; set; }
        /// <summary>It buys goods for an attack whose forecast is no better than this.</summary>
        public float Buy { get; set; }
        public float Recon { get; set; }
        public float Horizon { get; set; }
        /// <summary>Vehicles without a weapon that go along, by id, for each hundred that fight.</summary>
        public Dictionary<string, float> Support { get; set; } = new();
        /// <summary>Those that charge others, for each hundred electric ones.</summary>
        public Dictionary<string, float> Chargers { get; set; } = new();
        /// <summary>The share of the plants' time that goes to them while some are lacking.</summary>
        public float SupportShare { get; set; }
    }

    public sealed class TargetSection
    {
        public float Key { get; set; }
        public float Entry { get; set; }
        public float Deposit { get; set; }
        public float Facility { get; set; }
        public float Link { get; set; }
        public float Plain { get; set; }
        public float Liberate { get; set; }
        public float Neutral { get; set; }
        public float Stay { get; set; }
        public float Impatience { get; set; }
        public float LeastChance { get; set; }
        public float RaidChance { get; set; }
    }

    /// <summary>When it is attacked.</summary>
    public AnswerRules Answer { get; set; } = new();

    public sealed class AnswerRules
    {
        /// <summary>Help has to make the region at least this much more likely to hold, and no more goes than makes it this likely.</summary>
        public float Gain { get; set; }
        public float Enough { get; set; }
        /// <summary>When it attacks: how far it reckons with the help its forecast allows for, from 0 for not at all to 1.</summary>
        public float Expect { get; set; }
    }
}
