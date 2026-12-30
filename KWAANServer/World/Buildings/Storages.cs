using KwaanGame;

namespace KwaanWorld;

/// <summary>Storages that everyone shares. Nothing rots in them.</summary>
internal sealed class Storages(World world)
{
    // The game's window has this many places.
    private const int Size = 12;

    internal void Put(Player player, int slot, int storage)
    {
        var item = player.ItemAt(slot);
        if (item == 0 || !world.Constructions.HasStorage(storage) || world.Save.Storages[storage].Count >= Size)
            return;
        player.RemoveItemAt(slot);
        world.Save.Storages[storage].Add(item);
        world.GameManager.SendStateToEveryone();
    }

    internal void Take(Player player, int slot, int storage)
    {
        if (!world.Constructions.HasStorage(storage))
            return;
        var items = world.Save.Storages[storage];
        if (slot < 0 || slot >= items.Count || !player.HasRoomForItem)
            return;
        var item = items[slot];
        items.RemoveAt(slot);
        player.TryAddItem(item);
        world.GameManager.SendStateToEveryone();
    }

    internal static void PutHome(Player player, int slot)
    {
        var character = player.Character;
        var item = player.ItemAt(slot);
        if (item == 0 || character.HouseItems.Count >= character.MaximumHouseItems)
            return;
        character.HouseItems.Add(item);
        player.RemoveItemAt(slot);
    }

    internal static void TakeFromHome(Player player, int slot)
    {
        var items = player.Character.HouseItems;
        if (slot < 0 || slot >= items.Count || !player.HasRoomForItem)
            return;
        var item = items[slot];
        items.RemoveAt(slot);
        player.TryAddItem(item);
    }
}
