namespace KwaanGame;

/// <summary>All players' characters. The lobby makes them and the world changes them.</summary>
public sealed class CharacterStore(SaveFolder folder)
{
    private const string FileName = "characters";

    /// <summary>By account.</summary>
    private readonly Dictionary<string, Character> m_characters = folder.Load<Dictionary<string, Character>>(FileName) ?? [];

    /// <summary>By account.</summary>
    public IReadOnlyDictionary<string, Character> All => m_characters;

    public Character? Find(string account) => m_characters.GetValueOrDefault(account);

    /// <summary>Whose Dwaal has this name. Every name exists only once, no matter if in small or capital letters.</summary>
    public string? FindAccount(string name) =>
        m_characters.FirstOrDefault(entry => entry.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Key;

    public void Add(string account, Character character)
    {
        m_characters.Add(account, character);
        Save();
    }

    /// <summary>Puts a newer state of a character in the place of the old one. Saving is up to the caller.</summary>
    public void Replace(string account, Character character) => m_characters[account] = character;

    public void Save() => folder.Save(FileName, m_characters);
}
