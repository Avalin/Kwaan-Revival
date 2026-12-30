using System.Net;
using System.Security.Cryptography;

namespace KwaanNetwork;

/// <summary>
/// One visitor, or the server that we visit ourselves. UDP may lose, repeat or reorder packets, so this makes sure that content arrives once and in order.
/// It only prepares messages. <see cref="Transport"/> puts them into packets and sends them.
/// </summary>
public sealed class Connection
{
    private const int MaxContentSize = 1400;
    private const int PartSize = 1390;
    private const int MaxParts = 256;

    // More than the game sends before it hears from the server.
    private const int MaxOpeningMessages = 8;

    // Messages may overtake each other, but not by more than this.
    private const int MaxAhead = 256;

    private const int FirstResendDelay = 250;
    private const int MaxResendDelay = 4000;

    // More than the game sends before its player is let in. How many seconds' worth of it may come at once is the last number.
    private const int MessagesPerSecondFromStrangers = 50;
    private const int Burst = 2;

    private readonly List<Unconfirmed> m_unconfirmed = [];
    private readonly Dictionary<ushort, (MessageKind Kind, byte[] Payload)> m_early = [];
    private readonly MessageWriter m_acknowledgements = new();
    private readonly List<byte[]> m_parts = [];

    private ushort m_nextToSend;
    private ushort m_nextToReceive;
    private ushort m_nextUnreliable;
    private ushort m_nextGroup = 1;

    private double m_allowance = MessagesPerSecondFromStrangers * Burst;
    private long m_allowanceTime;

    internal Connection(Entrance entrance, IPEndPoint address, byte[] remoteId, int remoteFirstNumber, int firstNumber, long now, byte[]? ourId = null)
    {
        Entrance = entrance;
        Address = address;
        RemoteId = remoteId;
        RemoteFirstNumber = remoteFirstNumber;
        FirstNumber = firstNumber;
        IsOutgoing = ourId != null;
        OurId = ourId ?? RandomNumberGenerator.GetBytes(Message.IdSize);
        LastHeard = ArrivedAt = m_allowanceTime = now;
        m_nextToSend = m_nextUnreliable = (ushort)FirstNumber;
        m_nextToReceive = (ushort)remoteFirstNumber;
    }

    public IPEndPoint Address { get; }

    /// <summary>Whether everything that was sent to this visitor has arrived there.</summary>
    public bool HasEverything => m_unconfirmed.Count == 0;

    /// <summary>What this visitor is connected to.</summary>
    internal Entrance Entrance { get; }

    /// <summary>Set this once the visitor has shown that it may be here. When it gets crowded, others have to go first.</summary>
    public bool IsTrusted { get; set; }

    /// <summary>Whether we asked for this connection.</summary>
    internal bool IsOutgoing { get; }

    internal byte[] RemoteId { get; }

    internal int RemoteFirstNumber { get; }

    /// <summary>
    /// A secret number for this visitor alone. Whoever sends it back has received our answer, so the address is not faked.
    /// </summary>
    internal byte[] OurId { get; }

    internal int FirstNumber { get; }

    /// <summary>Another secret number. The game sends it back when it stands in a ping.</summary>
    internal long PingSecret { get; } = BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long)));

    internal bool IsClosed { get; set; }

    internal long ArrivedAt { get; }

    internal long LastHeard { get; set; }

    /// <summary>When to repeat the handshake or, once connected, when to ping.</summary>
    internal long NextSignal { get; set; }

    /// <summary>When a visitor whose address may be faked can be asked for proof again.</summary>
    internal long NextProof { get; set; }

    /// <summary>How many milliseconds to wait before asking for proof once more, or 0 while the visitor may not have our answer yet.</summary>
    internal int Reminder { get; set; }

    /// <summary>What a visitor said before it was certain that its address is real. Only its <see cref="IsOpening">first few messages</see>.</summary>
    internal Dictionary<ushort, (MessageKind Kind, byte[] Payload)> Opening { get; } = [];

    /// <summary>Messages that are ready to go out.</summary>
    internal List<byte[]> Outbox { get; } = [];

    /// <summary>
    /// Whether this is the number of one of the first messages from this visitor. A game that was restarted can have the same address
    /// as before, and then this tells its messages from those of the old connection.
    /// </summary>
    internal bool IsOpening(ushort number) => MessageNumber.Distance((ushort)RemoteFirstNumber, number) is >= 0 and < MaxOpeningMessages;

    /// <summary>How long the oldest message has been waiting for its confirmation.</summary>
    internal long UnconfirmedTime(long now) => m_unconfirmed.Count == 0 ? 0 : now - m_unconfirmed[0].SentAt;

    /// <summary>False if the visitor sends too much. What is ignored for that reason will be sent again, so the game loses nothing.</summary>
    internal bool MayTalk(long now)
    {
        var perSecond = IsTrusted ? Entrance.MessagesPerSecond : MessagesPerSecondFromStrangers;
        m_allowance = Math.Min(m_allowance + (now - m_allowanceTime) * perSecond / 1000.0, perSecond * Burst);
        m_allowanceTime = now;
        if (m_allowance < 1)
            return false;
        m_allowance--;
        return true;
    }

    internal void Send(byte[] content, long now)
    {
        if (content.Length <= MaxContentSize)
        {
            SendReliably(MessageKind.Content, content, now);
            return;
        }
        var group = m_nextGroup++;
        var parts = content.Chunk(PartSize).ToList();
        for (var i = 0; i < parts.Count; i++)
            SendReliably(MessageKind.Part, new MessageWriter().UInt16(group).ShortNumber(i).ShortNumber(parts.Count).Bytes(parts[i]).ToArray(), now);
    }

    internal void SendUnreliably(byte[] content)
    {
        Outbox.Add(Message.Write(MessageKind.Content, Message.UnreliableChannel, m_nextUnreliable, content));
        m_nextUnreliable = MessageNumber.Next(m_nextUnreliable);
    }

    /// <summary>Takes a message from the content channel and returns the contents that are now complete, in order.</summary>
    internal List<byte[]> Receive(MessageKind kind, ushort number, byte[] payload)
    {
        List<byte[]> complete = [];
        var ahead = MessageNumber.Distance(m_nextToReceive, number);
        if (ahead > MaxAhead || !MessageNumber.IsValid(number))
            return complete;

        // Repeated messages are acknowledged too, because the first acknowledgement may have been lost.
        m_acknowledgements.Byte((byte)Message.ContentChannel).UInt16(number);
        if (ahead >= 0)
            m_early[number] = (kind, payload);

        while (m_early.Remove(m_nextToReceive, out var next))
        {
            m_nextToReceive = MessageNumber.Next(m_nextToReceive);
            var content = next.Kind == MessageKind.Part ? AddPart(next.Payload) : next.Payload;
            if (content != null)
                complete.Add(content);
        }
        return complete;
    }

    internal void Confirm(ushort number) => m_unconfirmed.RemoveAll(message => message.Number == number);

    /// <summary>Queues acknowledgements, and repeats messages that were not confirmed in time.</summary>
    internal void Update(long now)
    {
        var acknowledgements = m_acknowledgements.TakeAll();
        foreach (var some in acknowledgements.Chunk(Message.AcknowledgementSize * 100))
        {
            Outbox.Add(Message.Write(MessageKind.Acknowledgement, Message.ControlChannel, m_nextUnreliable, some));
            m_nextUnreliable = MessageNumber.Next(m_nextUnreliable);
        }

        foreach (var message in m_unconfirmed.Where(message => now >= message.NextAttempt))
        {
            message.Delay = Math.Min(message.Delay * 2, MaxResendDelay);
            message.NextAttempt = now + message.Delay;
            Outbox.Add(message.Bytes);
        }
    }

    private void SendReliably(MessageKind kind, byte[] payload, long now)
    {
        var number = m_nextToSend;
        m_nextToSend = MessageNumber.Next(number);
        var bytes = Message.Write(kind, Message.ContentChannel, number, payload);
        m_unconfirmed.Add(new Unconfirmed(number, bytes, now) { Delay = FirstResendDelay, NextAttempt = now + FirstResendDelay });
        Outbox.Add(bytes);
    }

    /// <summary>Returns the whole content when this was its last part. Parts arrive in order here.</summary>
    private byte[]? AddPart(byte[] payload)
    {
        var reader = new MessageReader(payload);
        reader.UInt16(); // The group number. It is not needed, because groups do not overlap on an ordered channel.
        var index = reader.ShortNumber();
        var count = reader.ShortNumber();
        if (index == 0)
            m_parts.Clear();
        if (index != m_parts.Count || index >= count || count > MaxParts)
            throw new InvalidDataException("Unexpected part of a large message");
        m_parts.Add(reader.Rest().ToArray());
        return m_parts.Count == count ? m_parts.SelectMany(part => part).ToArray() : null;
    }

    private sealed class Unconfirmed(ushort number, byte[] bytes, long sentAt)
    {
        internal ushort Number { get; } = number;

        internal byte[] Bytes { get; } = bytes;

        internal long SentAt { get; } = sentAt;

        internal int Delay { get; set; }

        internal long NextAttempt { get; set; }
    }
}
