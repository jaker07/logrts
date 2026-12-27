using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
    public static void ProductionFiguresAreWhatTheTurnThenMakes()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int me = Campaign.Nation("west"), home = CampaignSim.Home, tank = Data.Unit("main_battle_tank");
        var nation = sim.State.Nations[me];
        int Made(CampaignSim after, int unit) => (int)after.State.Reports.Where(r => r.Kind == ReportKind.Built && r.Nation == me && r.Region == home && r.Item == unit).Sum(r => r.Amount);
        void Agrees(string what)
        {
            var rows = sim.View(me).Production(home);
            var played = CampaignSave.Read(CampaignSave.Write(sim), Campaign);
            played.EndTurn();
            foreach (var row in rows)
            {
                Check(row.Made == Made(played, row.Unit), $"{what}: {Data.Units[row.Unit].Id} shows {row.Made}, the turn made {Made(played, row.Unit)}");
                float left = played.State.Lines.FirstOrDefault(l => l.Nation == me && l.Place == home && l.Unit == row.Unit)?.Progress ?? 0;
                Check(Math.Abs(row.Toward - left) < 0.01f, $"{what}: {Data.Units[row.Unit].Id} shows {row.Toward:0.00} toward the next, the turn left {left:0.00}");
            }
        }

        var start = sim.View(me).Production(home);
        Check(start.Any(r => r.Unit == tank && r.Share > 0), "home makes tanks");
        Check(start.GroupBy(r => r.Plant).All(g => g.Sum(r => r.Share) is 0 or > 0.999f and < 1.001f), "shares are of each plant's time");
        Agrees("at the start");
        float steel = nation.Goods[Data.Good("steel")];
        nation.Goods[Data.Good("steel")] = 0;
        sim.State.Nations[me].Facilities[Data.Building("steel_mill")] = 0;
        Check(sim.View(me).Production(home).Single(r => r.Unit == tank).Holds.Any(h => h.Kind == HoldKind.Goods && h.Good == Data.Good("steel")), "no steel holds tanks up");
        Agrees("without steel");
        nation.Goods[Data.Good("steel")] = steel;
        nation.Manpower = -100000;
        Check(sim.View(me).Production(home).Single(r => r.Unit == tank).Holds.Any(h => h.Kind == HoldKind.Crews), "and so do missing crews");
        Agrees("without crews");
        Check(sim.State.Orders.Count == 0 && sim.State.Turn == 0, "looking ahead changes nothing");
    }
}
