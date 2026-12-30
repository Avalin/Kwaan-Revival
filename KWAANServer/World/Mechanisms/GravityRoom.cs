using System.Numerics;
using KwaanGame;

namespace KwaanWorld;

/// <summary>
/// The way to the Gravity room. The game contains its card, the pit, the door and the room, but also a hatch that shuts the pit for good,
/// and nothing says where the card comes from. So the places are the original ones, and the way in is an invention (Guess).
/// Research/GRAVITY-ROOM.md tells what is known.
/// </summary>
internal sealed class GravityRoom
{
    internal const int KeyCard = 102;
    internal const int Entrance = 135;

    // Next to the elevator, where the game also brings back everyone who dies in the pit.
    private const int WayUp = 12;

    private const int TimeUntilHatchOpens = 1_000;
    private const int TimeUntilDoorOpens = 2_000;

    // Long enough to look around and walk away first.
    private const int TimeUntilWayUp = 8_000;

    // The hatch is a fixed block, so nobody can fall through it without help.
    private static readonly Vector3 s_belowHatch = new(7336, -7335, 0);
    private static readonly Vector3 s_onHatch = new(7336, -7292, 0);
    private static readonly Spot s_hatch = new(7296, 7376, -7300, -7265);

    // The game's own door hangs a little too high there: characters in front of it do not reach it.
    private static readonly Spot s_door = new(7286, 7328, -8116, -8090);

    private readonly World m_world;

    private Stash? m_stash;

    internal GravityRoom(World world)
    {
        m_world = world;
        PlaceStash();
    }

    /// <summary>Another chest appears after someone opened the last one. Runs in every phase.</summary>
    internal void PlaceStash()
    {
        if (m_world.Save.Height >= m_world.Options.GravityRoomHeight && m_stash is not { IsInWorld: true })
            m_stash = m_world.Add(new Stash(m_world, s_onHatch));
    }

    internal void Tick()
    {
        foreach (var player in m_world.Players)
        {
            var body = player.Body;
            var hasCard = player.Character.Items.Contains(KeyCard);
            if (s_hatch.Contains(body.Position) && hasCard && body.RestTime >= TimeUntilHatchOpens && m_stash is not { IsInWorld: true, IsOpen: true })
            {
                m_world.Log($"{player} fell through the hatch in the pit");
                body.MoveTo(s_belowHatch);
            }
            else if (s_door.Contains(body.Position) && hasCard && body.RestTime >= TimeUntilDoorOpens)
                body.GoThroughDoor(Entrance);
            else if (s_door.Contains(body.Position) && !hasCard && body.RestTime >= TimeUntilWayUp)
            {
                // The room takes the card, and the hatch does not open from below.
                m_world.Log($"{player} came back up from the pit");
                var booth = m_world.Objects.OfType<RespawnBooth>().First(booth => booth.Id == WayUp);
                body.MoveTo(booth.Exit);
                booth.Open();
            }
        }
    }

    /// <summary>
    /// Holds a Key Card. The card cannot lie there by itself, because the game has no picture for that and shows an orange.
    /// </summary>
    private sealed class Stash(World world, Vector3 position) : Chest(world, position)
    {
        protected override bool TryGive(Player player)
        {
            if (player.TryAddItem(KeyCard))
                return true;

            // The game does not let a player open the same chest twice, so another one takes its place.
            Remove();
            World.GravityRoom.PlaceStash();
            return false;
        }
    }

    private readonly record struct Spot(float Left, float Right, float Bottom, float Top)
    {
        internal bool Contains(Vector3 position) =>
            position.X >= Left && position.X <= Right && position.Y >= Bottom && position.Y <= Top;
    }
}
