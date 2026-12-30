using KwaanGame;

namespace KwaanList;

/// <summary>
/// Knows in which world every character is. A character is only in one world at a time, and a world can only bring back
/// what it borrowed last. So nobody can have something twice by leaving one world and entering another.
/// </summary>
public sealed class Loans(SaveFolder folder)
{
    private const string FileName = "loans";

    /// <summary>By account. It stays here after the end, because a world whose connection broke may bring the character back later.</summary>
    private readonly Dictionary<string, Loan> m_loans = folder.Load<Dictionary<string, Loan>>(FileName) ?? [];

    /// <summary>The accounts whose characters are in a world right now.</summary>
    private readonly HashSet<string> m_away = [];

    public bool IsAway(string account) => m_away.Contains(account);

    /// <summary>The world where this character is or was last, or null if it was in none yet.</summary>
    internal string? LastWorld(string account) => m_loans.GetValueOrDefault(account)?.World;

    internal IEnumerable<string> AwayIn(string world) => m_away.Where(account => m_loans[account].World == world);

    /// <returns>The number of this loan.</returns>
    /// <exception cref="IOException">It could not be written, so the character has to stay.</exception>
    /// <exception cref="UnauthorizedAccessException">Something does not let us write there.</exception>
    internal long Begin(string account, string world)
    {
        // The time makes it higher than every number before, even if the file got lost.
        var number = Math.Max(DateTime.UtcNow.Ticks, (m_loans.GetValueOrDefault(account)?.Number ?? 0) + 1);
        m_loans[account] = new Loan(number, world);
        folder.Save(FileName, m_loans);
        m_away.Add(account);
        return number;
    }

    /// <summary>Whether this world is the last one that borrowed the character, and this was the time.</summary>
    internal bool IsLast(string account, string world, long number) => m_loans.GetValueOrDefault(account) == new Loan(number, world);

    internal void End(string account) => m_away.Remove(account);

    private sealed record Loan(long Number, string World);
}
