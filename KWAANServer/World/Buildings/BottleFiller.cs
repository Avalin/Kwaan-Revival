using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>The well and the windmill, which fill empty bottles.</summary>
internal sealed class BottleFiller(World world, ConstructionKind kind, BuildProgress progress, int result) : Construction(world, kind, progress)
{
    protected override void Use(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "InitializeClient":
                // It is always running, so there is no time to show.
                Call(player, "OnDataUpdated", message => message.Int32(ItemKind.EmptyBottle).Int32(result).Flag(true).Int32(0));
                break;
            case "TradeItems":
                if (player.TryTakeItems([ItemKind.EmptyBottle]))
                    player.TryAddItem(result);
                break;
            default:
                base.Use(player, name, values);
                break;
        }
    }
}
