using KwaanNetwork;

namespace KwaanWorld;

/// <summary>
/// Tells the owner of the server about a player's bad connection. Players only see that others jump, or that doors answer late, and
/// cannot tell whether that is because of the server.
/// </summary>
/// <param name="now">When the player has come into the world.</param>
internal sealed class LineReport(Connection connection, long now)
{
    // In milliseconds. The game answers late while it makes its copies of everything in the world, which says nothing about the line.
    private const int SettleTime = 15_000;
    private const int Interval = 60_000;

    // In each interval. About one in a hundred while someone walks all the time.
    private const int MostLate = 5;

    // In milliseconds.
    private const int LongPing = 250;

    private Traffic? m_start;
    private Traffic m_before;
    private long m_next = now + SettleTime;

    /// <summary>Everything since the start, or null if the player was not here for long enough.</summary>
    internal string? Summary => m_start is { } start ? Describe(connection.Traffic - start) : null;

    /// <summary>Call this often. Once a minute, it returns what was wrong in that minute, or null if it was good enough.</summary>
    internal string? FindTrouble(long now)
    {
        if (now < m_next)
            return null;
        m_next = now + Interval;
        var minute = connection.Traffic - m_before;
        m_before = connection.Traffic;
        if (m_start == null)
        {
            m_start = m_before;
            return null;
        }
        return minute.Repeated >= MostLate || minute.Missed >= MostLate || connection.Ping >= LongPing ? Describe(minute) : null;
    }

    private string Describe(Traffic traffic) =>
        $"ping {(connection.Ping is { } ping ? $"{ping} ms" : "unknown")}. Late or lost on the way to this player: {traffic.Repeated} of {traffic.Sent} messages. "
        + $"On the way here: {traffic.Missed} of {traffic.Received}";
}
