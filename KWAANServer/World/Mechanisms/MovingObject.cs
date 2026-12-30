using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>
/// A platform that goes back and forth. The game moves it by itself, so it only needs to know once where the platform is.
/// </summary>
internal sealed class MovingObject(World world, MovingObjectKind kind) : WorldObject(world, ObjectNames.MovingObject, kind.Start)
{
    // For the game, this means that it is not waiting.
    private const float Moving = -1;

    public override void Receive(Player player, string name, MessageReader values)
    {
        if (name == "InitializeClient")
            Call(player, "UpdateNode", WriteState);
        else
            World.LogUnknown(this, name);
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(kind.Id);

    private void WriteState(MessageWriter writer)
    {
        var (position, isReturning, waited) = Now();
        writer.Position(position).Flag(true).Flag(isReturning).Single(waited);
    }

    private (Vector3 Position, bool IsReturning, float Waited) Now()
    {
        var travel = kind.Speed > 0 ? Vector3.Distance(kind.Start, kind.End) / kind.Speed : 0;
        if (travel == 0)
            return (kind.Start, false, Moving);
        var oneWay = travel + kind.Wait;
        var time = World.Now / 1000f % (2 * oneWay);
        var isReturning = time >= oneWay;
        if (isReturning)
            time -= oneWay;
        var (from, to) = isReturning ? (kind.End, kind.Start) : (kind.Start, kind.End);
        return time < travel ? (Vector3.Lerp(from, to, time / travel), isReturning, Moving) : (to, isReturning, time - travel);
    }
}

/// <summary>Where players come back after they died.</summary>
internal sealed class RespawnBooth(World world, Place place) : WorldObject(world, ObjectNames.RespawnBooth, place.Position)
{
    // The booth's own place is on the ground, where a character would sink in.
    private const float AboveGround = 10;

    internal int Id => place.Id;

    /// <summary>Where someone comes out.</summary>
    internal Vector3 Exit => Position with { Y = Position.Y + AboveGround };

    internal void Open() => CallEveryone("Respawn");

    protected override void WriteData(MessageWriter writer) => writer.Int32(place.Id);
}
