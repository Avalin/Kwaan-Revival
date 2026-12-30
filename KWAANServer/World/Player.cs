using KwaanGame;

namespace KwaanWorld;

internal enum JoinStep
{
    /// <summary>The game is loading its main scene and cannot receive anything yet.</summary>
    LoadingScene,

    /// <summary>The game knows the world's state and is loading the level.</summary>
    LoadingLevel,

    InWorld,
}

/// <summary>Someone who was let into the world.</summary>
internal sealed class Player(World world, ushort number, string account, Character character, long joinedAt)
{
    internal ushort Number { get; } = number;

    internal string Account { get; } = account;

    internal Character Character { get; } = character;

    internal long JoinedAt { get; } = joinedAt;

    internal JoinStep Step { get; set; }

    /// <summary>The player's character in the world. Only there while the player is in the world.</summary>
    internal PlayerObject Body { get; set; } = null!;

    internal bool HasRoomForItem => Character.Items.Count < Character.MaximumItems;

    /// <summary>Tells the player's game everything about its character. Needed after every change.</summary>
    internal void Send() => world.Call(this, GameManager.Number, "SynchronizePlayerData", Character.Write);

    /// <summary>The item in that place, or 0. Places come from the game, so they can be wrong.</summary>
    internal int ItemAt(int slot) => slot >= 0 && slot < Character.Items.Count ? Character.Items[slot] : 0;

    internal bool TryAddItem(int item)
    {
        if (!HasRoomForItem)
            return false;
        Character.Items.Add(item);
        Send();
        return true;
    }

    internal void RemoveItemAt(int slot)
    {
        Character.Items.RemoveAt(slot);
        Send();
    }

    /// <summary>Takes all of these items, or none if one is missing.</summary>
    internal bool TryTakeItems(IReadOnlyCollection<int> items)
    {
        var rest = Character.Items.ToList();
        if (!items.All(rest.Remove))
            return false;
        Character.Items.Clear();
        Character.Items.AddRange(rest);
        Send();
        return true;
    }

    internal void AddPixels(PixelColour colour, int amount)
    {
        ref var pixels = ref Character.Pixels[(int)colour];
        pixels = Math.Clamp(pixels + amount, 0, Character.MaximumPixels);
        Send();
    }

    internal bool TrySpendPixels(PixelColour colour, int amount)
    {
        if (Character.Pixels[(int)colour] < amount)
            return false;
        AddPixels(colour, -amount);
        return true;
    }

    internal void AddXp(int amount)
    {
        var neededForNext = World.Settings.XpByLevel;
        if (amount <= 0 || Character.Level >= Character.MaximumLevel)
            return;
        Character.Xp += amount;
        var before = Character.Level;
        while (Character.Level < Character.MaximumLevel && Character.Xp >= neededForNext[Character.Level])
        {
            Character.Xp -= neededForNext[Character.Level];
            Character.Level++;
            Character.SkillPoints += Character.Level % 5 == 0 ? 2 : 1;
        }
        Send();
        Body.ShowXp(Character.Level > before);
    }

    public override string ToString() => Character.Name;
}
