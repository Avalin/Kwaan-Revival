using System.Net;
using System.Net.Sockets;

namespace ConnectionTest;

/// <summary>
/// Stands between games and a server and loses, repeats and delays their packets.
/// Like a home router, it gives every game an address of its own on the server's side.
/// </summary>
/// <param name="loses">Which packets get lost. Leave it out for bad luck with a fifth of them.</param>
internal sealed class Relay(int port, int serverPort, Func<byte[], bool> loses = null) : IDisposable
{
    private readonly UdpClient m_forGames = new(new IPEndPoint(IPAddress.Loopback, port));
    private readonly Dictionary<IPEndPoint, UdpClient> m_forServer = [];
    private readonly List<(long Due, UdpClient From, IPEndPoint To, byte[] Packet)> m_delayed = [];

    internal int Passed { get; private set; }

    internal int Lost { get; private set; }

    internal int Repeated { get; private set; }

    public void Dispose()
    {
        m_forGames.Dispose();
        foreach (var client in m_forServer.Values)
            client.Dispose();
    }

    internal void Tick()
    {
        while (Receive(m_forGames, out var game) is { } packet)
        {
            if (!m_forServer.TryGetValue(game, out var client))
                m_forServer.Add(game, client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)));
            Pass(client, new IPEndPoint(IPAddress.Loopback, serverPort), packet);
        }
        foreach (var (game, client) in m_forServer)
        {
            while (Receive(client, out _) is { } packet)
                Pass(m_forGames, game, packet);
        }

        foreach (var item in m_delayed.Where(item => item.Due <= Environment.TickCount64).ToList())
        {
            item.From.Send(item.Packet, item.To);
            m_delayed.Remove(item);
        }
    }

    private static byte[] Receive(UdpClient client, out IPEndPoint sender)
    {
        sender = new IPEndPoint(IPAddress.Any, 0);
        while (client.Available > 0)
        {
            try
            {
                return client.Receive(ref sender);
            }
            catch (SocketException)
            {
                // Windows reports here that an earlier packet went to a game that has closed. That is a lost packet.
            }
        }
        return null;
    }

    private void Pass(UdpClient from, IPEndPoint to, byte[] packet)
    {
        if (loses?.Invoke(packet) ?? Random.Shared.NextDouble() < 0.2)
        {
            Lost++;
            return;
        }
        Passed++;
        m_delayed.Add((Delay(), from, to, packet));
        if (Random.Shared.NextDouble() < 0.2)
        {
            Repeated++;
            m_delayed.Add((Delay(), from, to, packet));
        }
    }

    private static long Delay() => Environment.TickCount64 + Random.Shared.Next(100);
}
