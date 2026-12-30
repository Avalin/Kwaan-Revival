using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Improves a player's bedroom in exchange for items.</summary>
internal sealed class FurnitureMaker(World world, Npc npc) : Service(world, npc)
{
    internal override void Receive(Player player, string command, MessageReader values)
    {
        if (command != "AddItem")
            return;
        var slot = values.Int32();
        if (World.Settings.Addons.Find(values.Int32()) is not { } kind)
            return;
        var addon = player.Character.Addon(kind.Id);
        if (addon.Level >= kind.Levels.Length)
            return;
        var costs = kind.Levels[addon.Level];
        if (slot < 0 || slot >= costs.Length || addon.Slots[slot] >= costs[slot][1] || !player.TryTakeItems([costs[slot][0]]))
            return;
        addon.Slots[slot]++;
        if (costs.Select((cost, i) => addon.Slots[i] >= cost[1]).All(isDone => isDone))
        {
            addon.Level++;
            Array.Clear(addon.Slots);
            World.Log($"{player} improved the bedroom: {kind.Name} {addon.Level}");
        }
        player.Send();
    }
}

/// <summary>Dancers for the ritual when there are not enough players.</summary>
internal sealed class DancerAgency(World world, Npc npc, Interaction details) : Service(world, npc)
{
    internal override void Receive(Player player, string command, MessageReader values)
    {
        if (command == "BuyDancer" && World.Rituals.TryHire(details.BuyPrice))
            World.Log($"{player} hired a dancer");
    }
}

/// <summary>Wants an item for a story.</summary>
internal sealed class GiftReceiver(World world, Npc npc, Interaction details) : Service(world, npc)
{
    internal override void Receive(Player player, string command, MessageReader values)
    {
        if (command != "GiveItems" || !player.TryTakeItems(details.Given))
            return;
        foreach (var item in details.Given)
            World.Quests.ProgressGift(player, QuestType.GiveNpcItem, Npc.Id, item);
    }
}

/// <summary>Offers one quest per phase. Which one that is follows from a random number that both sides know.</summary>
internal sealed class QuestGiver : Service
{
    private readonly Interaction m_details;

    private int m_seed;

    internal QuestGiver(World world, Npc npc, Interaction details) : base(world, npc)
    {
        m_details = details;
        StartPhase();
    }

    internal override void StartPhase() => m_seed = World.Random.Next(1, int.MaxValue);

    internal override void Receive(Player player, string command, MessageReader values)
    {
        switch (command)
        {
            case "RequestSeed":
                Answer(player, "OnSeedUpdated", message => message.Int32(m_seed));
                break;
            case "AcceptQuest":
                var quest = values.Int32();
                if (m_details.Quests.Contains(quest))
                    World.Quests.Accept(player, quest, m_seed);
                break;
        }
    }
}

/// <summary>Three notes for everyone. Only one player at a time can write them.</summary>
internal sealed class Board(World world, Npc npc) : Service(world, npc)
{
    private const int MaxLength = 300;

    private readonly HashSet<Player> m_readers = [];

    private Player? m_writer;

    private bool IsTaken => m_writer is { Body.IsInWorld: true };

    internal override void Receive(Player player, string command, MessageReader values)
    {
        switch (command)
        {
            case "EnterBoard":
                m_readers.Add(player);
                Answer(player, "OnBoardUpdated", message => Write(message, player));
                break;
            case "StartEditingBoard" when !IsTaken:
                m_writer = player;
                Tell("BeginEdit", (message, reader) => message.Text(WriterFor(reader)));
                break;
            case "UpdateBoardMessages" when player == m_writer:
                for (var i = 0; i < World.Save.Board.Length; i++)
                {
                    var text = values.Text();
                    World.Save.Board[i] = text[..Math.Min(text.Length, MaxLength)];
                }
                World.Log($"{player} wrote on the board");
                m_writer = null;
                Tell("OnBoardUpdated", Write);
                Tell("StopEdit");
                break;
            case "StopEditingBoard" when player == m_writer:
                m_writer = null;
                Tell("StopEdit");
                break;
        }
    }

    private void Write(MessageWriter writer, Player reader)
    {
        foreach (var text in World.Save.Board)
            writer.Text(text);
        writer.Text(WriterFor(reader));
    }

    /// <summary>
    /// The original told everyone the account of the player who is writing. The game only compares it with its own, and an empty text
    /// means that it may write. So nobody needs to hear about someone else's account.
    /// </summary>
    private string WriterFor(Player reader) => !IsTaken || m_writer == reader ? string.Empty : "someone else";

    private void Tell(string name, Action<MessageWriter, Player>? writeValues = null)
    {
        m_readers.RemoveWhere(reader => !reader.Body.IsInWorld);
        foreach (var reader in m_readers)
            Answer(reader, name, message => writeValues?.Invoke(message, reader));
    }
}

/// <summary>A cat that is in several places at once, until someone talks to it.</summary>
internal sealed class QuantumCat(World world, Npc npc, Interaction details) : Service(world, npc)
{
    private readonly HashSet<Player> m_witnesses = [];

    private int m_place = world.Random.Pick(details.Paths);

    internal override void Receive(Player player, string command, MessageReader values)
    {
        switch (command)
        {
            case "InitializeClient":
                m_witnesses.Add(player);
                Show(player);
                break;
            case "MoveQuantumObject":
                m_place = World.Random.Pick([.. details.Paths.Where(path => path != m_place)]);
                m_witnesses.RemoveWhere(witness => !witness.Body.IsInWorld);
                foreach (var witness in m_witnesses)
                    Show(witness);
                break;
        }
    }

    private void Show(Player player)
    {
        Answer(player, "CreateDecoy", message => message.Int32(m_place));
        Answer(player, "UpdateNpcPathById", message => message.Int32(m_place));
    }
}
