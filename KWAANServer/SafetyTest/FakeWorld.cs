using System.Net;
using System.Security.Cryptography;
using KwaanList;
using KwaanNetwork;

namespace SafetyTest;

/// <summary>The program of someone who wants to cheat with the list. It says whatever a check wants.</summary>
internal sealed class FakeWorld : IDisposable
{
    private readonly Transport m_transport;
    private readonly Entrance m_exit;
    private readonly ECDsa m_key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private Connection? m_connection;

    internal FakeWorld(int port, string name)
    {
        Name = name;
        var list = new IPEndPoint(IPAddress.Loopback, port);
        m_transport = new Transport(new UdpLine(list));
        m_exit = m_transport.Connect(list, ListProtocol.Application, ListProtocol.PingInterval, ListProtocol.Timeout, ListProtocol.MessagesPerSecond);
        m_exit.Opened += connection =>
        {
            m_connection = connection;
            Send(ListMessage.Hello, message => message.Text(Name).Text(Convert.ToBase64String(m_key.ExportSubjectPublicKeyInfo())));
        };
        m_exit.Closed += (_, _) => m_connection = null;
        m_exit.ContentReceived += (_, content) =>
        {
            Heard.Add(((ListMessage)content[0], content[1..]));
            if (content[0] == (byte)ListMessage.Question)
                Answer(content.AsSpan(1));
        };
    }

    internal string Name { get; }

    /// <summary>Whether to sign with a key that does not belong to the one in the introduction.</summary>
    internal bool SignsWrongly { get; set; }

    internal bool IsConnected => m_connection != null;

    internal List<(ListMessage Kind, byte[] Values)> Heard { get; } = [];

    public void Dispose()
    {
        m_transport.Dispose();
        m_key.Dispose();
    }

    internal void Tick() => m_transport.Tick();

    internal bool HasHeard(ListMessage kind) => Heard.Any(message => message.Kind == kind);

    /// <summary>The reason why the list does not want this world.</summary>
    internal string? Refusal => Heard.Where(message => message.Kind == ListMessage.Refused).Select(message => new MessageReader(message.Values).Text()).FirstOrDefault();

    internal void Send(ListMessage kind, Action<MessageWriter>? writeValues = null)
    {
        var message = ListProtocol.Start(kind);
        writeValues?.Invoke(message);
        SendBytes(message.ToArray());
    }

    internal void SendBytes(byte[] content) => m_exit.Send(m_connection!, content);

    /// <summary>Says something about itself, usually something possible.</summary>
    internal void Describe(int players = 0, int timeZone = 1, int taaz = 1, int health = 3, int height = 0, int ritualStep = 0, string text = "Hello") =>
        Send(ListMessage.Description, message => message.Int32(players).Int32(timeZone).Int32(taaz).Int32(health).Int32(height).Int32(ritualStep).Text(text));

    private void Answer(ReadOnlySpan<byte> question)
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signature = (SignsWrongly ? other : m_key).SignData(ListProtocol.Proof(question, Name), HashAlgorithmName.SHA256);
        Send(ListMessage.Answer, message => message.Bytes(signature));
    }
}
