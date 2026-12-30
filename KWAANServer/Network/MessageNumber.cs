namespace KwaanNetwork;

/// <summary>
/// Messages are numbered from 0 to 65534, and then start at 0 again. The highest number that fits, 65535, is never used.
/// The game counts like this, and waits forever if we do not.
/// </summary>
internal static class MessageNumber
{
    internal const int Count = ushort.MaxValue;

    internal static bool IsValid(ushort number) => number < Count;

    internal static ushort Next(ushort number) => (ushort)((number + 1) % Count);

    /// <summary>How far a number is ahead of another one. Negative if it is behind.</summary>
    internal static int Distance(ushort from, ushort to)
    {
        var distance = (to - from + Count) % Count;
        return distance > Count / 2 ? distance - Count : distance;
    }
}
