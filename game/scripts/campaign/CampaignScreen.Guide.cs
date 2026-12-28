using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LogRts.Campaign;

namespace LogRts.Game;

// The window that explains the war.
public partial class CampaignScreen
{
    Sheet _guide = null!;

    void BuildGuide() => _guide = new Sheet(this, "GuideWindow", 640, GuideContent);

    // ---- How it is played ----

    void GuideContent(VBoxContainer into)
    {
        Title(into, "help", "How the war is played", _guide);
        var victory = Sim.Victory;
        void Part(string icon, string heading, string text)
        {
            var row = Ui.Spaced(new HBoxContainer(), 14);
            into.AddChild(row);
            var picture = Ui.Picture(icon, 26, Ui.Accent);
            picture.CustomMinimumSize = new Vector2(56, 0);
            row.AddChild(picture);
            var column = Ui.Spaced(new VBoxContainer(), 1);
            row.AddChild(column);
            column.AddChild(Ui.Text(heading, 17));
            var label = Ui.Text(text, 15, Ui.Dim);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(560, 0);
            column.AddChild(label);
        }
        Part("map_key", "The goal", $"Hold {victory.Keys} of the regions marked with a star for {victory.Turns} turns in a row. You lose if the enemy does it first, or if your war support falls to 0. After turn {victory.LastTurn} an armistice gives the war to whoever holds more of them.");
        Part("attack_move", "Battles", "Right-click an enemy region next to your forces to attack it. When you end the turn, the battle opens and you fight it in real time. You can leave any battle to the computer.");
        Part("alert", "When the enemy attacks", $"The turn stops for every attack on your land. You can send help from your reserves and from the regions next to it, which arrives {Data.Rules.Operations.Help.Minutes:0} minutes into the battle, or fall back and give the region up. The enemy can send help too when you attack.");
        Part("unit_main_battle_tank", "Forces", "The forces you send are the ones you command in the battle. New vehicles go into your reserves at home. They do nothing until you send them to a region, with New force or Reinforce.");
        Part("mode_economy", "Economy", "Battles burn fuel and ammunition, and plants need steel and electronics. Buy what runs short at the market, and build up your industry. What can be dug is marked under a region's name: 1/3 is a mine of level 1 on a deposit of size 3, and a green plus is where you can build or raise a mine.");
        Part("rail", "Supply", "Regions joined to home by rail share one stock with it, at once and without limit. All others get goods by road or sea, a turn ahead, as much as the road carries. Lay rail to join a region. If a battle brings down all its bridges, it is off the grid until you rebuild them. In Supplies you see what runs short and set who gets it first.");
        Part("clock", "Turns", "A turn is two weeks. Your orders are carried out when you end it; until then you can take them back. This turn, at the lower right, lists what is still open. What happens is told step by step, and the turn report sums it up.");
    }
}
