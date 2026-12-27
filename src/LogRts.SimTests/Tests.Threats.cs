using LogRts.Campaign;

namespace LogRts.SimTests;

public static partial class Tests
{
    public static void ThreatsGoByWhatWasSeenNextToARegion()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int me = Campaign.Nation("west"), tarn = Campaign.Theater.Region("tarn"), mallow = Campaign.Theater.Region("mallow"), cadmere = Campaign.Theater.Region("cadmere");
        Threat At(int region) => sim.View(me).Threats().First(t => t.Region == region);
        void See(float strength) => sim.State.Nations[me].Seen[mallow] = new Sighting { Turn = 0, Strength = strength };

        See(1);
        Check(At(tarn) is { Level: ThreatLevel.None, Serious: false, Key: true }, "a strong region isn't threatened by a weak neighbor");
        See(100000);
        Check(At(tarn) is { Level: ThreatLevel.Outnumbered, Serious: true } threat && threat.From == mallow, "a key region is, by one much stronger");
        Check(sim.View(me).Threats()[0].Region == tarn, "and comes first");
        Check(sim.View(me).Threats().All(t => t.Region != cadmere), "a region behind the front isn't in the list");
        sim.State.Forces.RemoveAll(f => f.Nation == me && f.Region == tarn);
        See(1);
        Check(At(tarn) is { Level: ThreatLevel.Empty, Own: 0, Serious: true }, "a region without forces is empty, however weak the neighbor");
    }

    public static void ReservesLeaveOutWhatOrdersHaveClaimed()
    {
        var sim = CampaignSim.New(Campaign, 1, "west", "normal");
        int me = Campaign.Nation("west"), tank = Data.Unit("main_battle_tank"), truck = Data.Unit("cargo_truck");
        Array.Clear(sim.State.Nations[me].Pool);
        sim.State.Nations[me].Pool[tank] = 5;
        sim.State.Nations[me].Pool[truck] = 3;
        Check(sim.View(me) is { Reserves: 8, ArmedReserves: 5 }, "everything at home is in reserve");
        var units = new int[Data.Units.Count];
        units[tank] = 2;
        Check(sim.Give(me, new FormForce { Region = Campaign.Theater.Region("tarn"), Units = units }) == null, "a force can be formed");
        Check(sim.View(me) is { Reserves: 6, ArmedReserves: 3 }, "what an order takes isn't any more");
    }
}
