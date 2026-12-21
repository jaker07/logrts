using LogRts.Campaign;
using LogRts.Sim;

namespace LogRts.SimTests;

public static partial class Tests
{
    static string DataFile(string file) => File.ReadAllText(Path.Combine(DataDir, file));

    public static void CampaignDataLoadsAndRefusesUnknownIds()
    {
        var data = CampaignData.Load(DataFile, Data);
        Check(data.Nations.Where(n => n.Def.Major).Select(n => n.Def.Id).SequenceEqual(new[] { "west", "east" }), "the two sides are west and east");
        Check(data.Nations.Where(n => !n.Def.Major).Select(n => n.Def.Id).SequenceEqual(new[] { "local_a", "local_b", "local_c" }), "there are three local nations");
        int west = data.Nation("west"), east = data.Nation("east"), local = data.Nation("local_a");
        Check(data.Relations[east, west] < 0 && data.Relations[local, west] == data.Relations[west, local] && data.Relations[local, west] != 0, "relations go both ways");
        Check(data.Nations[west].Facilities[Data.Building("refinery")] > 0 && data.Nations[west].Goods[Data.Good("fuel")] > 0, "the home economy wasn't read");
        Check(data.Rules.TurnDays == 14, "a turn is two weeks");

        void Refused(string file, string from, string to, params string[] expected)
        {
            string text = DataFile(file);
            Check(text.Contains(from), $"{file} has no {from}");
            try { CampaignData.Load(f => f == file ? text.Replace(from, to) : DataFile(f), Data); }
            catch (InvalidDataException e) { Check(expected.Prepend(file).All(e.Message.Contains), $"unclear error: {e.Message}"); return; }
            Check(false, $"accepted {to}");
        }
        const string nations = "campaign/nations.json", rules = "campaign/rules.json";
        Refused(nations, "\"fuel\":", "\"fule\":", "west", "fule");
        Refused(nations, "\"oil_well\"", "\"oil_wall\"", "west", "oil_wall");
        Refused(nations, "\"crude_oil\":", "\"crude_gold\":", "west", "crude_gold");
        Refused(nations, "\"local_c\": 0", "\"local_z\": 0", "west", "local_z");
        Refused(nations, "\"traits\": []", "\"traits\": [\"warp_drive\"]", "west", "warp_drive");
        Refused(nations, "\"iron_mine\": 2", "\"iron_mine\": 3", "west", "iron_mine", "iron_ore");
        Refused(nations, "\"refinery\": 2", "\"refinery\": 0", "west", "refinery");
        Refused(nations, "\"refinery\": 2", "\"depot\": 2", "west", "depot");
        Refused(nations, "\"fuel\": 3000", "\"fuel\": -1", "west", "fuel");
        Refused(nations, "\"east\": -100", "\"east\": -300", "west", "east");
        Refused(nations, "\"local_a\": -10", "\"west\": -50, \"local_a\": -10", "east", "west");
        Refused(nations, "\"id\": \"local_b\"", "\"id\": \"local_a\"", "local_a");
        Refused(rules, "\"turnDays\": 14", "\"turnDays\": 0", "turnDays");
        Refused(rules, "\"turnDays\"", "\"turnDay\"", "turnDay");
    }

    public static void TheBattleKnowsNothingOfTheCampaign()
    {
        var references = typeof(BattleSim).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Check(!references.Contains(typeof(CampaignData).Assembly.GetName().Name), "LogRts.Sim refers to the campaign");
    }
}
