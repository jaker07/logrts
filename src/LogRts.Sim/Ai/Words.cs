using System.Numerics;

namespace LogRts.Sim.Ai;

/// <summary>Plain words for the result screen's account of what the enemy did: as the side it fought would say it.</summary>
public static class Words
{
    /// <summary>What it was after, as the other side owns it: "their depot" and "a remote iron mine" become "your depot" and "your remote iron mine".</summary>
    public static string Yours(string what)
    {
        if (what == "trucks seen there") return "your convoys";
        foreach (string lead in new[] { "their ", "a ", "an " })
            if (what.StartsWith(lead)) return "your " + what[lead.Length..];
        return what.StartsWith("your ") ? what : "your " + what;
    }

    static readonly string[] Points = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

    /// <summary>The way from one place to another, as a compass point; north is up the map, toward lower Z.</summary>
    public static string Compass(Vector2 from, Vector2 to)
    {
        var d = to - from;
        float angle = MathF.Atan2(d.X, -d.Y) * 180 / MathF.PI;
        return Points[((int)MathF.Round((angle + 360) % 360 / 45)) % 8];
    }

    /// <summary>"your north depot": what it was, with where it lay from the other side's headquarters unless that is
    /// close by. The headquarters itself needs no direction.</summary>
    public static string Place(string what, Vector2 at, Vector2 theirHome, float near = 250)
    {
        string yours = Yours(what);
        if (what.Contains("headquarters") || Vector2.Distance(at, theirHome) < near) return yours;
        string[] words = yours.Split(' ', 2);
        return words.Length == 2 ? $"{words[0]} {Compass(theirHome, at)} {words[1]}" : yours;
    }

    /// <summary>"Destroyed" with a capital, for the start of a line.</summary>
    public static string Up(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
