namespace LogRts.Campaign;

// What a nation can tell of the battle the turn has stopped for.
public sealed partial class NationView
{
    bool IsAttacker => _sim.State.Battle?.Nation == Nation;

    /// <summary>What its side is supplied with in the battle.</summary>
    public BattleSupply OwnSupply() => _sim.SupplyOfBattle(IsAttacker);

    /// <summary>The most the enemy's roads, rail and ports could bring him, going by the map: his stocks are his secret.</summary>
    public BattleSupply EnemySupply() => _sim.SupplyAsKnown(!IsAttacker);

    /// <summary>Its technologies that count in a battle; those that only change the strategic layer aren't among them.</summary>
    public IEnumerable<int> BattleTechs() => Own.Techs.Where(InBattle);

    /// <summary>What everyone knows of another nation's technologies: those it has had from the start. Not what it has researched.</summary>
    public IEnumerable<int> KnownTechs(int other) => Data.Nations[other].Def.Traits.Select(id => Data.Game.Techs.FindIndex(t => t.Id == id)).Where(InBattle);

    bool InBattle(int tech) => Data.Game.Techs[tech].Modifiers.Any(m => !m.Target.StartsWith("campaign:"))
        || Data.Game.Techs[tech].Unlocks is { } unlocks && unlocks.Units.Count + unlocks.Buildings.Count > 0;
}
