namespace KwaanNetwork;

/// <summary>
/// Something that can be connected to, such as the lobby or the world. Several can share a <see cref="Transport"/>, and so one port.
/// </summary>
public sealed class Entrance
{
    private readonly Transport m_transport;

    internal Entrance(Transport transport, string application, int pingInterval, int timeout, int messagesPerSecond)
    {
        m_transport = transport;
        Application = application;
        PingInterval = pingInterval;
        Timeout = timeout;
        MessagesPerSecond = messagesPerSecond;
    }

    public event Action<Connection>? Opened;

    public event Action<Connection, byte[]>? ContentReceived;

    public event Action<Connection, string>? Closed;

    /// <summary>Only when we asked for the connection: the other side does not want us, and says why.</summary>
    public event Action<string>? Rejected;

    /// <summary>The text with which the game says what it wants to connect to.</summary>
    internal string Application { get; }

    /// <summary>In milliseconds.</summary>
    internal int PingInterval { get; }

    /// <summary>In milliseconds. After this much silence the visitor counts as gone.</summary>
    internal int Timeout { get; }

    /// <summary>How much someone who may be here can send.</summary>
    internal int MessagesPerSecond { get; }

    public void Send(Connection connection, byte[] content) => connection.Send(content, Environment.TickCount64);

    /// <summary>Sends something that may get lost. It arrives sooner, because it does not wait for anything before it.</summary>
    public void SendUnreliably(Connection connection, byte[] content) => connection.SendUnreliably(content);

    /// <summary>Says goodbye. Content that has not arrived by now may be lost.</summary>
    public void Disconnect(Connection connection) => m_transport.Disconnect(connection);

    internal void ReportOpened(Connection connection) => Opened?.Invoke(connection);

    internal void ReportRejected(string reason) => Rejected?.Invoke(reason);

    internal void Deliver(Connection connection, byte[] content) => ContentReceived?.Invoke(connection, content);

    internal void ReportClosed(Connection connection, string reason) => Closed?.Invoke(connection, reason);
}
