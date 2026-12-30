using System.Net;

namespace KwaanGame;

/// <summary>
/// Decides who may come in. The owner of the server only deals with the names of Dwaals. The game also sends the player's Steam number,
/// without any proof. It decides which Dwaal belongs to whom, so nobody gets someone else's just by typing the same name.
/// </summary>
/// <param name="takesNewPlayers">Whether Dwaals that are not on the list may join too.</param>
/// <param name="now">The clock, so that checks can move it.</param>
public sealed class Doorkeeper(PlayerList players, bool takesNewPlayers, Action<string> log, Func<DateTime>? now = null)
{
    private const int MaxMistakes = 5;
    private const int MaxRemembered = 1000;

    private static readonly TimeSpan s_blockTime = TimeSpan.FromMinutes(10);

    private readonly Func<DateTime> m_now = now ?? (() => DateTime.UtcNow);
    private readonly Dictionary<IPAddress, Mistakes> m_mistakes = [];

    /// <summary>Whether nobody from this address can come in for now, after too many mistakes.</summary>
    public bool IsClosedFor(IPAddress address) =>
        m_mistakes.TryGetValue(address, out var mistakes) && mistakes.Count >= MaxMistakes && !IsOver(mistakes);

    /// <summary>Whether someone may come in. Without a Dwaal, that only leads to the place where they can make one.</summary>
    /// <param name="id">The Steam number.</param>
    /// <param name="name">The Dwaal that belongs to it, or null if there is none yet.</param>
    public bool Admits(string id, string? name, IPAddress address)
    {
        if (IsClosedFor(address))
            return false;
        if (!IsSteamNumber(id))
        {
            AddMistake(address, string.Empty, $"Refused someone from {address} without a Steam number");
            return false;
        }
        if (name == null || IsWelcome(name))
            return true;
        AddMistake(address, name, $"Refused {name}, who is {(players.IsAllowed(name) == false ? "blocked" : "not on your list")}");
        return false;
    }

    /// <summary>Whether someone may make a Dwaal with this name.</summary>
    /// <param name="isTaken">Whether another Dwaal has the name already.</param>
    public bool AdmitsNew(string name, bool isTaken, IPAddress address)
    {
        if (IsClosedFor(address))
            return false;
        if (!PlayerList.IsName(name))
        {
            AddMistake(address, string.Empty, $"Someone new from {address} wanted a name that the game does not allow");
            return false;
        }
        if (isTaken)
        {
            AddMistake(address, name, $"Someone new from {address} wanted the name {name}, but another Dwaal has it");
            return false;
        }
        if (IsWelcome(name))
            return true;
        AddMistake(address, name, players.IsAllowed(name) == false
            ? $"Someone new from {address} wanted the name {name}, which is blocked"
            : $"Someone new from {address} wants to join as {name}. To let them in, type: allow {name}");
        return false;
    }

    /// <summary>Puts someone who has come in on the list, unless it says something about them already.</summary>
    public void Remember(string name)
    {
        if (players.IsAllowed(name) == null)
            players.Set(name, isAllowed: true);
    }

    public void SetAllowed(string name, bool isAllowed)
    {
        players.Set(name, isAllowed);
        if (!isAllowed)
            return;
        foreach (var (address, mistakes) in m_mistakes)
        {
            if (mistakes.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                m_mistakes.Remove(address);
        }
    }

    private bool IsWelcome(string name) => players.IsAllowed(name) ?? takesNewPlayers;

    /// <summary>Every person's Steam account has a number like this.</summary>
    private static bool IsSteamNumber(string id) => id.Length == 17 && id.StartsWith("7656119", StringComparison.Ordinal) && id.All(char.IsAsciiDigit);

    private bool IsOver(Mistakes mistakes) => m_now() - mistakes.Last >= s_blockTime;

    private void AddMistake(IPAddress address, string name, string text)
    {
        if (m_mistakes.Count >= MaxRemembered)
        {
            foreach (var (old, mistakes) in m_mistakes)
            {
                if (IsOver(mistakes))
                    m_mistakes.Remove(old);
            }
        }
        var known = m_mistakes.TryGetValue(address, out var before) && !IsOver(before) ? before : null;
        if (known != null && name.Length > 0 && known.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            return; // Someone who waits to be let in may try the same name as often as they like.
        var count = (known?.Count ?? 0) + 1;
        m_mistakes[address] = new Mistakes(count, m_now(), name);
        log(text);
        if (count == MaxMistakes)
            log($"That was the {MaxMistakes}th time, so nobody from {address} can come in for {s_blockTime.TotalMinutes} minutes");
    }

    /// <param name="Name">The last name that did not work.</param>
    private sealed record Mistakes(int Count, DateTime Last, string Name);
}
