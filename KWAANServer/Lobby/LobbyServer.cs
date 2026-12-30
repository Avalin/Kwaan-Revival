using System.Net;
using KwaanGame;
using KwaanNetwork;

namespace KwaanLobby;

/// <summary>What the game shows about a world in its server list.</summary>
public sealed record WorldDescription(
    string Name, int Players, int TimeZone, int TaazId, int KwaanHealth, int KwaanHeight, int RitualLevel, string Text);

/// <summary>A world that a player can go to.</summary>
/// <param name="Host">Where the player's game finds it.</param>
public sealed record WorldOffer(string Host, int Port, WorldDescription Description);

/// <summary>
/// Signs the game in, makes its character and tells it which worlds there are.
/// </summary>
public sealed class LobbyServer
{
    // More than a family needs. Without a limit, one guest could fill the disk with characters.
    private const int MaxNewCharactersPerHour = 10;

    private readonly Entrance m_entrance;
    private readonly CharacterStore m_characters;
    private readonly Doorkeeper m_doorkeeper;
    private readonly Func<string, bool> m_isPlaying;
    private readonly FindOffers m_findOffers;
    private readonly Action<string> m_log;
    private readonly HashSet<Connection> m_visitors = [];
    private readonly Queue<(DateTime Time, IPAddress Address)> m_newCharacters = [];

    private int m_nextVisitorNumber = 1;

    /// <param name="isPlaying">Whether the character of an account is in a world right now.</param>
    /// <param name="findOffers">Called every time a game signs in, so the list is up to date.</param>
    public LobbyServer(
        Transport transport, CharacterStore characters, Doorkeeper doorkeeper, Func<string, bool> isPlaying, FindOffers findOffers, Action<string> log)
    {
        m_characters = characters;
        m_doorkeeper = doorkeeper;
        m_isPlaying = isPlaying;
        m_findOffers = findOffers;
        m_log = log;
        m_entrance = transport.AddEntrance("uLobby", pingInterval: 10_000, timeout: 60_000);
        m_entrance.ContentReceived += Receive;
        m_entrance.Closed += (connection, _) => m_visitors.Remove(connection);
    }

    /// <summary>Chooses the worlds for a player.</summary>
    /// <param name="address">Where the player's game is.</param>
    public delegate IReadOnlyCollection<WorldOffer> FindOffers(string account, IPAddress address);

    private void Receive(Connection visitor, byte[] content)
    {
        try
        {
            Read(visitor, content);
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            // One visitor's trouble should not end the server for everyone.
            m_log($"Something went wrong: {exception}");
        }
    }

    private void Read(Connection visitor, byte[] content)
    {
        var reader = new MessageReader(content);
        var header = reader.Byte();
        var number = (LobbyMessage)(header & 7);
        if (number == LobbyMessage.Join)
            Join(visitor);
        else if (number == LobbyMessage.Named && header == 0 && m_visitors.Contains(visitor))
            ReceiveNamed(visitor, reader.Text(), reader);
    }

    private void Join(Connection visitor)
    {
        if (m_visitors.Add(visitor))
            m_entrance.Send(visitor, Labelled(LobbyMessage.JoinAccepted).Byte((byte)TypeLabel.UInt32).Int32(m_nextVisitorNumber++).ToArray());
    }

    /// <summary>The original sent this to everyone who connected. Here strangers do not need to know what there is.</summary>
    private void SendWorlds(Connection visitor, string account)
    {
        var offers = m_findOffers(account, visitor.Address.Address);
        var list = Labelled(LobbyMessage.Named).Text("_RPCOnServerListUpdated")
            .Byte((byte)TypeLabel.Compound).ShortNumber(offers.Count);
        foreach (var offer in offers)
            Write(list, offer, m_nextVisitorNumber++);
        list.Byte((byte)TypeLabel.Boolean).Byte(0);
        m_entrance.Send(visitor, list.ToArray());
    }

    private void ReceiveNamed(Connection visitor, string name, MessageReader values)
    {
        switch (name)
        {
            case "LoadCharacter":
                LoadCharacter(visitor, account: values.Text());
                break;
            case "CreateCharacter":
                CreateCharacter(visitor, account: values.Text(), name: values.Text());
                break;
        }
    }

    /// <summary>Finds the character of an account. Returns whether the visitor may stay.</summary>
    private bool Admit(Connection visitor, string account, out Character? character)
    {
        character = m_characters.Find(account);
        var isAdmitted = m_doorkeeper.Admits(account, character?.Name, visitor.Address.Address);
        if (!isAdmitted)
            m_entrance.Disconnect(visitor); // The game has no better message for this than that it cannot connect.
        visitor.IsTrusted = isAdmitted && character != null;
        return isAdmitted;
    }

    private void LoadCharacter(Connection visitor, string account)
    {
        if (!Admit(visitor, account, out var character))
            return;
        if (character == null)
        {
            const int notFound = 2;
            m_log($"Someone new from {visitor.Address.Address} can choose a name now");
            m_entrance.Send(visitor, Unlabelled("OnLoadCharacterFailed").Int32(notFound).ToArray());
        }
        else if (m_isPlaying(account))
        {
            m_log($"Refused {character.Name} from {visitor.Address.Address}, who is playing already");
            m_entrance.Send(visitor, Unlabelled("OnPlayerAlreadyConnected").ToArray());
        }
        else
        {
            m_log($"{character.Name} signed in from {visitor.Address.Address}");
            Welcome(visitor, account, character);
        }
    }

    private void CreateCharacter(Connection visitor, string account, string name)
    {
        if (!Admit(visitor, account, out var character) || character != null)
            return;
        var address = visitor.Address.Address;
        if (!m_doorkeeper.AdmitsNew(name, isTaken: m_characters.FindAccount(name) != null, address))
        {
            // The game shows nothing, but the player can type another name or try again after the server's owner has let them in.
            if (m_doorkeeper.IsClosedFor(address))
                m_entrance.Disconnect(visitor);
            return;
        }
        if (!MayCreate(address))
        {
            m_log($"Did not make {name}: there are too many new characters from {address}");
            return;
        }
        character = Character.CreateNew(name);
        m_characters.Add(account, character);
        visitor.IsTrusted = true;
        m_log($"{name} is a new character");
        Welcome(visitor, account, character);
    }

    private bool MayCreate(IPAddress address)
    {
        while (m_newCharacters.TryPeek(out var oldest) && DateTime.UtcNow - oldest.Time > TimeSpan.FromHours(1))
            m_newCharacters.Dequeue();
        if (m_newCharacters.Count(made => made.Address.Equals(address)) >= MaxNewCharactersPerHour)
            return false;
        m_newCharacters.Enqueue((DateTime.UtcNow, address));
        return true;
    }

    private void Welcome(Connection visitor, string account, Character character)
    {
        m_doorkeeper.Remember(character.Name);

        // The game looks at the list only once, right after it gets the character.
        SendWorlds(visitor, account);
        var message = Unlabelled("OnLoadCharacterSucceeded");
        character.Write(message);
        m_entrance.Send(visitor, message.ToArray());

        // The server list counts down to midnight using the lobby's clock (UTC). The game only keeps
        // the clock once it is on that screen, so it must come after the character.
        m_entrance.Send(visitor, Unlabelled("OnSyncMasterClock").Int64(DateTime.UtcNow.Ticks).ToArray());
    }

    /// <param name="number">The library wants one for every world. It means nothing to us.</param>
    private static void Write(MessageWriter writer, WorldOffer offer, int number)
    {
        const byte worldKind = 1;

        var world = offer.Description;
        var description = new MessageWriter();
        WriteText(description, world.Name);
        foreach (var value in (int[])[world.Players, world.TimeZone, world.TaazId, world.KwaanHealth, world.KwaanHeight, world.RitualLevel])
            WriteNumber(description, value);
        WriteText(description, world.Text);
        var bytes = description.ToArray();

        writer.Byte((byte)TypeLabel.Compound);
        writer.Byte((byte)TypeLabel.Byte).Byte(worldKind);
        writer.Byte((byte)TypeLabel.UInt32).Int32(number);
        WriteText(writer, offer.Host);
        WriteNumber(writer, offer.Port);
        writer.Byte((byte)TypeLabel.Bytes).ShortNumber(bytes.Length).Bytes(bytes);

        static void WriteText(MessageWriter writer, string value) => writer.Byte((byte)TypeLabel.Text).Text(value);

        static void WriteNumber(MessageWriter writer, int value) => writer.Byte((byte)TypeLabel.Int32).Int32(value);
    }

    /// <summary>Starts a message in which every value has a label for its type.</summary>
    private static MessageWriter Labelled(LobbyMessage message) => new MessageWriter().Byte((byte)(0x80 | (int)message));

    private static MessageWriter Unlabelled(string name) => new MessageWriter().Byte((byte)LobbyMessage.Named).Text(name);

    private enum LobbyMessage
    {
        Named = 0,
        Join = 1,
        JoinAccepted = 2,
    }

    private enum TypeLabel : byte
    {
        Compound = 0,
        Boolean = 1,
        Byte = 7,
        Int32 = 13,
        UInt32 = 15,
        Text = 29,
        Bytes = 135,
    }
}
