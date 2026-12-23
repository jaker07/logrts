using LogRts.Sim;

namespace LogRts.Campaign;

// A custom battle (DESIGN.md, section 4): one operation in a region of the theater, played on its own. It is a campaign state made
// for it, stopped at that battle, so that the setup is the campaign's own.

public enum CustomSize { Small, Medium, Large }
public enum CustomSupply { Poor, Normal, Rich }
public enum CustomTech { None, Tier1, All }

/// <summary>What the player chooses for a custom battle.</summary>
public sealed record CustomBattle
{
    public string Region { get; init; } = "merrow";
    /// <summary>The major nation the player leads.</summary>
    public string Nation { get; init; } = "west";
    /// <summary>An offensive or a raid.</summary>
    public OperationKind Kind { get; init; } = OperationKind.Offensive;
    /// <summary>Whether the player is the one who attacks.</summary>
    public bool Attacking { get; init; } = true;
    public CustomSize Yours { get; init; } = CustomSize.Medium;
    public CustomSize Enemy { get; init; } = CustomSize.Medium;
    public CustomSupply Supply { get; init; } = CustomSupply.Normal;
    public CustomTech Tech { get; init; } = CustomTech.None;
    public string Level { get; init; } = "normal";
}

public sealed partial class CampaignSim
{
    /// <summary>What a battle's setup is called when it is a custom one.</summary>
    public const string CustomId = "custom";

    /// <summary>In a custom battle, what each side gets as a share of the usual, whatever its links and stocks. Not saved.</summary>
    public float? SupplyShare { get; private set; }

    /// <summary>Where a custom battle can be: a region with a land neighbor to attack from, as an operation needs one.</summary>
    public static IReadOnlyList<Region> CustomRegions(CampaignData data) => data.Theater.Regions.Where(r => r.Neighbors.Length > 0).ToList();

    /// <summary>A campaign stopped at the battle chosen.</summary>
    public static CampaignSim ForCustomBattle(CampaignData data, CustomBattle choice)
    {
        var sim = New(data, 1, choice.Nation, choice.Level);
        var state = sim.State;
        int me = state.PlayerNation, them = sim.EnemyOf(me), attacker = choice.Attacking ? me : them, defender = choice.Attacking ? them : me;
        int target = data.Theater.Region(choice.Region);
        var around = data.Theater.Regions[target].Neighbors;
        // The attacker starts from a neighbor, one of its own where there is one. The defender holds all the others.
        int from = around.OrderBy(r => data.Theater.Regions[r].Owner == attacker ? 0 : 1).ThenBy(r => r).First();
        void Hold(int region, int nation) => (state.Regions[region].Owner, state.Regions[region].Controller) = (nation, nation);
        foreach (int r in around) Hold(r, defender);
        Hold(target, defender);
        Hold(from, attacker);

        int most = choice.Tech switch { CustomTech.None => 0, CustomTech.Tier1 => 1, _ => int.MaxValue };
        foreach (var nation in new[] { me, them })
            state.Nations[nation].Techs.AddRange(Enumerable.Range(0, data.Game.Techs.Count)
                .Where(t => data.Game.Techs[t].Tier > 0 && data.Game.Techs[t].Tier <= most && !state.Nations[nation].Techs.Contains(t)).ToList());
        sim._stats = null; // worked out before the technologies were given

        state.Forces.Clear();
        Force Army(int nation, int region, CustomSize size)
        {
            var force = sim.NewForce(nation, region);
            foreach (var (unit, count) in data.Rules.Custom.Armies[size.ToString().ToLowerInvariant()]) force.Units[data.Game.Unit(unit)] = count;
            return force;
        }
        var attackers = Army(attacker, from, choice.Attacking ? choice.Yours : choice.Enemy);
        Army(defender, target, choice.Attacking ? choice.Enemy : choice.Yours);

        sim.SupplyShare = choice.Supply switch
        {
            CustomSupply.Poor => data.Rules.Operations.Battle.LeastSupply, CustomSupply.Rich => data.Rules.Operations.Battle.MostSupply, _ => 1,
        };
        state.Nations[attacker].Operation = new OperationStore
        {
            Kind = choice.Kind, Region = from, Target = target, Forces = { attackers.Id }, Goods = new float[data.Game.Goods.Count],
        };
        state.Battle = new BattlePause { Nation = attacker };
        return sim;
    }

    /// <summary>The battle chosen, as a setup: the campaign's own, under another id.</summary>
    public static BattleSetup CustomSetup(CampaignData data, CustomBattle choice)
    {
        var setup = ForCustomBattle(data, choice).BattleSetup();
        setup.Id = CustomId;
        return setup;
    }
}
