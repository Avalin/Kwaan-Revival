using System.Net;
using System.Security.Cryptography;

namespace KwaanNetwork;

/// <summary>
/// Makes connections out of packets, and keeps track of who is connected to which <see cref="Entrance"/>.
/// Anyone on the internet can send anything here, so there is a limit to how much of the computer strangers can use.
/// </summary>
public sealed class Transport : IDisposable
{
    /// <summary>The game counts the connection as lost when it gets any other reason than this.</summary>
    public const string NormalGoodbye = "Normal disconnect";

    private const string ServerFull = "Server full";

    private const int MaxPacketSize = 1400;

    // The game's packets are smaller than this.
    private const int MaxReceivedSize = 2000;

    // For each entrance.
    private const int MaxConnections = 100;
    private const int MaxFromOneAddress = 10;

    private const int MaxWaiting = 1000;

    // In milliseconds. The game uses the same values.
    private const int HandshakeInterval = 2_500;
    private const int HandshakeTimeout = 12_500;

    // Far more than the game sends.
    private const int MessagesPerSecond = 500;

    // In milliseconds. How often to ask for proof that the visitor is really there, when it says something and when it does not.
    // The second one doubles every time, so that whoever fakes an address cannot make us flood it.
    private const int ProofInterval = 200;
    private const int FirstReminder = 400;

    // In milliseconds. Packets that arrive in between wait here for the next tick, so a flood cannot stop everything else.
    private const int MaxReceiveTime = 20;

    private readonly List<Entrance> m_entrances = [];
    private readonly Dictionary<IPEndPoint, Connection> m_connections = [];
    private readonly byte[] m_buffer = new byte[MaxReceivedSize];
    private readonly IPacketLine m_line;

    /// <summary>Who has asked to connect but has not shown yet that our answer arrives there. The oldest comes first.</summary>
    private readonly OrderedDictionary<IPEndPoint, Connection> m_waiting = [];

    private readonly int? m_firstNumber;

    private Call? m_call;

    /// <summary>Waits on a port of this computer.</summary>
    /// <param name="firstNumber">The number of the first message to everyone. Checks use it. Usually it is random.</param>
    /// <exception cref="System.Net.Sockets.SocketException">The port is in use.</exception>
    public Transport(IPAddress address, int port, int? firstNumber = null) : this(new UdpLine(address, port), firstNumber)
    {
    }

    /// <param name="line">This closes it at the end.</param>
    public Transport(IPacketLine line, int? firstNumber = null)
    {
        m_line = line;
        m_firstNumber = firstNumber;
    }

    private static long Now => Environment.TickCount64;

    public void Dispose()
    {
        foreach (var connection in m_connections.Values)
            SendGoodbye(connection.Address, NormalGoodbye);
        m_line.Dispose();
    }

    /// <summary>Lets the game connect to one more thing on this port. Times are in milliseconds.</summary>
    /// <param name="application">The text with which the game says that it wants this one.</param>
    /// <param name="timeout">After this much silence the visitor counts as gone.</param>
    /// <param name="messagesPerSecond">How much someone who may be here can send.</param>
    public Entrance AddEntrance(string application, int pingInterval, int timeout, int messagesPerSecond = MessagesPerSecond)
    {
        var entrance = new Entrance(this, application, pingInterval, timeout, messagesPerSecond);
        m_entrances.Add(entrance);
        return entrance;
    }

    /// <summary>Connects to an <see cref="AddEntrance">entrance</see> of another program. Asks again and again until it answers.</summary>
    public Entrance Connect(IPEndPoint server, string application, int pingInterval, int timeout, int messagesPerSecond)
    {
        var exit = new Entrance(this, application, pingInterval, timeout, messagesPerSecond);
        m_call = new Call(exit, server, RandomNumberGenerator.GetBytes(Message.IdSize), ChooseFirstNumber());
        return exit;
    }

    /// <summary>Closes all connections. For when the line itself is broken.</summary>
    public void DisconnectAll()
    {
        m_waiting.Clear();
        foreach (var connection in m_connections.Values.ToList())
            Disconnect(connection);
    }

    public void Tick()
    {
        var end = Now + MaxReceiveTime;
        while (Now < end && m_line.TryReceive(m_buffer, out var size, out var sender))
            ReceivePacket(sender, size);

        if (m_call != null && Now >= m_call.NextAttempt)
        {
            m_call.NextAttempt = Now + HandshakeInterval;
            SendNow(m_call.Server, Message.Control(ControlKind.Connect).Text(m_call.Exit.Application).Bytes(m_call.Id).Int32(m_call.FirstNumber));
        }

        foreach (var visitor in m_waiting.Values.ToList())
        {
            if (Now - visitor.ArrivedAt > HandshakeTimeout)
                m_waiting.Remove(visitor.Address);
            else if (Now >= visitor.NextSignal)
                Remind(visitor);
            SendOutbox(visitor);
        }
        foreach (var connection in m_connections.Values.ToList())
        {
            Signal(connection);
            if (connection.IsClosed)
                continue;
            connection.Update(Now);
            SendOutbox(connection);
        }
    }

    internal void Disconnect(Connection connection)
    {
        SendGoodbye(connection.Address, NormalGoodbye);
        Close(connection, NormalGoodbye);
    }

    private void ReceivePacket(IPEndPoint sender, int size)
    {
        try
        {
            ReadPacket(sender, m_buffer.AsSpan(0, size));
        }
        catch (InvalidDataException)
        {
            // Not a packet from the game. Anyone can send anything, so ignore it.
        }
    }

    private void ReadPacket(IPEndPoint sender, ReadOnlySpan<byte> packet)
    {
        var reader = new MessageReader(packet);
        while (!reader.AtEnd)
        {
            var header = reader.Byte();
            if (header == 0)
                continue; // Filling at the end of a short packet.
            var number = reader.UInt16();
            var payload = reader.Bytes(reader.ShortNumber());
            var kind = (MessageKind)(header & 7);
            var channel = header >> 3;
            if (m_connections.TryGetValue(sender, out var connection) && !IsFromSuccessor(sender, kind, channel, number))
                Handle(connection, kind, channel, number, payload);
            else if (kind != MessageKind.Control)
                KeepForLater(sender, kind, channel, number, payload);
            else if (!Greet(sender, payload))
                return; // Strangers get one answer per packet. More would let them use us to flood someone else.
        }
    }

    /// <summary>Whether this belongs to a restarted game that is still waiting at the address of the old one.</summary>
    private bool IsFromSuccessor(IPEndPoint sender, MessageKind kind, int channel, ushort number) =>
        kind is MessageKind.Content or MessageKind.Part && channel == Message.ContentChannel
        && m_waiting.TryGetValue(sender, out var visitor) && visitor.IsOpening(number);

    /// <summary>
    /// The game talks as soon as it has our answer, and that can overtake its confirmation or arrive without it. It would repeat
    /// what we ignore, but on a bad line only after a very long time. So this counts once the visitor has shown that it is there.
    /// </summary>
    private void KeepForLater(IPEndPoint sender, MessageKind kind, int channel, ushort number, ReadOnlySpan<byte> payload)
    {
        if (!m_waiting.TryGetValue(sender, out var visitor))
            return;
        if (kind is MessageKind.Content or MessageKind.Part && channel == Message.ContentChannel && visitor.IsOpening(number))
            visitor.Opening.TryAdd(number, (kind, payload.ToArray()));
        AskForProof(visitor);
    }

    /// <summary>Reads what a stranger says about connecting, and returns whether to go on with the rest of the packet.</summary>
    private bool Greet(IPEndPoint sender, ReadOnlySpan<byte> payload)
    {
        var visitor = m_waiting.GetValueOrDefault(sender);
        var reader = new MessageReader(payload);
        switch ((ControlKind)reader.Byte())
        {
            case ControlKind.Connect:
                HandleConnect(sender, visitor, reader.Text(), reader.Bytes(Message.IdSize), reader.Int32());
                return false;
            case ControlKind.ConnectionEstablished when visitor != null:
                var isAnswer = reader.Bytes(Message.IdSize).SequenceEqual(visitor.RemoteId) && reader.Int32() == visitor.RemoteFirstNumber
                    && reader.Bytes(Message.IdSize).SequenceEqual(visitor.OurId) && reader.Int32() == visitor.FirstNumber;
                return isAnswer && LetIn(visitor);
            case ControlKind.ConnectResponse when m_call != null && sender.Equals(m_call.Server):
                return CompleteCall(m_call, reader);
            case ControlKind.Rejected when m_call != null && sender.Equals(m_call.Server):
                var exit = m_call.Exit;
                m_call = null;
                exit.ReportRejected(reader.Text());
                return false;
            case ControlKind.Pong when visitor != null:
                return reader.Int64() == visitor.PingSecret && LetIn(visitor);
            case ControlKind.Ping when visitor == null:
                SendGoodbye(sender, "We're not connected");
                return false;
            case ControlKind.Ping:
                AskForProof(visitor);
                return true;
            default:
                return false;
        }
    }

    private bool CompleteCall(Call call, MessageReader reader)
    {
        var id = reader.Bytes(Message.IdSize).ToArray();
        var firstNumber = reader.Int32();
        if (!reader.Bytes(Message.IdSize).SequenceEqual(call.Id) || reader.Int32() != call.FirstNumber || !IsFirstNumber(firstNumber))
            return false;
        m_call = null;
        var connection = new Connection(call.Exit, call.Server, id, firstNumber, call.FirstNumber, Now, call.Id) { IsTrusted = true, NextSignal = Now };
        m_connections.Add(connection.Address, connection);
        SendConfirmation(connection);
        call.Exit.ReportOpened(connection);
        return true;
    }

    /// <summary>
    /// The game sends its confirmation only once. If that got lost, the game believes that it is connected and goes on talking.
    /// It answers a ping by itself, though, and sends back the number in it.
    /// </summary>
    private static void AskForProof(Connection visitor)
    {
        if (visitor.Reminder == 0)
        {
            visitor.Reminder = FirstReminder;
            visitor.NextSignal = Now + FirstReminder;
        }
        if (Now < visitor.NextProof)
            return;
        visitor.NextProof = Now + ProofInterval;
        visitor.Outbox.Add(Message.Write(Message.Control(ControlKind.Ping).Int64(visitor.PingSecret).Int64(DateTime.Now.ToBinary())));
    }

    /// <summary>
    /// Repeats our answer to a visitor who may not have it. Someone who already talks to us has it. The game would take a second one
    /// for the sign of a very slow line, and then wait much too long before it repeats anything. So ask that one for proof instead.
    /// </summary>
    private void Remind(Connection visitor)
    {
        if (visitor.Reminder == 0)
        {
            SendConnectResponse(visitor);
            return;
        }
        AskForProof(visitor);
        visitor.Reminder *= 2;
        visitor.NextSignal = Now + visitor.Reminder;
    }

    private void Handle(Connection connection, MessageKind kind, int channel, ushort number, ReadOnlySpan<byte> payload)
    {
        connection.LastHeard = Now;
        if (kind == MessageKind.Control)
        {
            HandleControl(connection, payload);
        }
        else if (kind == MessageKind.Acknowledgement)
        {
            var reader = new MessageReader(payload);
            while (!reader.AtEnd)
            {
                if (reader.Byte() == Message.ContentChannel)
                    connection.Confirm(reader.UInt16());
                else
                    reader.UInt16();
            }
        }
        else if (kind is MessageKind.Content or MessageKind.Part && channel == Message.ContentChannel && connection.MayTalk(Now))
        {
            foreach (var content in connection.Receive(kind, number, payload.ToArray()))
                Deliver(connection, content);
        }
        else if (kind == MessageKind.Content && channel == Message.UnreliableChannel && connection.MayTalk(Now))
        {
            Deliver(connection, payload.ToArray());
        }
    }

    private void HandleControl(Connection connection, ReadOnlySpan<byte> payload)
    {
        var reader = new MessageReader(payload);
        switch ((ControlKind)reader.Byte())
        {
            case ControlKind.Pong:
                connection.ReceivePong(reader.Int64(), Now);
                Greet(connection.Address, payload); // See below.
                break;
            case ControlKind.Connect or ControlKind.ConnectionEstablished:
                // Usually a repeated message, or the answer to a usual ping. But the game may also have been restarted
                // and got the same port again. Then the old connection stays until the new one is certain.
                Greet(connection.Address, payload);
                break;
            case ControlKind.ConnectResponse when connection.IsOutgoing:
                SendConfirmation(connection); // The first one got lost.
                break;
            case ControlKind.Disconnect:
                Close(connection, reader.Text());
                break;
            case ControlKind.Ping:
                connection.Outbox.Add(Message.Write(
                    Message.Control(ControlKind.Pong).Int64(reader.Int64()).Int64(Now).Int64(DateTime.Now.ToBinary())));
                break;
        }
    }

    private void Deliver(Connection connection, byte[] content)
    {
        if (connection.IsClosed)
            return; // Because of something that arrived just before.
        try
        {
            connection.Entrance.Deliver(connection, content);
        }
        catch (InvalidDataException)
        {
            // Not something that the game would send. What comes after it can still be right.
        }
    }

    private void HandleConnect(IPEndPoint sender, Connection? visitor, string application, ReadOnlySpan<byte> id, int firstNumber)
    {
        var entrance = m_entrances.Find(entrance => entrance.Application == application);
        if (entrance == null)
        {
            Reject(sender, "Bad app id");
            return;
        }
        if (!IsFirstNumber(firstNumber) || (m_connections.TryGetValue(sender, out var connection) && IsFrom(connection, entrance, id, firstNumber)))
            return;
        if (visitor == null || !IsFrom(visitor, entrance, id, firstNumber))
        {
            m_waiting.Remove(sender);
            if (IsCrowded(m_waiting.Values, entrance, sender.Address))
                return;
            if (IsCrowded(m_connections.Values, entrance, sender.Address) || (IsFull(entrance) && FindStranger(entrance) == null))
            {
                Reject(sender, ServerFull);
                return;
            }
            if (m_waiting.Count >= MaxWaiting)
                m_waiting.RemoveAt(0);
            visitor = new Connection(entrance, sender, id.ToArray(), firstNumber,
                ChooseFirstNumber(), Now);
            m_waiting.Add(sender, visitor);
        }
        SendConnectResponse(visitor);

        static bool IsFrom(Connection connection, Entrance entrance, ReadOnlySpan<byte> id, int firstNumber) =>
            connection.Entrance == entrance && id.SequenceEqual(connection.RemoteId) && firstNumber == connection.RemoteFirstNumber;
    }

    /// <summary>The visitor's address is real, so give it a place. Someone who has not signed in may have to leave for that.</summary>
    private bool LetIn(Connection visitor)
    {
        m_waiting.Remove(visitor.Address);
        if (m_connections.TryGetValue(visitor.Address, out var old))
            Close(old, "Replaced by a new connection");
        if (IsFull(visitor.Entrance) && FindStranger(visitor.Entrance) is { } stranger)
            Disconnect(stranger);
        if (IsFull(visitor.Entrance) || IsCrowded(m_connections.Values, visitor.Entrance, visitor.Address.Address))
        {
            SendGoodbye(visitor.Address, ServerFull);
            return false;
        }
        visitor.LastHeard = visitor.NextSignal = Now;
        m_connections.Add(visitor.Address, visitor);
        visitor.Entrance.ReportOpened(visitor);
        foreach (var (number, (kind, payload)) in visitor.Opening)
            Handle(visitor, kind, Message.ContentChannel, number, payload);
        visitor.Opening.Clear();
        return true;
    }

    private int ChooseFirstNumber() => m_firstNumber ?? RandomNumberGenerator.GetInt32(MessageNumber.Count);

    private static bool IsFirstNumber(int number) => number is >= 0 and < MessageNumber.Count;

    private bool IsFull(Entrance entrance) => m_connections.Values.Count(connection => connection.Entrance == entrance) >= MaxConnections;

    private static bool IsCrowded(IEnumerable<Connection> connections, Entrance entrance, IPAddress address) =>
        connections.Count(connection => connection.Entrance == entrance && connection.Address.Address.Equals(address)) >= MaxFromOneAddress;

    /// <summary>Whoever has been here for the longest time without signing in.</summary>
    private Connection? FindStranger(Entrance entrance) => m_connections.Values
        .Where(connection => connection.Entrance == entrance && !connection.IsTrusted)
        .MinBy(connection => connection.ArrivedAt);

    private void SendConfirmation(Connection connection) => SendNow(connection.Address, Message.Control(ControlKind.ConnectionEstablished)
        .Bytes(connection.OurId).Int32(connection.FirstNumber).Bytes(connection.RemoteId).Int32(connection.RemoteFirstNumber));

    private void SendConnectResponse(Connection visitor)
    {
        SendNow(visitor.Address, Message.Control(ControlKind.ConnectResponse)
            .Bytes(visitor.OurId).Int32(visitor.FirstNumber).Bytes(visitor.RemoteId).Int32(visitor.RemoteFirstNumber));
        if (visitor.Reminder == 0)
            visitor.NextSignal = Now + HandshakeInterval;
    }

    /// <summary>Pings when it is time, and gives up on visitors who went silent or do not take in what we send.</summary>
    private void Signal(Connection connection)
    {
        var entrance = connection.Entrance;
        if (Now - connection.LastHeard > entrance.Timeout || connection.UnconfirmedTime(Now) > 2 * entrance.Timeout)
        {
            SendGoodbye(connection.Address, "Connection timed out");
            Close(connection, "No answer");
        }
        else if (Now >= connection.NextSignal)
        {
            connection.Outbox.Add(connection.StartPing(Now));
            connection.NextSignal = Now + entrance.PingInterval;
        }
    }

    private void Close(Connection connection, string reason)
    {
        connection.IsClosed = true;
        connection.Outbox.Clear();
        if (m_connections.GetValueOrDefault(connection.Address) == connection && m_connections.Remove(connection.Address))
            connection.Entrance.ReportClosed(connection, reason);
    }

    private void SendOutbox(Connection connection)
    {
        var packet = new MessageWriter();
        var size = 0;
        foreach (var message in connection.Outbox)
        {
            if (size > 0 && size + message.Length > MaxPacketSize)
            {
                SendPacket(connection.Address, packet.TakeAll());
                size = 0;
            }
            packet.Bytes(message);
            size += message.Length;
        }
        if (size > 0)
            SendPacket(connection.Address, packet.TakeAll());
        connection.Outbox.Clear();
    }

    private void Reject(IPEndPoint address, string reason) => SendNow(address, Message.Control(ControlKind.Rejected).Text(reason));

    private void SendGoodbye(IPEndPoint address, string reason) => SendNow(address, Message.Control(ControlKind.Disconnect).Text(reason));

    private void SendNow(IPEndPoint address, MessageWriter control) => SendPacket(address, Message.Write(control));

    private void SendPacket(IPEndPoint address, byte[] packet) => m_line.Send(address, GamePacket.Pad(packet));

    /// <summary>A connection that we have asked for.</summary>
    private sealed class Call(Entrance exit, IPEndPoint server, byte[] id, int firstNumber)
    {
        internal Entrance Exit { get; } = exit;

        internal IPEndPoint Server { get; } = server;

        internal byte[] Id { get; } = id;

        internal int FirstNumber { get; } = firstNumber;

        internal long NextAttempt { get; set; }
    }
}
