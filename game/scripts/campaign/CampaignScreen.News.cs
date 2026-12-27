using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// What happened while the turn went on, told one thing after the other before the next battle or the turn report.
public partial class CampaignScreen
{
    Sheet _news = null!;

    void BuildNews() => _news = new Sheet(this, "NewsWindow", 560, NewsContent);

    /// <summary>Something the player has to know at once: his own operations and regions. A battle he led himself is only told again if a region was lost in it.</summary>
    bool Matters(TurnNews n)
    {
        if (LostRegion(n)) return true;
        if (n.Played || (n.Attacker != Me && n.Defender != Me)) return false;
        return !n.Minor || n.Kind == NewsKind.Taken;
    }

    bool LostRegion(TurnNews n) => n.Defender == Me && (n.Kind is NewsKind.Taken or NewsKind.GivenUp);

    /// <summary>What hasn't been told yet, in the order it happened.</summary>
    TurnNews? Untold()
    {
        var all = Sim.State.News;
        while (Sim.State.NewsTold < all.Count && !Matters(all[Sim.State.NewsTold])) Sim.State.NewsTold++;
        return Sim.State.NewsTold < all.Count ? all[Sim.State.NewsTold] : null;
    }

    /// <summary>The headline, what it means, and whether it is good for the player.</summary>
    (string Head, string Text, bool Good) Words(TurnNews n)
    {
        string where = NameOf(n.Region);
        bool ours = n.Attacker == Me, key = Data.Theater.Regions[n.Region].Def.Key;
        string counts = key ? $" It is a key region: you hold {V.KeyRegions} now." : "";
        return n.Kind switch
        {
            NewsKind.Taken when ours => ($"You took {where}", (n.Undefended ? "Nobody defended it, so there was no battle." : n.Minor ? "Your forces broke through in a skirmish." : "Your attack succeeded.") + counts, true),
            NewsKind.GivenUp when ours => ($"You took {where}", "The enemy fell back without a fight." + counts, true),
            NewsKind.Taken => ($"You lost {where}", (n.Undefended ? "The enemy moved in. Nobody defended it." : n.Minor ? "The enemy broke through in a skirmish." : "The enemy attacked and won.") + counts, false),
            NewsKind.GivenUp => ($"You gave up {where}", "The enemy holds it now." + counts, false),
            NewsKind.Held when ours => ($"Your attack on {where} was beaten off", $"{where} stays with the enemy{(n.Helped ? ", who brought in help from outside" : "")}.", false),
            NewsKind.Held => ($"You held {where}", "The enemy's attack was beaten off.", true),
            NewsKind.RaidThrough when ours => ($"Your raid on {where} got through", "Industry and roads there are damaged.", true),
            NewsKind.RaidThrough => ($"The enemy raided {where}", "Industry and roads there are damaged. The region is still yours.", false),
            NewsKind.RaidBeaten when ours => ($"Your raid on {where} was beaten off", "Nothing there was damaged.", false),
            NewsKind.RaidBeaten => ($"You beat off a raid on {where}", "Nothing there was damaged.", true),
            _ => (ours ? $"Your {(n.Raid ? "raid" : "attack")} on {where} was called off" : $"The enemy's {(n.Raid ? "raid" : "attack")} on {where} was called off", "It could no longer be carried out.", !ours),
        };
    }

    void NewsContent(VBoxContainer into)
    {
        if (Untold() is not { } news) return;
        var (head, text, good) = Words(news);
        bool lost = LostRegion(news);
        var color = lost ? Ui.Alarm : good ? Ui.Health : Ui.Warn;
        Banner(into, lost ? "alert" : good ? "flag" : "attack_move", "What happened this turn", head, color, "NewsTitle");
        var body = Ui.Text(text, 17);
        body.Name = "NewsText";
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.CustomMinimumSize = new Vector2(560, 0);
        into.AddChild(body);
        var bottom = Ui.Spaced(new HBoxContainer(), 12);
        bottom.Alignment = BoxContainer.AlignmentMode.End;
        into.AddChild(bottom);
        var on = Act("NewsNext", "Continue", "arrow", TellOn, "Go on with the turn (Enter)");
        Main(on, 44, 18);
        on.CustomMinimumSize = new Vector2(180, 44);
        bottom.AddChild(on);
    }

    /// <summary>On to the next thing that happened, or to where the turn has got to.</summary>
    void TellOn()
    {
        Sim.State.NewsTold++;
        ShowTurn();
    }

    /// <summary>A colored band at the head of a window that says what kind of moment this is. Gives back the row of its first line.</summary>
    static HBoxContainer Banner(VBoxContainer into, string icon, string kind, string title, Color color, string name)
    {
        var band = new PanelContainer();
        band.AddThemeStyleboxOverride("panel", Ui.Box(color with { A = 0.22f }, 14, 10, color, Side.Left));
        into.AddChild(band);
        var column = Ui.Spaced(new VBoxContainer(), 2);
        band.AddChild(column);
        var head = Ui.Spaced(new HBoxContainer(), 10);
        column.AddChild(head);
        var what = Ui.Text(kind, 15, color);
        what.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(what);
        var line = Line(icon, title, Colors.White, 0, 26);
        line.Name = name;
        column.AddChild(line);
        return head;
    }
}
