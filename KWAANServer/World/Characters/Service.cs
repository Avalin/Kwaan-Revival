using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>What a character does for players: a shop, for example.</summary>
internal abstract class Service(World world, Npc npc)
{
    protected World World => world;

    protected Npc Npc => npc;

    /// <summary>Returns null if the player's game does everything by itself, for example a conversation.</summary>
    internal static Service? Create(World world, Npc npc, Interaction details) => details.Kind switch
    {
        "Shop" => new Shop(world, npc, details),
        "PawnShop" => new PawnShop(world, npc, details),
        "Trade" => new Trader(world, npc, details),
        "Craft" => new Crafter(world, npc, details),
        "TradePixel" => new PixelTrader(world, npc, details),
        "BuyAddon" => new FurnitureMaker(world, npc),
        "BuyDancer" => new DancerAgency(world, npc, details),
        "GiveItem" => new GiftReceiver(world, npc, details),
        "Quest" => new QuestGiver(world, npc, details),
        "Board" => new Board(world, npc),
        "QuantumObject" => new QuantumCat(world, npc, details),
        _ => null,
    };

    /// <param name="values">Places in lists and other numbers from the player's game. They can be wrong.</param>
    internal abstract void Receive(Player player, string command, MessageReader values);

    internal virtual void StartPhase()
    {
    }

    protected void Answer(Player player, string name, Action<MessageWriter>? writeValues = null) =>
        world.Call(player, npc.Number, name, writeValues);
}
