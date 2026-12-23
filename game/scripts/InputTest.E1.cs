using System.Linq;
using System.Threading.Tasks;
using LogRts.Sim;

namespace LogRts.Game;

/// <summary>Phase 5, E1: the places the electronic warfare vehicles have in a company.</summary>
public sealed partial class InputTest
{
    /// <summary>Run with company 1's panel open.</summary>
    async Task WarfareSlots(System.Numerics.Vector2 middle)
    {
        int jammer = Sim.Data.Unit("jammer_vehicle"), signals = Sim.Data.Unit("signals_vehicle");
        Check(Named($"Slot{jammer}_0") == null && Named($"Slot{signals}_0") == null, "no places for vehicles the player has none of");
        int one = Beside(jammer, middle + new System.Numerics.Vector2(-16, 60)), two = Beside(signals, middle + new System.Numerics.Vector2(16, 60));
        await Frames(20);
        await ClickNamed($"Slot{jammer}_0");
        await ClickNamed($"Slot{signals}_0");
        await Frames(15);
        var members = Sim.CompanyMembers(1, Owners.Player);
        Check(members.Contains(one) && members.Contains(two) && Named($"Slot{jammer}_1") == null && Named($"Slot{signals}_1") != null,
            "a company takes one jammer and two signals-detection vehicles by their cards");
        await Snap("company_warfare");
    }
}
