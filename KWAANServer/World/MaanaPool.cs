using KwaanGame;

namespace KwaanWorld;

/// <summary>The maana that all players share.</summary>
internal sealed class MaanaPool(World world)
{
    internal int Amount => world.Save.Maana;

    internal bool IsFull => Amount >= Settings.Current.MaximumMaana;

    internal void Add(int amount)
    {
        var after = Math.Clamp(Amount + amount, 0, Settings.Current.MaximumMaana);
        if (after == Amount)
            return;
        world.Save.Maana = after;
        world.CallEveryone(GameManager.Number, "SynchronizeMaana", values => values.Int32(after));
    }

    /// <summary>Pays, or returns false if there is not enough.</summary>
    internal bool TrySpend(int amount)
    {
        if (Amount < amount)
            return false;
        Add(-amount);
        return true;
    }
}
