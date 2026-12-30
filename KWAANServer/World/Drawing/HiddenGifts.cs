using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Gifts on empty cells of a drawing. Painting there a few times sets one free.</summary>
internal sealed class HiddenGifts(World world, List<HiddenGift> gifts, string place)
{
    // The wiki says that it takes three clicks.
    private const int Shield = 3;

    internal List<HiddenGift> All => gifts;

    internal int Count => gifts.Count;

    internal HiddenGift? At(int x, int y) => gifts.Find(gift => gift.X == x && gift.Y == y);

    internal void Clear() => gifts.Clear();

    /// <summary>Hides a random gift. How likely each one is comes from the game's settings.</summary>
    internal void Hide(int x, int y)
    {
        var choices = World.Settings.Gifts.All.Where(gift => gift.Place == place && gift.Weight > 0).ToArray();
        if (At(x, y) == null && choices.Length > 0)
            gifts.Add(new HiddenGift(x, y, world.Random.Pick(choices, gift => gift.Weight).Id, Shield));
    }

    /// <summary>Someone paints on the gift. Returns it with its new shield, which is 0 when it comes out.</summary>
    internal HiddenGift Hit(HiddenGift gift)
    {
        gifts.Remove(gift);
        gift = gift with { Shield = gift.Shield - 1 };
        if (gift.Shield > 0)
            gifts.Add(gift);
        return gift;
    }

    internal void Write(MessageWriter writer)
    {
        writer.Int32(gifts.Count);
        foreach (var gift in gifts)
            writer.Int32(gift.X).Int32(gift.Y).Int32(gift.Gift).Int32(gift.Shield);
    }

    /// <summary>Gives the player what was hidden. Returns the creature that comes out instead, if it was one.</summary>
    internal CreatureKind? Open(Player player, HiddenGift hidden)
    {
        if (World.Settings.Gifts.Find(hidden.Gift) is not { } gift)
            return null;
        world.Log($"{player} found a gift: {gift.Name}");
        switch (gift.Kind)
        {
            case "CRIT":
                return World.Settings.Creatures.Find(gift.Value);
            case "MAANA_GIFT":
                world.Maana.Add(gift.Value);
                break;
            case "OOD_GIFT":
                player.AddPixels(PixelColour.Brown, gift.Value);
                break;
            case "XP_GIFT":
                player.AddXp(gift.Value);
                break;
        }
        return null;
    }
}
