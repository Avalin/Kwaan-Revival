using System.Text;

namespace KwaanGame;

/// <summary>
/// Names that are allowed or blocked, in a text file that the owner of the server can read and change.
/// Changes work without a restart. Names in small and capital letters count as the same.
/// </summary>
public abstract class NameList
{
    protected const string Blocked = "blocked";

    private readonly string m_path;
    private readonly string m_header;
    private readonly string m_rule;
    private readonly Action<string> m_log;

    /// <summary>Whether they are allowed, by name.</summary>
    private readonly Dictionary<string, bool> m_names = new(StringComparer.OrdinalIgnoreCase);

    private DateTime m_readAt;
    private bool m_isDamaged;

    /// <param name="header">Explains the file at its beginning.</param>
    /// <param name="rule">Ends the sentence "... cannot be".</param>
    /// <exception cref="InvalidDataException">The file has a mistake. The message says where.</exception>
    protected NameList(string path, string header, string rule, Action<string> log)
    {
        m_path = path;
        m_header = header;
        m_rule = rule;
        m_log = log;
        if (File.Exists(m_path))
            Read();
        else
            Write();
    }

    /// <summary>Whether this one is allowed, or null if it is not on the list.</summary>
    public bool? IsAllowed(string name)
    {
        ReadChanges();
        return m_names.TryGetValue(name, out var isAllowed) ? isAllowed : null;
    }

    /// <summary>Everyone on the list, and whether they are allowed.</summary>
    public IReadOnlyDictionary<string, bool> All
    {
        get
        {
            ReadChanges();
            return m_names;
        }
    }

    protected abstract bool IsPossible(string name);

    public void Set(string name, bool isAllowed)
    {
        if (IsAllowed(name) == isAllowed)
            return;
        m_names[name] = isAllowed;
        Write();
    }

    private void ReadChanges()
    {
        try
        {
            if (File.GetLastWriteTimeUtc(m_path) != m_readAt)
                Read();
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            m_log($"{exception.Message} Until that is right, the list from before counts.");
        }
    }

    private void Read()
    {
        // Remember the time first. So a mistake is reported once, and not again and again until the file is changed.
        m_readAt = File.GetLastWriteTimeUtc(m_path);
        m_isDamaged = true;
        if (!File.Exists(m_path))
        {
            Write();
            return;
        }
        var names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (index, line) in File.ReadAllLines(m_path).Index())
        {
            var text = line.Trim();
            if (text.Length == 0 || text.StartsWith('#'))
                continue;
            var name = text;
            if (text.EndsWith(Blocked, StringComparison.OrdinalIgnoreCase) && text.Length > Blocked.Length && char.IsWhiteSpace(text[^(Blocked.Length + 1)]))
                name = text[..^Blocked.Length].TrimEnd();
            if (!IsPossible(name))
                throw Wrong(index, $"\"{name}\" cannot be {m_rule}. After it there can only be the word \"{Blocked}\"");
            if (!names.TryAdd(name, name == text))
                throw Wrong(index, $"\"{name}\" is there twice");
        }
        m_names.Clear();
        foreach (var (name, isAllowed) in names)
            m_names.Add(name, isAllowed);
        m_isDamaged = false;

        InvalidDataException Wrong(int index, string what) => new($"{Path.GetFileName(m_path)}, line {index + 1}: {what}.");
    }

    private void Write()
    {
        if (m_isDamaged && File.Exists(m_path))
            return; // The owner is still working on it.
        var text = new StringBuilder(m_header).AppendLine();
        foreach (var (name, isAllowed) in m_names)
            text.AppendLine(isAllowed ? name : $"{name} {Blocked}");
        try
        {
            var newPath = m_path + ".new";
            File.WriteAllText(newPath, text.ToString().ReplaceLineEndings());
            File.Move(newPath, m_path, overwrite: true);
            m_readAt = File.GetLastWriteTimeUtc(m_path);
            m_isDamaged = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            m_log($"Could not save {m_path}: {exception.Message}");
        }
    }
}
