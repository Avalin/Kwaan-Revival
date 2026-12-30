using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace KwaanServer;

/// <summary>From where people can connect with the address in the file for guests.</summary>
internal enum Reach
{
    ThisComputer,
    PrivateNetwork,
    HomeNetwork,
    Internet,
}

/// <summary>Knows under which address each visitor finds this computer.</summary>
/// <param name="publicAddress">Where people find it over the internet. Empty if the owner has not entered that.</param>
internal sealed class Reachability(string publicAddress)
{
    internal const string ThisComputer = "127.0.0.1";

    /// <summary>
    /// With the address of a private network, only people in that network can connect. That protects a server in Tailscale from
    /// everyone else. With 127.0.0.1, only this computer can connect.
    /// </summary>
    internal IPAddress ListenAddress { get; } = IPAddress.TryParse(publicAddress, out var address) && IsPrivate(address) ? address : IPAddress.Any;

    /// <summary>Whether only a private network or this computer can connect.</summary>
    internal bool IsProtected => !ListenAddress.Equals(IPAddress.Any);

    /// <summary>The address for the file that all players get. Without a public address, it is the one that this computer has at home.</summary>
    internal string PlayerHost => publicAddress.Length > 0 ? publicAddress : HomeAddress ?? ThisComputer;

    /// <summary>
    /// From where <see cref="PlayerHost"/> works. A rented computer often has a public address of its own, and then it works from everywhere.
    /// </summary>
    internal Reach Reach => IsProtected
        ? IPAddress.IsLoopback(ListenAddress) ? Reach.ThisComputer : Reach.PrivateNetwork
        : IPAddress.TryParse(PlayerHost, out var address) && IsPrivate(address) ? Reach.HomeNetwork : Reach.Internet;

    /// <summary>Which address this computer has in its home network, or null if it is in none.</summary>
    internal static string? HomeAddress => FindLocalAddress(IPAddress.Parse("192.0.2.1"));

    /// <summary>
    /// Whether <see cref="PlayerHost"/> also leads here from this computer itself. Many routers cannot do that with a public address.
    /// The server must not use the port yet.
    /// </summary>
    internal bool LeadsBack(int port)
    {
        const int maxTries = 4;
        var probe = RandomNumberGenerator.GetBytes(16);
        try
        {
            using var receiver = new UdpClient(new IPEndPoint(ListenAddress, port));
            using var sender = new UdpClient(AddressFamily.InterNetwork);
            for (var i = 0; i < maxTries; i++)
            {
                sender.Send(probe, PlayerHost, port);
                while (receiver.Client.Poll(TimeSpan.FromMilliseconds(250), SelectMode.SelectRead))
                {
                    IPEndPoint? from = null;
                    if (receiver.Receive(ref from).AsSpan().SequenceEqual(probe))
                        return true;
                }
            }
        }
        catch (SocketException)
        {
            // The address does not exist, or the port is in use. Then the server cannot start, and says so itself.
        }
        return false;
    }

    /// <summary>
    /// Someone in the same home cannot use the public address with most routers, so they get the one that this computer has there.
    /// This also makes private networks work, in addition to the internet.
    /// </summary>
    internal string HostFor(IPAddress visitor)
    {
        if (IsProtected || (publicAddress.Length > 0 && !IsPrivate(visitor)))
            return publicAddress;
        return FindLocalAddress(visitor) ?? (publicAddress.Length > 0 ? publicAddress : ThisComputer);
    }

    /// <summary>Which of its addresses this computer uses for talking to another one.</summary>
    private static string? FindLocalAddress(IPAddress other)
    {
        try
        {
            // This sends nothing. It only asks the system.
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(other, port: 9);
            return ((IPEndPoint)socket.LocalEndPoint!).Address.ToString();
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Whether this address only means something inside a home, a computer or a private network.</summary>
    internal static bool IsPrivate(IPAddress address) => address.GetAddressBytes() switch
    {
        [10 or 127, ..] => true,
        [172, >= 16 and <= 31, ..] => true,
        [192, 168, ..] => true,
        [169, 254, ..] => true,
        [100, >= 64 and <= 127, ..] => true,
        _ => false,
    };
}
