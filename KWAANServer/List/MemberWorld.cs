using System.Security.Cryptography;
using KwaanGame;
using KwaanLobby;
using KwaanNetwork;

namespace KwaanList;

/// <summary>A world of someone else that is connected to our list, or wants to be.</summary>
internal sealed class MemberWorld(Connection connection)
{
    // A list of names that is longer than this did not come from our program.
    private const int MaxDoors = 10_000;

    // Kwaan's faces, from dead to goddess.
    private const int MaxHealth = 4;
    private const int MaxRitualStep = 4;

    private Dictionary<string, bool> m_doors = [];
    private bool m_takesNewPlayers = true;

    internal Connection Connection { get; } = connection;

    /// <summary>What it has to sign.</summary>
    internal byte[] Question { get; } = RandomNumberGenerator.GetBytes(32);

    /// <summary>Empty until it has introduced itself.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Whoever can sign with this one owns the name.</summary>
    internal string Key { get; set; } = string.Empty;

    internal bool HasAnswered { get; set; }

    /// <summary>Whether it has shown that the name and the key are its own.</summary>
    internal bool IsProven { get; set; }

    /// <summary>Only there while the world is in the list.</summary>
    internal Relay? Relay { get; set; }

    /// <summary>Null until it has said something about itself that the game can show.</summary>
    internal WorldDescription? Description { get; private set; }

    internal long NextSignal { get; set; }

    /// <summary>Whether players should see this world. It decides again by itself when they arrive.</summary>
    internal bool IsOpenFor(string player) => m_doors.TryGetValue(player, out var isAllowed) ? isAllowed : m_takesNewPlayers;

    /// <summary>The game would break at a face or a story that it does not have.</summary>
    /// <exception cref="InvalidDataException">Something in it is impossible.</exception>
    internal void ReadDescription(MessageReader values)
    {
        const int maxPlayers = 1000;
        const int maxHeight = 1000;

        var description = new WorldDescription(
            Name, values.Int32(), values.Int32(), values.Int32(), values.Int32(), values.Int32(), values.Int32(), ReadText(values.Text()));
        var isPossible = description is
        {
            Players: >= 0 and <= maxPlayers,
            TimeZone: >= -12 and <= 14,
            KwaanHealth: >= 0 and <= MaxHealth,
            KwaanHeight: >= 0 and <= maxHeight,
            RitualLevel: >= 0 and <= MaxRitualStep,
        };
        if (!isPossible || Settings.Current.Taaz.Find(description.TaazId) == null)
            throw new InvalidDataException("Not a possible world");
        Description = description;
    }

    /// <exception cref="InvalidDataException">There are too many names.</exception>
    internal void ReadDoors(MessageReader values)
    {
        var takesNewPlayers = values.Byte() != 0;
        var count = values.ShortNumber();
        if (count > MaxDoors)
            throw new InvalidDataException("Too many names");
        var doors = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < count; i++)
            doors[values.Text()] = values.Byte() != 0;
        m_doors = doors;
        m_takesNewPlayers = takesNewPlayers;
    }

    /// <summary>Whether the signature belongs to the key.</summary>
    internal bool HasSigned(ReadOnlySpan<byte> signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(Key), out _);
            return key.VerifyData(ListProtocol.Proof(Question, Name), signature, HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return false;
        }
    }

    private static string ReadText(string text)
    {
        const int maxLength = 300;

        var readable = new string(text.Where(letter => letter == '\n' || !char.IsControl(letter)).ToArray());
        return readable.Length <= maxLength ? readable : readable[..maxLength];
    }
}
