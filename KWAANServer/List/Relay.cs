using System.Net;
using KwaanNetwork;

namespace KwaanList;

/// <summary>
/// The port where games find one of the other worlds. It passes their packets on to that world, and the answers back.
/// The world sees neither the players' real addresses nor their Steam numbers.
/// </summary>
internal sealed class Relay : IDisposable
{
    private const string WorldApplication = "uLink 1.5.6";

    private const int MaxGuests = 200;
    private const int MaxFromOneAddress = 10;

    // For one guest. More than the game sends.
    private const int PacketsPerSecond = 500;

    // In milliseconds. The world gives up a little earlier.
    private const int Timeout = 35_000;

    // In milliseconds. Packets that arrive in between wait for the next tick.
    private const int MaxReceiveTime = 10;

    private readonly UdpLine m_line;
    private readonly Action<byte[]> m_sendToWorld;
    private readonly Func<string, string> m_aliasOf;
    private readonly byte[] m_buffer = new byte[2000];

    /// <summary>By their real addresses.</summary>
    private readonly Dictionary<IPEndPoint, Guest> m_guests = [];

    /// <summary>By the addresses that the world knows.</summary>
    private readonly Dictionary<IPEndPoint, Guest> m_byAlias = [];

    private uint m_lastAddress;

    /// <param name="sendToWorld">Sends a message to the world that may get lost.</param>
    /// <param name="aliasOf">What the world gets to see instead of a Steam number.</param>
    /// <exception cref="System.Net.Sockets.SocketException">The port is in use.</exception>
    internal Relay(IPAddress address, int port, Action<byte[]> sendToWorld, Func<string, string> aliasOf)
    {
        m_line = new UdpLine(address, port);
        m_sendToWorld = sendToWorld;
        m_aliasOf = aliasOf;
        Port = port;
    }

    private static long Now => Environment.TickCount64;

    internal int Port { get; }

    /// <summary>Says goodbye to everyone, so that no game waits for a world that is gone.</summary>
    public void Dispose()
    {
        foreach (var guest in m_guests.Values)
            m_line.Send(guest.Address, GamePacket.Goodbye("The world is gone"));
        m_line.Dispose();
    }

    /// <summary>Where the game is that says it belongs to this player, or null if there is none.</summary>
    internal IPAddress? FindGuest(string alias) => m_guests.Values.FirstOrDefault(guest => guest.Alias == alias)?.Address.Address;

    internal void Tick()
    {
        var end = Now + MaxReceiveTime;
        while (Now < end && m_line.TryReceive(m_buffer, out var size, out var sender))
        {
            if (size > 0)
                PassOn(sender, m_buffer.AsSpan(0, size).ToArray());
        }
        foreach (var guest in m_guests.Values)
        {
            if (Now - guest.LastHeard > Timeout)
                Remove(guest);
        }
    }

    /// <param name="alias">The address that the world knows.</param>
    internal void SendToGame(IPEndPoint alias, byte[] packet)
    {
        if (m_byAlias.TryGetValue(alias, out var guest))
            m_line.Send(guest.Address, packet);
    }

    private void PassOn(IPEndPoint sender, byte[] packet)
    {
        if (!m_guests.TryGetValue(sender, out var guest))
        {
            if (!GamePacket.IsConnect(packet, WorldApplication))
            {
                // A game that has missed the goodbye would wait for half a minute.
                if (GamePacket.IsPing(packet))
                    m_line.Send(sender, GamePacket.Goodbye("We're not connected"));
                return;
            }
            guest = Add(sender);
            if (guest == null)
                return;
        }
        guest.LastHeard = Now;
        if (!guest.MayTalk(Now))
            return;
        try
        {
            m_sendToWorld(ListProtocol.Packet(guest.WorldAddress, GamePacket.Change(packet, content => HideAccount(guest, content))));
        }
        catch (InvalidDataException)
        {
            // Not a packet from the game.
        }
    }

    /// <summary>The game says who its player is only once, when it asks to join.</summary>
    private byte[]? HideAccount(Guest guest, byte[] content)
    {
        const byte systemMessage = 0;
        const byte join = 6;

        if (content is not [systemMessage, join, ..])
            return null;
        var reader = new MessageReader(content.AsSpan(2));
        var objectNumbers = reader.UInt16();
        guest.Alias = m_aliasOf(reader.Text());
        return new MessageWriter().Byte(systemMessage).Byte(join).UInt16(objectNumbers).Text(guest.Alias).Bytes(reader.Rest()).ToArray();
    }

    private Guest? Add(IPEndPoint sender)
    {
        if (m_guests.Values.Count(guest => guest.Address.Address.Equals(sender.Address)) >= MaxFromOneAddress)
            return null;
        if (m_guests.Count >= MaxGuests)
        {
            // Whoever has not said who they are may only pretend to be there.
            if (m_guests.Values.Where(guest => guest.Alias == null).MinBy(guest => guest.LastHeard) is not { } stranger)
                return null;
            Remove(stranger);
        }
        var address = m_guests.Values.FirstOrDefault(guest => guest.Address.Address.Equals(sender.Address))?.WorldAddress.Address ?? MakeAddress();
        var added = new Guest(sender, new IPEndPoint(address, sender.Port), Now);
        m_guests.Add(sender, added);
        m_byAlias.Add(added.WorldAddress, added);
        return added;
    }

    /// <summary>One from 240.0.0.0 to 247.255.255.255. No computer has such an address.</summary>
    private IPAddress MakeAddress()
    {
        const uint first = 0xF000_0000;
        const uint count = 0x0800_0000;

        m_lastAddress = (m_lastAddress + 1) % count;
        return new IPAddress(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(first + m_lastAddress));
    }

    private void Remove(Guest guest)
    {
        m_guests.Remove(guest.Address);
        m_byAlias.Remove(guest.WorldAddress);
    }

    /// <param name="worldAddress">The address that the world sees instead.</param>
    private sealed class Guest(IPEndPoint address, IPEndPoint worldAddress, long now)
    {
        private double m_allowance = PacketsPerSecond;
        private long m_allowanceTime = now;

        internal IPEndPoint Address { get; } = address;

        internal IPEndPoint WorldAddress { get; } = worldAddress;

        internal long LastHeard { get; set; } = now;

        /// <summary>Known once the game has asked to join.</summary>
        internal string? Alias { get; set; }

        internal bool MayTalk(long now)
        {
            m_allowance = Math.Min(m_allowance + (now - m_allowanceTime) * PacketsPerSecond / 1000.0, PacketsPerSecond);
            m_allowanceTime = now;
            if (m_allowance < 1)
                return false;
            m_allowance--;
            return true;
        }
    }
}
