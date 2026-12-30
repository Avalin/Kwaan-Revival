using System.Net;
using KwaanGame;

namespace KwaanList;

/// <summary>
/// The characters of the players who are in this world. They belong to the list. What the list has not received back yet stays
/// in a file here, so nothing gets lost if the connection breaks or a computer crashes.
/// </summary>
public sealed class BorrowedCharacters : ICharacterSource
{
    private const string FileName = "borrowed";

    private readonly ListLink m_link;
    private readonly SaveFolder m_folder;
    private readonly PlayerList m_players;
    private readonly bool m_takesNewPlayers;
    private readonly Action<string> m_log;

    /// <summary>By what the list calls the player.</summary>
    private readonly Dictionary<string, Borrowed> m_borrowed;

    private readonly HashSet<string> m_here = [];
    private readonly Dictionary<string, Action<Character?>> m_questions = [];

    /// <summary>What the list knows already.</summary>
    private readonly Dictionary<string, byte[]> m_known = [];

    private bool m_mustSave;

    /// <param name="players">Whom the owner of this world allows or blocks.</param>
    public BorrowedCharacters(ListLink link, SaveFolder folder, PlayerList players, bool takesNewPlayers, Action<string> log)
    {
        m_link = link;
        m_folder = folder;
        m_players = players;
        m_takesNewPlayers = takesNewPlayers;
        m_log = log;
        m_borrowed = folder.Load<Dictionary<string, Borrowed>>(FileName) ?? [];

        link.Opened += BringBackOld;
        link.Closed += StopWaiting;
        link.Lent += Take;
        link.Declined += player => Answer(player, null);
        link.Received += Forget;
    }

    /// <summary>What the list calls the player with this character, if they are here.</summary>
    public string? FindPlayer(string name) =>
        m_here.FirstOrDefault(player => m_borrowed[player].Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public void Fetch(string account, IPAddress address, Action<Character?> answer)
    {
        if (!m_link.IsOpen || m_here.Contains(account) || !m_questions.TryAdd(account, answer))
            answer(null);
        else
            m_link.Borrow(account);
    }

    public void Return(string account)
    {
        if (m_here.Remove(account))
            BringBack(account);
    }

    public void Save()
    {
        if (m_borrowed.Count > 0 || m_mustSave)
            m_folder.Save(FileName, m_borrowed);
        m_mustSave = false;
        if (!m_link.IsOpen)
            return;
        foreach (var player in m_here)
        {
            var (_, loan, character) = m_borrowed[player];
            var copy = CharacterCopy.Write(character);
            if (m_known.TryGetValue(player, out var known) && known.AsSpan().SequenceEqual(copy))
                continue;
            m_known[player] = copy;
            m_link.BringBack(player, loan, copy, isEnd: false);
        }
    }

    private void Take(string player, long loan, Character character)
    {
        var isWanted = m_questions.ContainsKey(player);
        m_borrowed[player] = new Borrowed(m_link.List, loan, character);
        m_mustSave = true;
        if (!isWanted)
        {
            BringBack(player);
            return;
        }
        if (m_players.IsAllowed(character.Name) is { } isAllowed ? !isAllowed : !m_takesNewPlayers)
        {
            m_log($"Refused {character.Name}, who is {(m_players.IsAllowed(character.Name) == false ? "blocked" : "not on your list")}");
            BringBack(player);
            Answer(player, null);
            return;
        }
        m_players.Set(character.Name, isAllowed: true);
        m_here.Add(player);
        Answer(player, character);
    }

    private void Answer(string player, Character? character)
    {
        if (m_questions.Remove(player, out var answer))
            answer(character);
    }

    private void BringBack(string player)
    {
        m_known.Remove(player);
        if (!m_link.IsOpen || !m_borrowed.TryGetValue(player, out var borrowed) || borrowed.List != m_link.List)
            return; // Later, when the connection is there.
        m_link.BringBack(player, borrowed.Loan, CharacterCopy.Write(borrowed.Character), isEnd: true);
    }

    private void BringBackOld()
    {
        foreach (var player in m_borrowed.Keys.Where(player => !m_here.Contains(player)).ToList())
            BringBack(player);
    }

    private void StopWaiting()
    {
        m_known.Clear();
        foreach (var player in m_questions.Keys.ToList())
            Answer(player, null);
    }

    private void Forget(string player, long loan)
    {
        if (m_here.Contains(player) || !m_borrowed.TryGetValue(player, out var borrowed) || borrowed.Loan != loan)
            return; // Back here in the meantime.
        m_borrowed.Remove(player);
        m_mustSave = true;
        try
        {
            Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The list ignores what it gets twice, and the next time saves this, too.
            m_mustSave = true;
        }
    }

    /// <param name="List">Where it belongs. The owner of this world may change to another list.</param>
    /// <param name="Loan">Its number there.</param>
    private sealed record Borrowed(string List, long Loan, Character Character);
}
