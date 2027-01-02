using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>The patches of ground, cave and water where creatures live, and the dirt on them.</summary>
internal sealed class Zones(World world)
{
    // A zone is a thin box on the ground. Players and creatures stand a little above it.
    private const float Below = 20;
    private const float Above = 35;

    // Guess: what falls further than this lands somewhere else.
    private const float DeepestFall = 700;

    /// <summary>From 0 to 6. Everything about dirt depends on this.</summary>
    internal int LevelOf(Zone zone) =>
        Math.Min(world.Save.Dirt.GetValueOrDefault(zone.Id) / World.Settings.PollutionPerLevel, World.Settings.MaximumPollution);

    /// <summary>The zone that someone stands in.</summary>
    internal Zone? At(Vector3 position) => World.Settings.Zones.All.FirstOrDefault(zone =>
        IsWithinWidth(zone, position) && position.Y >= zone.Y - Below && position.Y <= zone.Y + Above);

    /// <summary>The zone where something dropped here comes to rest, or the nearest one. Only exact for what falls straight down.</summary>
    internal Zone Under(Vector3 position)
    {
        var below = World.Settings.Zones.All
            .Where(zone => IsWithinWidth(zone, position) && position.Y >= zone.Y - Below && position.Y <= zone.Y + DeepestFall)
            .MaxBy(zone => zone.Y);
        return below ?? World.Settings.Zones.All.MinBy(zone => Vector2.Distance(zone.Centre, new Vector2(position.X, position.Y)))!;
    }

    /// <summary>Adds dirt, or takes some away.</summary>
    internal void Add(Zone zone, int amount)
    {
        var before = LevelOf(zone);
        var most = World.Settings.PollutionPerLevel * World.Settings.MaximumPollution;
        world.Save.Dirt[zone.Id] = Math.Clamp(world.Save.Dirt.GetValueOrDefault(zone.Id) + amount, 0, most);
        if (LevelOf(zone) != before)
            world.CallEveryone(GameManager.Number, "SynchronizeInteractiveZone", message => Write(message, zone));
    }

    /// <summary>
    /// The nest of a Triffid has opened, which the game decides on its own once there is enough dirt. Every player's game tells us.
    /// </summary>
    internal void OpenNest(int number)
    {
        const int levelThatOpens = 4;

        if (World.Settings.Zones.Find(number) is not { } zone || LevelOf(zone) < levelThatOpens)
            return;
        Add(zone, -World.Settings.PollutionPerLevel * World.Settings.MaximumPollution);
        world.Log($"A Triffid came out of its nest in zone {number}");
        world.Creatures.Spawn(World.Settings.Creatures[CreatureKind.Triffid], zone, zone.Middle(), string.Empty);
    }

    internal void Greet(Player player)
    {
        foreach (var zone in World.Settings.Zones.All.Where(zone => LevelOf(zone) > 0))
            world.Call(player, GameManager.Number, "SynchronizeInteractiveZone", message => Write(message, zone));
    }

    private static bool IsWithinWidth(Zone zone, Vector3 position) => position.X >= zone.X && position.X <= zone.X + zone.Width;

    /// <summary>The game draws the dirt upwards from this place, so it has to be the ground itself: the bottom of the zone.</summary>
    private void Write(MessageWriter writer, Zone zone) =>
        writer.Int32(zone.Id).Int32(LevelOf(zone)).Position(zone.Middle() with { Y = zone.Y });
}

internal static class ZoneExtensions
{
    /// <summary>The middle of the ground.</summary>
    internal static Vector3 Middle(this Zone zone) => new(zone.Centre, 0);

    /// <summary>Somewhere on the ground.</summary>
    internal static Vector3 RandomPlace(this Zone zone, Random random) => new(random.Between(zone.X, zone.X + zone.Width), zone.Centre.Y, 0);
}
