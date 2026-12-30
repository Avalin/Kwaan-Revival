using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>A wall or canvas that everyone can draw on as they like.</summary>
internal sealed class Painting : PaintedObject
{
    // The sizes follow from the little map in the game's editor, which is drawn for five units per cell.
    // The places are guesses after recordings and the walls that the level has for them.
    // A position is where players stand; the picture is above it.
    private static readonly Dictionary<int, (int Width, int Height, Vector3 Position)> s_shapes = new()
    {
        [1] = (40, 20, new Vector3(2876, 1500, 1)), // Caves
        [2] = (40, 20, new Vector3(1963, 1334, 1)),
        [3] = (40, 20, new Vector3(1452, 1366, 1)),
        [4] = (32, 32, new Vector3(153, -4428, 1)), // The painter's house
        [5] = (40, 20, new Vector3(2942, -4428, 1)), // The pirate boat
    };

    private readonly int m_shape;

    private Painting(World world, int shape, Vector3 position, Drawing drawing) : base(world, ObjectNames.Painting, position, drawing)
    {
        m_shape = shape;
    }

    /// <summary>Puts all paintings into the world.</summary>
    internal static void AddAll(World world)
    {
        foreach (var (shape, (width, height, position)) in s_shapes)
        {
            var saved = world.Save.Paintings.Find(painting => painting.Shape == shape)?.Drawing;
            var drawing = saved == null ? new Drawing(width, height) : new Drawing(width, height, saved.Cells);
            world.Add(new Painting(world, shape, position, drawing));
        }
    }

    internal static void SaveAll(World world)
    {
        world.Save.Paintings.Clear();
        foreach (var painting in world.Objects.OfType<Painting>())
            world.Save.Paintings.Add(new PaintingSave { Shape = painting.m_shape, Drawing = new DrawingSave { Cells = painting.Drawing.Compress() } });
    }

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "OnInstantiated":
                Call(player, "Synchronize", Drawing.Write);
                break;
            case "AddBrik":
                Paint(player, values.Int32(), values.Int32(), values.Int32());
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(m_shape);
}
