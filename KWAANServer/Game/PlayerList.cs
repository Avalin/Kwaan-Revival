namespace KwaanGame;

/// <summary>The Dwaals that may join or may not.</summary>
/// <exception cref="InvalidDataException">The file has a mistake. The message says where.</exception>
public sealed class PlayerList(string folder, Action<string> log)
    : NameList(Path.Combine(folder, FileName), s_header, $"a Dwaal's name, because that has {MinLength} to {MaxLength} letters and digits", log)
{
    public const string FileName = "players.txt";

    // In characters. The game itself does not accept other names.
    private const int MinLength = 4;
    private const int MaxLength = 20;

    private static readonly string s_header = $"""
        # One Dwaal per line. To keep someone out, write it like this: Indie {Blocked}

        """;

    /// <summary>What a name can look like. The game's own window does not accept anything else.</summary>
    public static bool IsName(string? text) => text?.Length is >= MinLength and <= MaxLength && text.All(char.IsAsciiLetterOrDigit);

    protected override bool IsPossible(string name) => IsName(name);
}
