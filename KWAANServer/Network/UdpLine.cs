using System.Net;
using System.Net.Sockets;

namespace KwaanNetwork;

/// <summary>Sends packets directly over the network.</summary>
public sealed class UdpLine : IPacketLine
{
    private const int ReceiveBufferSize = 1 << 20;

    private readonly Socket m_socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

    /// <summary>The only one we talk to, or null if anyone can send us something.</summary>
    private readonly IPEndPoint? m_partner;

    /// <summary>Waits on a port for anyone.</summary>
    /// <exception cref="SocketException">The port is in use.</exception>
    public UdpLine(IPAddress address, int port)
    {
        m_socket.ExclusiveAddressUse = true;
        m_socket.ReceiveBufferSize = ReceiveBufferSize;
        m_socket.Bind(new IPEndPoint(address, port));
    }

    /// <summary>Talks to one other computer only. The system chooses the port, and nobody else can use it.</summary>
    /// <exception cref="SocketException">There is no way to that address.</exception>
    public UdpLine(IPEndPoint partner)
    {
        m_partner = partner;
        m_socket.ReceiveBufferSize = ReceiveBufferSize;
        m_socket.Connect(partner);
    }

    public void Dispose() => m_socket.Dispose();

    public bool TryReceive(byte[] buffer, out int size, out IPEndPoint sender)
    {
        size = 0;
        sender = m_partner ?? new IPEndPoint(IPAddress.Any, 0);
        try
        {
            if (!m_socket.Poll(0, SelectMode.SelectRead))
                return false;
            if (m_partner != null)
            {
                size = m_socket.Receive(buffer);
                return true;
            }
            EndPoint from = sender;
            size = m_socket.ReceiveFrom(buffer, ref from);
            sender = (IPEndPoint)from;
        }
        catch (SocketException)
        {
            // The system reports here that an earlier packet could not be delivered, or that this one is too large.
            // The timeout deals with the first, and the second does not come from the game.
        }
        return true;
    }

    public void Send(IPEndPoint receiver, ReadOnlySpan<byte> packet)
    {
        try
        {
            if (m_partner != null)
                m_socket.Send(packet);
            else
                m_socket.SendTo(packet, receiver);
        }
        catch (SocketException)
        {
            // Treated like a lost packet: it is sent again later, or the connection times out.
        }
    }
}
