using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>Something that players set off with an item, such as a fireplace, or something that such a thing opens.</summary>
internal sealed class Trigger(World world, TriggerKind kind) : WorldObject(world, ObjectNames.Trigger, kind.Position)
{
    // One of them is reset by the game itself, once by every player's game that shows it.
    private const int ShortestTime = 5_000;

    private long m_startedAt;

    internal bool IsActive { get; private set; }

    public override void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "GiveItem":
                var item = values.Int32();
                if (!IsActive && item == kind.Item && (kind.Taaz == 0 || kind.Taaz == World.Save.Taaz) && player.TryTakeItems([item]))
                {
                    World.Log($"{player} set off: {kind.Name}");
                    Switch();
                }
                break;
            case "OnClientTrigger":
                if (IsActive && kind.UntriggerAfter == 0 && World.Now - m_startedAt >= ShortestTime)
                    Switch();
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal override void Greet(Player player)
    {
        if (IsActive)
            Call(player, "OnServerTrigger");
    }

    internal override void Tick()
    {
        if (IsActive && kind.UntriggerAfter > 0 && World.Now - m_startedAt >= kind.UntriggerAfter * 1000)
            Switch();
        if (kind.Activators.Length == 0)
            return;
        var isPowered = World.Objects.OfType<Trigger>().Where(other => kind.Activators.Contains(other.Id)).All(other => other.IsActive);
        if (!IsActive && isPowered || IsActive && !isPowered && kind.EndsWithActivators)
            Switch();
    }

    protected override void WriteData(MessageWriter writer) => writer.Int32(kind.Id);

    private int Id => kind.Id;

    private void Switch()
    {
        IsActive = !IsActive;
        m_startedAt = World.Now;
        CallEveryone("OnServerTrigger");
    }
}
