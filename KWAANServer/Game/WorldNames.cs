namespace KwaanGame;

/// <summary>The worlds of other people that may appear in this server's list or may not.</summary>
/// <exception cref="InvalidDataException">The file has a mistake. The message says where.</exception>
public sealed class WorldNames(string folder, Action<string> log)
    : NameList(Path.Combine(folder, FileName), s_header, $"a world's name, because that has 1 to {MaxLength} characters and does not start with #", log)
{
    public const string FileName = "worlds.txt";

    /// <summary>In characters. The game has no room for more.</summary>
    public const int MaxLength = 30;

    private static readonly string s_header = $"""
        # One world of other people per line. To keep one out, write it like this: Berlin {Blocked}

        """;

    /// <summary>What a name can look like, so that a line in the file cannot mean two things.</summary>
    public static bool IsName(string? text) =>
        text?.Length is > 0 and <= MaxLength && text.Trim() == text && !text.StartsWith('#') && !text.Any(char.IsControl)
        && !$" {text}".EndsWith($" {Blocked}", StringComparison.OrdinalIgnoreCase);

    protected override bool IsPossible(string name) => IsName(name);
}
