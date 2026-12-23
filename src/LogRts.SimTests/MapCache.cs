using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using LogRts.Sim;

namespace LogRts.SimTests;

// Each map the tests ask for is generated once: hundreds of them start battles on the same few, and making one takes a tenth
// of a second. Program.cs has BattleSim use this for the tests only; duel, campaigns and bench generate their own.
public static partial class Tests
{
    // By the whole of the region, so that nothing the generator comes to read is left out.
    static readonly ConcurrentDictionary<(GameData, string), Lazy<MapState>> Maps = new();

    /// <summary>A region's map as kept, for tests that only read it.</summary>
    static MapState ReadOnlyMap(RegionSpec region, GameData data) => Maps.GetOrAdd((data, JsonSerializer.Serialize(region)), _ => new(() =>
    {
        if (region.RoadLevel == null && region.RailLevel == null) return MapGenerator.Generate(region, data);
        // The ground is the same at all levels, and takes most of the time. ChangingLevelsNeverMovesTheGround checks that this is
        // what the generator makes.
        var map = MapOfItsOwn(AtLevels(region, null, null), data);
        MapGenerator.Develop(map, region);
        return map;
    })).Value;

    /// <summary>A region's map for a battle to change as it likes.</summary>
    internal static MapState MapOfItsOwn(RegionSpec region, GameData data) => (MapState)Copy(ReadOnlyMap(region, data));

    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly MethodInfo Shallow = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>A copy that shares nothing that can be changed. It goes over whatever fields there are, and refuses a kind
    /// it doesn't know, so that one added later can't be shared by oversight.</summary>
    static object Copy(object from)
    {
        var to = Shallow.Invoke(from, null)!;
        foreach (var field in from.GetType().GetFields(Fields))
            switch (field.GetValue(to))
            {
                case null or string or ValueType: break;
                case Array array when array.GetType().GetElementType()!.IsValueType: field.SetValue(to, array.Clone()); break;
                case HashSet<int> set: field.SetValue(to, new HashSet<int>(set)); break;
                case IList list:
                    var copy = (IList)Activator.CreateInstance(list.GetType())!;
                    foreach (var item in list) copy.Add(item is ValueType ? item : Copy(item!));
                    field.SetValue(to, copy);
                    break;
                default: throw new NotSupportedException($"The map cache can't copy {from.GetType().Name}.{field.Name}");
            }
        return to;
    }
}
