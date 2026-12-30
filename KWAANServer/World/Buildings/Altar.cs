using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Players who dance here make maana, until the altar is empty. It fills up again at night.</summary>
internal sealed class Altar(World world, ConstructionKind kind, BuildProgress progress) : Construction(world, kind, progress)
{
    // Players measured this.
    private const int MostMaana = 50;

    // Guesses between what players measured and what recordings show. A third dancer made no difference.
    private const int IntervalAlone = 5_000;
    private const int IntervalTogether = 4_000;

    // The game has this many effects.
    private const int StrongestEffect = 5;

    private int m_maana = MostMaana;
    private int m_dancers;
    private long m_nextMaana;

    internal override void Tick()
    {
        if (!IsBuilt)
            return;
        var dancers = World.Players.Count(player => player.Body.DancesAt(Position));
        if (dancers != m_dancers)
        {
            if (m_dancers == 0)
                m_nextMaana = World.Now + IntervalAlone;
            m_dancers = dancers;
            CallEveryone("SynchronizeState", WriteState);
        }
        if (dancers == 0 || m_maana == 0 || World.Maana.IsFull || World.Now < m_nextMaana)
            return;
        m_nextMaana = World.Now + (dancers == 1 ? IntervalAlone : IntervalTogether);
        m_maana--;
        World.Maana.Add(1);
        CallEveryone("AddMana");
        CallEveryone("SynchronizeState", WriteState);
    }

    internal override void StartPhase()
    {
        if (World.Calendar.Phase != Calendar.Night || m_maana == MostMaana)
            return;
        m_maana = MostMaana;
        if (IsBuilt)
            CallEveryone("SynchronizeState", WriteState);
    }

    protected override void Use(Player player, string name, MessageReader values)
    {
        if (name == "InitializeClient")
            Call(player, "SynchronizeState", WriteState);
        else
            base.Use(player, name, values);
    }

    private void WriteState(MessageWriter writer) =>
        writer.Int32(m_maana).Int32(MostMaana).Int32(m_dancers).Int32(Math.Min(m_dancers, StrongestEffect));
}
