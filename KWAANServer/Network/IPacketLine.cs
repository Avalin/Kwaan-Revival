using System.Net;

namespace KwaanNetwork;

/// <summary>Carries the packets of a <see cref="Transport"/>. Packets may get lost, repeated or reordered.</summary>
public interface IPacketLine : IDisposable
{
    /// <summary>Takes the next packet that has arrived. Returns false if there is none.</summary>
    /// <param name="size">0 for something that could not be read and should be ignored.</param>
    bool TryReceive(byte[] buffer, out int size, out IPEndPoint sender);

    void Send(IPEndPoint receiver, ReadOnlySpan<byte> packet);
}
