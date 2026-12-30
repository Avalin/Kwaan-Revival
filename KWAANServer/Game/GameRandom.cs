namespace KwaanGame;

/// <summary>
/// The random numbers of the game's engine (a "xorshift" generator). Quests are picked from a seed on both sides,
/// so this must give the same numbers as the game does.
/// </summary>
public sealed class GameRandom
{
    private uint m_x, m_y, m_z, m_w;

    public GameRandom(int seed)
    {
        const uint factor = 1812433253;
        m_x = (uint)seed;
        m_y = m_x * factor + 1;
        m_z = m_y * factor + 1;
        m_w = m_z * factor + 1;
    }

    /// <param name="end">Not included.</param>
    public int Range(int start, int end) => end <= start ? start : start + (int)(Next() % (uint)(end - start));

    private uint Next()
    {
        var mixed = m_x ^ (m_x << 11);
        (m_x, m_y, m_z) = (m_y, m_z, m_w);
        return m_w = m_w ^ (m_w >> 19) ^ mixed ^ (mixed >> 8);
    }
}
