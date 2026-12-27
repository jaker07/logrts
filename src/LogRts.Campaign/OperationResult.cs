namespace LogRts.Campaign;

/// <summary>
/// What a fight leaves behind (CAMPAIGN.md, section 9), whether it was worked out or played: <see cref="CampaignSim"/> turns a
/// <see cref="LogRts.Sim.BattleResult"/> into one of these and applies both the same way.
/// </summary>
public sealed class OperationResult
{
    public OperationKind Kind { get; set; }
    /// <summary>One of the turn's smaller fights, not an operation anyone planned.</summary>
    public bool Minor { get; set; }
    public int From { get; set; }
    public int Target { get; set; }
    /// <summary>For the side that attacked.</summary>
    public FightOutcome Outcome { get; set; }
    /// <summary>The player fought it as a battle.</summary>
    public bool Played { get; set; }
    /// <summary>The attacker takes the region.</summary>
    public bool Captured { get; set; }
    /// <summary>Who held the region before; -1 where it isn't known.</summary>
    public int Holder { get; set; } = -1;
    /// <summary>Nobody was there to defend it, and no help arrived.</summary>
    public bool Undefended { get; set; }
    /// <summary>The defender let the region, or the raiders, go without a fight.</summary>
    public bool GivenUp { get; set; }
    public SideResult Attacker { get; set; } = new();
    /// <summary>One for each nation with forces there, or whose help arrived.</summary>
    public List<SideResult> Defenders { get; set; } = new();
    /// <summary>What the attacker brought and didn't use, by good. It stays where it was gathered.</summary>
    public float[] LeftoverGoods { get; set; } = Array.Empty<float>();
    /// <summary>Damage done to facilities, by building, and to roads, rail and port: added to what there was. Below 0 for a
    /// facility that was repaired in a battle.</summary>
    public float[] Damage { get; set; } = Array.Empty<float>();
    public float TransportDamage { get; set; }
    /// <summary>What a played battle wrecked on its map: the facilities' buildings by building, the map's bridges, the bunkers,
    /// and the levels of fortification that went with them. All empty when the fight was worked out.</summary>
    public int[] BuildingsDestroyed { get; set; } = Array.Empty<int>();
    public int BridgesDestroyed { get; set; }
    public int BunkersDestroyed { get; set; }
    public int FortificationLost { get; set; }
    /// <summary>The damage done to the region's research laboratory, 0 to 1.</summary>
    public float LabDamage { get; set; }
    /// <summary>The share of the goods in the region that was destroyed.</summary>
    public float StockLost { get; set; }
    /// <summary>The enemy's vehicles the victor can use again, by unit.</summary>
    public int[] VehiclesCaptured { get; set; } = Array.Empty<int>();
}

/// <summary>One nation's part in a fight.</summary>
public sealed class SideResult
{
    public int Nation { get; set; }
    /// <summary>The forces that were in it from the start, by id.</summary>
    public List<int> Forces { get; set; } = new();
    /// <summary>Those that came to help, and their part of the losses and wounds below; empty when none did.</summary>
    public List<int> Help { get; set; } = new();
    public int[] HelpLost { get; set; } = Array.Empty<int>();
    public float[] HelpWounds { get; set; } = Array.Empty<float>();
    /// <summary>Destroyed, by unit.</summary>
    public int[] UnitsLost { get; set; } = Array.Empty<int>();
    /// <summary>Health the survivors lost, by unit: two at half health make one.</summary>
    public float[] Wounds { get; set; } = Array.Empty<float>();
    /// <summary>People lost.</summary>
    public float Casualties { get; set; }
    /// <summary>By good.</summary>
    public float[] GoodsUsed { get; set; } = Array.Empty<float>();
}
