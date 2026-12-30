using KwaanLobby;
using KwaanWorld;

namespace KwaanServer;

internal static class WorldDescriptions
{
    /// <summary>What players see about a world before they go there.</summary>
    internal static WorldDescription Describe(this WorldServer world, string name)
    {
        var summary = world.Summary;
        return new WorldDescription(
            name, summary.Players, summary.TimeZone, summary.Taaz, summary.Health, summary.Height, summary.RitualStep, summary.Text);
    }
}
