using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>A wall of rock at the end of a cave. A Mole breaks it, bit by bit.</summary>
internal sealed class Block : WorldObject
{
    // The game has pictures for these.
    private const int Whole = 3;
    private const int Open = 0;

    // Guess: how many phases it stays open.
    private const int PhasesOpen = 6;

    private int m_state = Whole;
    private int m_closesAt;

    private Block(World world, Zone zone) : base(world, ObjectNames.Block, PositionIn(zone))
    {
        Zone = zone;
    }

    internal Zone Zone { get; }

    internal static void AddAll(World world)
    {
        foreach (var zone in World.Settings.Zones.All.Where(zone => zone.Block != BlockKind.None))
            world.Add(new Block(world, zone));
    }

    public override void Receive(Player player, string name, MessageReader values)
    {
        if (name == "InitializeClient")
            Call(player, "UpdateState", message => message.Int32(m_state));
        else
            World.LogUnknown(this, name);
    }

    internal void Hit()
    {
        if (m_state == Open)
            return;
        m_state--;
        m_closesAt = World.Save.PhasesSinceStart + PhasesOpen;
        CallEveryone("UpdateState", message => message.Int32(m_state));
    }

    internal override void StartPhase()
    {
        if (m_state == Whole || World.Save.PhasesSinceStart < m_closesAt)
            return;
        m_state = Whole;
        CallEveryone("UpdateState", message => message.Int32(m_state));
    }

    // Guess: the settings only say on which side of the zone it is.
    private static Vector3 PositionIn(Zone zone) =>
        new(zone.Block == BlockKind.BreakableLeft ? zone.X : zone.X + zone.Width, zone.Centre.Y, 0);
}
