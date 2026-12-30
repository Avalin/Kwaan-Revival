using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Something other than the tree that players draw on, in all colours.</summary>
internal abstract class PaintedObject(World world, ObjectNames names, Vector3 position, Drawing drawing) : WorldObject(world, names, position)
{
    protected Drawing Drawing => drawing;

    protected virtual bool CanPaint(int x, int y) => true;

    protected virtual void AfterPainting(Player player, int x, int y)
    {
    }

    protected void Paint(Player player, int x, int y, int type)
    {
        var before = drawing.TypeAt(x, y);
        if (!drawing.Contains(x, y) || drawing.StateAt(x, y) == CellState.Locked || before == type)
            return;
        if (type != PixelType.None)
        {
            if (!PixelType.IsPaint(type) || !CanPaint(x, y) || !player.TrySpendPixels(PixelType.ColourOf(type), World.Settings.FlowerPrice))
                return;
        }
        drawing.Paint(x, y, type);
        CallEveryone("OnBrikAdded", message => message.Int32(x).Int32(y).Int32(type));
        if (type == PixelType.None)
            return;
        World.Quests.Progress(player, QuestType.DrawPixel);
        if (before == PixelType.None)
            AfterPainting(player, x, y);
    }
}
