using System.Numerics;
using KwaanGame;

namespace KwaanWorld;

/// <summary>A player meditates next to one of the stacks of stones and slowly gets calm.</summary>
internal sealed class Meditation
{
    // Guess: how near a player must sit.
    private const float Reach = 40;

    // The wiki and recordings: four pictures of 15 seconds each, then a point, sometimes two.
    private const int States = 4;
    private const double ChanceOfTwo = 0.1;

    private readonly World m_world;
    private readonly PlayerObject m_body;
    private readonly MeditationSpot m_spot;

    private int m_state = 1;
    private long m_nextState;

    private Meditation(World world, PlayerObject body, MeditationSpot spot)
    {
        m_world = world;
        m_body = body;
        m_spot = spot;
        spot.Join();
        ShowState();
    }

    /// <summary>Returns null if there is no spot nearby.</summary>
    internal static Meditation? TryStart(World world, PlayerObject body)
    {
        var spot = world.Objects.OfType<MeditationSpot>().Where(spot => Distance(spot, body) <= Reach).MinBy(spot => Distance(spot, body));
        return spot == null ? null : new Meditation(world, body, spot);
    }

    internal void Tick()
    {
        if (m_world.Now < m_nextState)
            return;
        m_state++;
        if (m_state > States)
        {
            m_state = 1;
            m_body.ChangeCalm(m_world.Random.Chance(ChanceOfTwo) ? 2 : 1);
        }
        ShowState();
    }

    internal void End() => m_spot.Leave();

    private static float Distance(WorldObject one, WorldObject other) =>
        Vector2.Distance(new Vector2(one.Position.X, one.Position.Y), new Vector2(other.Position.X, other.Position.Y));

    private void ShowState()
    {
        m_nextState = m_world.Now + World.Settings.MeditationTime * 1000;
        m_body.ShowMeditation(m_state);
    }
}
