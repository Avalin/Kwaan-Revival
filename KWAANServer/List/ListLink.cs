using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using KwaanGame;
using KwaanLobby;
using KwaanNetwork;

namespace KwaanList;

/// <summary>
/// The side of a world: its connection to the list. The world calls the list and never the other way round, so its owner does not
/// have to open anything in a router. For the world's <see cref="Transport"/> this is the line to its players.
/// </summary>
/// <param name="address">Where the list is: numbers or a name.</param>
/// <param name="name">How this world is called.</param>
/// <param name="key">Shows that the name belongs to us.</param>
/// <param name="players">Whom the owner of this world allows or blocks.</param>
public sealed class ListLink(
    string address, int port, string name, ECDsa key, bool takesNewPlayers, PlayerList players, Action<string> log) : IPacketLine
{
    // In milliseconds.
    private const int RetryInterval = 5_000;
    private const int RetryIntervalAfterRefusal = 60_000;
    private const int AnswerTimeout = 15_000;
    private const int NewsInterval = 2_000;

    // The world takes them out all the time. When it does not, players send them again.
    private const int MaxWaitingPackets = 10_000;

    private readonly Queue<(IPEndPoint Player, byte[] Packet)> m_packets = [];

    private Task<IPAddress[]>? m_search;
    private Transport? m_transport;
    private Entrance m_exit = null!;
    private Connection? m_connection;
    private long m_nextAttempt;
    private long m_giveUpAt;
    private long m_nextNews;

    /// <summary>Set while the connection is still at work. It only ends afterwards.</summary>
    private (int Pause, string Why)? m_end;
    private byte[] m_lastDescription = [];
    private byte[] m_lastDoors = [];
    private string m_lastReport = string.Empty;

    /// <summary>The world is in the list now.</summary>
    public event Action? Opened;

    /// <summary>All players are gone, because their packets cannot get here any more.</summary>
    public event Action? Closed;

    internal event Action<string, long, Character>? Lent;

    internal event Action<string>? Declined;

    internal event Action<string, long>? Received;

    /// <summary>The list wants this player to leave.</summary>
    public event Action<string>? PlayerUnwanted;

    /// <summary>A player in another world has paid to say something to all worlds.</summary>
    public event Action<(string Text, string World)>? SignalReceived;

    /// <summary>What players see about this world. Set this before the first tick.</summary>
    public Func<WorldDescription> Describe { get; set; } = null!;

    /// <summary>Whether players can come and characters can be borrowed.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>For telling whose characters are whose, if the owner changes to another list later.</summary>
    internal string List => $"{address}:{port}";

    private static long Now => Environment.TickCount64;

    public void Dispose()
    {
        m_transport?.Dispose();
        m_transport = null;
        IsOpen = false;
    }

    public void Tick()
    {
        if (m_transport == null)
        {
            if (Now >= m_nextAttempt)
                TryToConnect();
            return;
        }
        m_transport.Tick();
        if (m_end is { } end)
            HangUp(end.Pause, end.Why);
        else if (m_connection == null && Now >= m_giveUpAt)
            HangUp(RetryInterval, $"The list at {List} does not answer. Trying again and again.");
        else if (m_connection != null && Now >= m_nextNews)
            SendNews();
    }

    /// <summary>Waits until the list has received everything, but not for long.</summary>
    public void Finish(TimeSpan patience)
    {
        var end = DateTime.UtcNow + patience;
        do
        {
            Tick();
            Thread.Sleep(5);
        }
        while (IsOpen && !m_connection!.HasEverything && DateTime.UtcNow < end);
    }

    public void SendSignal(string text)
    {
        if (IsOpen && ListProtocol.IsSignal(text))
            Send(ListProtocol.Start(ListMessage.Signal).Text(text));
    }

    bool IPacketLine.TryReceive(byte[] buffer, out int size, out IPEndPoint sender)
    {
        size = 0;
        sender = null!;
        if (!m_packets.TryDequeue(out var next))
            return false;
        sender = next.Player;
        if (next.Packet.Length > buffer.Length)
            return true;
        next.Packet.CopyTo(buffer, 0);
        size = next.Packet.Length;
        return true;
    }

    void IPacketLine.Send(IPEndPoint receiver, ReadOnlySpan<byte> packet)
    {
        if (IsOpen)
            m_exit.SendUnreliably(m_connection!, ListProtocol.Packet(receiver, packet));
    }

    internal void Borrow(string player) => Send(ListProtocol.Start(ListMessage.Borrow).Text(player));

    /// <param name="isEnd">Whether the player has left.</param>
    internal void BringBack(string player, long loan, byte[] character, bool isEnd) =>
        Send(ListProtocol.Start(isEnd ? ListMessage.GiveBack : ListMessage.Keep).Text(player).Int64(loan).Bytes(character));

    private void Send(MessageWriter message) => m_exit.Send(m_connection!, message.ToArray());

    /// <summary>Looking up a name can take seconds, so this comes back until it is done.</summary>
    private void TryToConnect()
    {
        m_search ??= Dns.GetHostAddressesAsync(address, AddressFamily.InterNetwork);
        if (!m_search.IsCompleted)
            return;
        var found = m_search.IsCompletedSuccessfully ? m_search.Result.FirstOrDefault() : null;
        m_search = null;
        if (found == null)
        {
            HangUp(RetryInterval, $"Cannot find the list's address, {address}. Trying again and again.");
            return;
        }
        var list = new IPEndPoint(found, port);
        try
        {
            m_transport = new Transport(new UdpLine(list));
        }
        catch (SocketException)
        {
            HangUp(RetryInterval, $"There is no way to the list at {List}. Is this computer online? Trying again and again.");
            return;
        }
        m_giveUpAt = Now + AnswerTimeout;
        m_exit = m_transport.Connect(list, ListProtocol.Application, ListProtocol.PingInterval, ListProtocol.Timeout, ListProtocol.MessagesPerSecond);
        m_exit.Opened += connection =>
        {
            m_connection = connection;
            m_lastDescription = m_lastDoors = [];
            m_nextNews = Now + NewsInterval;
            Send(ListProtocol.Start(ListMessage.Hello).Text(name).Text(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo())));
        };
        m_exit.Rejected += _ => m_end = (RetryIntervalAfterRefusal, $"The server at {List} does not take worlds of other people, or it is another version.");
        m_exit.Closed += (_, _) => m_end ??= (RetryInterval, $"The connection to the list at {List} broke. Trying again and again.");
        m_exit.ContentReceived += (_, content) => Receive(content);
    }

    /// <summary>Says something about the list, but not the same again and again.</summary>
    private void Report(string text)
    {
        if (text != m_lastReport)
            log(text);
        m_lastReport = text;
    }

    private void HangUp(int pause, string why)
    {
        var wasOpen = IsOpen;
        var transport = m_transport;
        m_transport = null;
        m_connection = null;
        m_end = null;
        IsOpen = false;
        m_packets.Clear();
        m_nextAttempt = Now + pause;
        Report(why);
        transport?.Dispose();
        if (wasOpen)
            Closed?.Invoke();
    }

    private void Receive(byte[] content)
    {
        if (m_end != null)
            return;
        var values = new MessageReader(content);
        switch ((ListMessage)values.Byte())
        {
            case ListMessage.Packet when IsOpen && m_packets.Count < MaxWaitingPackets:
                m_packets.Enqueue(ListProtocol.ReadPacket(values));
                break;
            case ListMessage.Question:
                Send(ListProtocol.Start(ListMessage.Answer).Bytes(key.SignData(ListProtocol.Proof(values.Rest(), name), HashAlgorithmName.SHA256)));
                break;
            case ListMessage.Wait:
                Report($"The owner of the list has to allow your world first. They have to type: allow-world {name}");
                break;
            case ListMessage.Welcome when !IsOpen:
                IsOpen = true;
                m_connection!.IsTrusted = true;
                Report($"Your world is in the list at {List} now.");
                SendNews();
                Opened?.Invoke();
                break;
            case ListMessage.Refused:
                m_end = (RetryIntervalAfterRefusal, $"The list says: {Readable(values.Text())}");
                break;
            case ListMessage.Lend when IsOpen:
                Lent?.Invoke(values.Text(), values.Int64(), CharacterCopy.Read(values.Rest()));
                break;
            case ListMessage.Decline when IsOpen:
                Declined?.Invoke(values.Text());
                break;
            case ListMessage.Received when IsOpen:
                Received?.Invoke(values.Text(), values.Int64());
                break;
            case ListMessage.SendAway when IsOpen:
                PlayerUnwanted?.Invoke(values.Text());
                break;
            case ListMessage.Signal when IsOpen:
                var text = values.Text();
                var world = values.Text();
                if (ListProtocol.IsSignal(text) && WorldNames.IsName(world))
                    SignalReceived?.Invoke((text, world));
                break;
        }

        static string Readable(string text)
        {
            const int maxLength = 200;
            return new string(text.Where(letter => !char.IsControl(letter)).Take(maxLength).ToArray());
        }
    }

    /// <summary>Tells the list what has changed about this world.</summary>
    private void SendNews()
    {
        m_nextNews = Now + NewsInterval;
        var world = Describe();
        var description = ListProtocol.Start(ListMessage.Description).Int32(world.Players).Int32(world.TimeZone).Int32(world.TaazId)
            .Int32(world.KwaanHealth).Int32(world.KwaanHeight).Int32(world.RitualLevel).Text(world.Text).ToArray();
        SendIfNew(description, ref m_lastDescription);

        var doors = ListProtocol.Start(ListMessage.Doors).Byte(takesNewPlayers ? (byte)1 : (byte)0).ShortNumber(players.All.Count);
        foreach (var (player, isAllowed) in players.All)
            doors.Text(player).Byte(isAllowed ? (byte)1 : (byte)0);
        SendIfNew(doors.ToArray(), ref m_lastDoors);

        void SendIfNew(byte[] message, ref byte[] last)
        {
            if (!message.AsSpan().SequenceEqual(last))
                m_exit.Send(m_connection!, message);
            last = message;
        }
    }
}
