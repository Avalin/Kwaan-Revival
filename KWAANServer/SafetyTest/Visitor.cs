using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using KwaanNetwork;

namespace SafetyTest;

/// <summary>
/// A game that can misbehave. It speaks the connection's language by itself, so a mistake in our own code cannot hide in here.
/// All of 127.x.x.x belongs to this computer, so it can come from many addresses.
/// </summary>
internal sealed class Visitor : IDisposable
{
    private const int ContentHeader = 1 | 17 << 3;
    private const int PartHeader = 2 | 17 << 3;
    private const int AcknowledgementHeader = 3;
    private const int ControlHeader = 7;

    // After this one the game starts at 0 again.
    internal const ushort LastNumber = 65_534;

    private readonly Socket m_socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly IPEndPoint m_server;
    private readonly byte[] m_buffer = new byte[65_536];
    private readonly StringBuilder m_heard = new();
    private readonly Dictionary<ushort, (byte[] Message, long SentAt)> m_unconfirmed = [];

    private string m_application;
    private byte[] m_id = RandomNumberGenerator.GetBytes(16);
    private ushort m_firstNumber = 500;
    private ushort m_nextNumber = 500;
    private bool m_hasGreetedLobby;

    /// <param name="address">Where this game is.</param>
    /// <param name="server">Where the server is, if not at the usual address of this computer.</param>
    internal Visitor(string address, int port, string application, string? server = null)
    {
        m_application = application;
        m_socket.ReceiveBufferSize = 1 << 22;
        m_socket.Bind(new IPEndPoint(IPAddress.Parse(address), 0));
        m_server = new IPEndPoint(server == null ? IPAddress.Loopback : IPAddress.Parse(server), port);
    }

    internal bool IsConnected { get; private set; }

    /// <summary>The server's reason, once it said goodbye or refused.</summary>
    internal string? Goodbye { get; private set; }

    /// <summary>Whether to say which messages arrived.</summary>
    internal bool Confirms { get; set; } = true;

    /// <summary>Whether to answer when the server says who it is. A faked address could not.</summary>
    internal bool AnswersHandshake { get; set; } = true;

    /// <summary>Whether the only packet that confirms the server's answer gets lost.</summary>
    internal bool LosesConfirmation { get; set; }

    /// <summary>Whether to send something again when the server does not confirm it.</summary>
    internal bool Repeats { get; set; } = true;

    /// <summary>How often the server has said who it is.</summary>
    internal int Answers { get; private set; }

    internal int BytesSent { get; private set; }

    internal int BytesReceived { get; private set; }

    internal int Unconfirmed => m_unconfirmed.Count;

    public void Dispose()
    {
        if (IsConnected)
            SendRaw(Control(5, writer => writer.Text("Normal disconnect")));
        IsConnected = false;
        m_socket.Dispose();
    }

    /// <summary>Everything that the server has said, one letter for each byte.</summary>
    internal string Everything => m_heard.ToString();

    internal bool Heard(string text) => m_heard.ToString().Contains(text, StringComparison.Ordinal);

    internal void Connect() => SendRaw(ConnectPacket(m_firstNumber));

    internal byte[] ConnectPacket(ushort firstNumber) => Control(1, writer => writer.Text(m_application).Bytes(m_id).Int32(firstNumber));

    /// <summary>What happens when the game ends without saying goodbye, and the next one gets the same port.</summary>
    /// <param name="application">What the next one connects to, if not to the same as before.</param>
    internal void Restart(ushort firstNumber, string? application = null)
    {
        m_application = application ?? m_application;
        m_id = RandomNumberGenerator.GetBytes(16);
        m_firstNumber = m_nextNumber = firstNumber;
        m_unconfirmed.Clear();
        m_heard.Clear();
        IsConnected = false;
        Connect();
    }

    /// <summary>What a game would answer to a ping, but with a guessed number in it.</summary>
    internal void GuessPong() => SendRaw(Control(101, writer => writer.Int64(Environment.TickCount64).Int64(0).Int64(0)));

    internal void SendRaw(byte[] packet)
    {
        BytesSent += packet.Length;
        m_socket.SendTo(packet, m_server);
    }

    /// <summary>Sends something that is repeated until the server confirms it.</summary>
    internal void Send(byte[] content, bool isPart = false)
    {
        var number = m_nextNumber;
        m_nextNumber = number == LastNumber ? (ushort)0 : (ushort)(number + 1);
        var message = new MessageWriter().Byte((byte)(isPart ? PartHeader : ContentHeader)).UInt16(number)
            .ShortNumber(content.Length).Bytes(content).ToArray();
        m_unconfirmed.Add(number, (message, Environment.TickCount64));
        SendRaw(message);
    }

    internal void SendToLobby(string name, params string[] values)
    {
        if (!m_hasGreetedLobby)
            Send([1]);
        m_hasGreetedLobby = true;
        var message = new MessageWriter().Byte(0).Text(name);
        foreach (var value in values)
            message.Text(value);
        Send(message.ToArray());
    }

    internal void JoinWorld(string account) =>
        Send(new MessageWriter().Byte(0).Byte(6).UInt16(0).Text(account).Text("58").ToArray());

    internal void SendToWorld(ushort objectNumber, string name, Action<MessageWriter>? writeValues = null)
    {
        var message = new MessageWriter().Byte(8).UInt16(objectNumber).Text(name);
        writeValues?.Invoke(message);
        Send(message.ToArray());
    }

    internal void Tick()
    {
        while (m_socket.Available > 0)
        {
            EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
            int size;
            try
            {
                size = m_socket.ReceiveFrom(m_buffer, ref sender);
            }
            catch (SocketException)
            {
                continue; // An earlier packet could not be delivered.
            }
            BytesReceived += size;
            Read(m_buffer.AsSpan(0, size));
        }

        var now = Environment.TickCount64;
        foreach (var (number, (message, sentAt)) in m_unconfirmed)
        {
            if (!IsConnected || !Repeats || now - sentAt < 200)
                continue;
            m_unconfirmed[number] = (message, now);
            SendRaw(message);
        }
    }

    private static byte[] Control(byte kind, Action<MessageWriter> writeValues)
    {
        var payload = new MessageWriter().Byte(kind);
        writeValues(payload);
        var bytes = payload.ToArray();
        return new MessageWriter().Byte(ControlHeader).UInt16(0).ShortNumber(bytes.Length).Bytes(bytes).ToArray();
    }

    private void Read(ReadOnlySpan<byte> packet)
    {
        var reader = new MessageReader(packet);
        while (!reader.AtEnd)
        {
            var header = reader.Byte();
            if (header == 0)
                continue;
            var number = reader.UInt16();
            var payload = reader.Bytes(reader.ShortNumber());
            if (header == ControlHeader)
            {
                ReadControl(payload);
            }
            else if (header == AcknowledgementHeader)
            {
                for (; payload.Length >= 3; payload = payload[3..])
                    m_unconfirmed.Remove(BinaryPrimitives.ReadUInt16LittleEndian(payload[1..]));
            }
            else
            {
                m_heard.Append(Encoding.Latin1.GetString(payload));
                if (Confirms)
                    SendRaw(new MessageWriter().Byte(AcknowledgementHeader).UInt16(0).ShortNumber(3).Byte((byte)(header >> 3)).UInt16(number).ToArray());
            }
        }
    }

    private void ReadControl(ReadOnlySpan<byte> payload)
    {
        var reader = new MessageReader(payload);
        var kind = reader.Byte();
        if (kind == 2)
            Answers++;
        switch (kind)
        {
            case 2 when AnswersHandshake:
                var serverId = reader.Bytes(16).ToArray();
                var serverNumber = reader.Int32();
                if (!LosesConfirmation)
                    SendRaw(Control(3, writer => writer.Bytes(m_id).Int32(m_firstNumber).Bytes(serverId).Int32(serverNumber)));
                IsConnected = true;
                break;
            case 4 or 5:
                Goodbye = reader.Text();
                IsConnected = false;
                break;
            case 100:
                var time = reader.Int64();
                if (AnswersHandshake)
                    SendRaw(Control(101, writer => writer.Int64(time).Int64(0).Int64(0)));
                break;
        }
    }
}
