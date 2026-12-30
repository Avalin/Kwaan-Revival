using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Sells a few things for maana. What it has changes with every phase.</summary>
internal class Shop : Service
{
    private readonly Interaction m_details;

    internal Shop(World world, Npc npc, Interaction details) : base(world, npc)
    {
        m_details = details;
        StartPhase();
    }

    protected Goods[] Goods { get; private set; } = [];

    internal override void StartPhase()
    {
        // The weights in the game's settings say how often something is there.
        var rest = m_details.Goods.ToList();
        Goods = new Goods[Math.Min(m_details.Count, rest.Count)];
        for (var i = 0; i < Goods.Length; i++)
        {
            Goods[i] = World.Random.Pick(rest, goods => goods.Weight);
            rest.Remove(Goods[i]);
        }
    }

    internal override void Receive(Player player, string command, MessageReader values)
    {
        switch (command)
        {
            case "UpdateShop":
                Answer(player, "OnShopUpdated", Write);
                break;
            case "BuyItem" when Find(values.Int32()) is { } goods:
                if (player.HasRoomForItem && World.Maana.TrySpend(goods.Price))
                {
                    player.TryAddItem(goods.Item);
                    World.Log($"{player} bought {World.Settings.Items[goods.Item].Name} for {goods.Price}");
                }
                break;
        }
    }

    protected Goods? Find(int place) => Goods.ElementAtOrDefault(place);

    private void Write(MessageWriter writer)
    {
        writer.Int32(Goods.Length);
        foreach (var goods in Goods)
            writer.Int32(goods.Item);
        foreach (var goods in Goods)
            writer.Int32(goods.Price);
    }
}

/// <summary>Buys things for maana.</summary>
internal sealed class PawnShop(World world, Npc npc, Interaction details) : Shop(world, npc, details)
{
    internal override void Receive(Player player, string command, MessageReader values)
    {
        switch (command)
        {
            case "UpdateShop":
                base.Receive(player, command, values);
                break;
            case "SoldItem" when Find(values.Int32()) is { } goods:
                if (World.Maana.IsFull || !player.TryTakeItems([goods.Item]))
                    break;
                World.Maana.Add(goods.Price);
                World.Log($"{player} sold {World.Settings.Items[goods.Item].Name} for {goods.Price}");
                break;
        }
    }
}

/// <summary>Swaps one item for another. Some offer something else in every phase.</summary>
internal sealed class Trader : Service
{
    private readonly Interaction m_details;

    private int m_wanted;
    private int m_given;

    internal Trader(World world, Npc npc, Interaction details) : base(world, npc)
    {
        m_details = details;
        StartPhase();
    }

    internal override void StartPhase()
    {
        m_wanted = World.Random.Pick(m_details.Wanted);
        m_given = World.Random.Pick([.. m_details.Given.Where(item => item != m_wanted)]);
    }

    internal override void Receive(Player player, string command, MessageReader values)
    {
        switch (command)
        {
            case "InitializeClient":
                Answer(player, "OnTradeUpdated", message => message.Int32(m_wanted).Int32(m_given));
                break;
            case "TradeItems" when player.TryTakeItems([m_wanted]):
                player.TryAddItem(m_given);
                break;
        }
    }
}

/// <summary>Makes potions or smoothies.</summary>
internal sealed class Crafter(World world, Npc npc, Interaction details) : Service(world, npc)
{
    internal override void Receive(Player player, string command, MessageReader values)
    {
        const int leastIngredients = 2;
        const int mostIngredients = 3;

        if (command != "CraftItem")
            return;
        var items = new List<int>();
        var places = new HashSet<int>();
        while (!values.AtEnd && items.Count < mostIngredients)
        {
            var place = values.Int32();
            if (player.ItemAt(place) != 0 && places.Add(place))
                items.Add(player.ItemAt(place));
        }
        if (items.Count < leastIngredients)
            return;

        var recipe = details.Recipes.FirstOrDefault(recipe => recipe.Items.Order().SequenceEqual(items.Order()));
        var result = recipe?.Result ?? details.BadItem;

        // Guess: a potion that does not exist costs nothing. For smoothies, the settings have a bad one.
        if (result == 0)
        {
            player.Body.ShowGift(isAccepted: false);
            return;
        }
        player.TryTakeItems(items);
        player.TryAddItem(result);
        World.Log($"{player} made {World.Settings.Items[result].Name}");
    }
}

/// <summary>Turns pixels into ingots and back.</summary>
internal sealed class PixelTrader(World world, Npc npc, Interaction details) : Service(world, npc)
{
    internal override void Receive(Player player, string command, MessageReader values)
    {
        if (command is not ("BuyIngot" or "SellIngot"))
            return;
        var colour = values.Int32();
        if (colour < 0 || colour >= details.Given.Length)
            return;
        var ingot = details.Given[colour];
        if (command == "BuyIngot")
        {
            if (player.HasRoomForItem && player.TrySpendPixels((PixelColour)colour, details.BuyPrice))
                player.TryAddItem(ingot);
        }
        else if (player.TryTakeItems([ingot]))
        {
            player.AddPixels((PixelColour)colour, details.SellPrice);
        }
    }
}
