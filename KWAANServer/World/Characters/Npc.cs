using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>One of the characters that live around Kwaan. The game itself knows where they stand and what they say.</summary>
internal sealed class Npc(World world, NpcKind kind) : WorldObject(world, ObjectNames.Npc, Vector3.Zero)
{
    // The game counts what a story changes. This number stands for what the character normally does.
    private const int Usual = -1;

    private readonly Dictionary<string, Service?> m_services = [];

    internal int Id => kind.Id;

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "OnInstantiated":
                break;
            case "EvaluateInteraction":
                var number = NumberFor(player);
                Call(player, "SetInteraction", message => message.Int32(number));
                break;
            case "OnDialogClosed":
                World.Quests.Progress(player, QuestType.SpeakNpc, kind.Id);
                break;
            case "SendInteractionCommand":
                Use(player, values.Text(), values.Int32(), values);
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal override void StartPhase()
    {
        foreach (var service in m_services.Values)
            service?.StartPhase();
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(kind.Id);

    /// <summary>What the character does for this player right now, which depends on the player's story.</summary>
    private int NumberFor(Player player)
    {
        var story = World.Quests.StoryOf(player.Character)?.Id;
        var quest = World.Quests.CurrentQuest(player.Character);
        return Array.FindIndex(World.Settings.Scenarios,
            scenario => scenario.Npc == kind.Id && scenario.Mystery == story && scenario.Matches(quest));
    }

    private void Use(Player player, string command, int number, MessageReader values)
    {
        if (number != Usual && number != NumberFor(player))
            return;
        var interaction = number == Usual
            ? World.Settings.Taaz[World.Save.Taaz].Npcs.GetValueOrDefault(kind.Id, kind.Interaction ?? string.Empty)
            : World.Settings.Scenarios[number].Interaction;
        if (interaction == null || !World.Settings.Interactions.TryGetValue(interaction, out var details))
            return;
        if (!m_services.TryGetValue(interaction, out var service))
            m_services.Add(interaction, service = Service.Create(World, this, details));
        service?.Receive(player, command, values);
    }
}
