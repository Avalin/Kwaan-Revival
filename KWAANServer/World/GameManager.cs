using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>The game's main object. Messages about the world as a whole go to and from it.</summary>
internal sealed class GameManager(World world) : IReceiver
{
    internal const ushort Number = 1;

    /// <summary>
    /// While loading, the game looks up the player's current quest and the colours of the sky,
    /// so it needs the state and the phase before the request to load the level.
    /// </summary>
    internal void SendState(Player player, string worldName)
    {
        world.Call(player, Number, "SetServerData", values => values.Text(worldName).Int32(world.TimeZone));
        world.Call(player, Number, "SynchronizeClock", values => values.Int64(world.LocalTime.Ticks));
        world.Call(player, Number, "SynchronizeClockSeed", values => values.Int32(0));
        world.Call(player, Number, "SynchronizeGameData", WriteState);
        player.Send();
        world.Call(player, Number, "OnPhaseStarted",
            values => values.Byte((byte)world.Calendar.Phase).Int32(world.Save.PhasesSinceStart).Flag(false));
        world.Call(player, Number, "LoadGameLevel");
    }

    /// <summary>Sends the parts of the world's state that have no message of their own, such as Kwaan's mood.</summary>
    internal void SendStateToEveryone()
    {
        foreach (var player in world.InformedPlayers)
            SendState(player);
    }

    internal void SendState(Player player) => world.Call(player, Number, "SynchronizeGameData", WriteState);

    internal void TellPhaseEnds(int phase, bool newDay)
    {
        foreach (var player in world.InformedPlayers)
            world.Call(player, Number, "OnPhaseFinished", values => values.Byte((byte)phase).Flag(newDay));
    }

    internal void TellPhaseStarts(int phase, bool newDay)
    {
        foreach (var player in world.InformedPlayers)
        {
            world.Call(player, Number, "OnPhaseStarted",
                values => values.Byte((byte)phase).Int32(world.Save.PhasesSinceStart).Flag(newDay));
        }
    }

    public void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "AddToServerStorage":
                world.Storages.Put(player, values.Int32(), values.Int32());
                break;
            case "RemoveFromServerStorage":
                world.Storages.Take(player, values.Int32(), values.Int32());
                break;
            case "ResetPollutionLevel":
                world.Zones.OpenNest(values.Int32());
                break;

            // Only the player's game knows these two. We see everything else ourselves.
            case "ProgressQuest" when (QuestType)values.Int32() is var type and (QuestType.Exploration or QuestType.CollectCustom):
                world.Quests.Progress(player, type, values.Int32());
                break;
            case "ProgressQuest":
                break;
            default:
                world.LogUnknown(this, name);
                break;
        }
    }

    /// <summary>The order is described in Research/WORLD-PROTOCOL.md.</summary>
    private void WriteState(MessageWriter writer)
    {
        const byte creature = 0;
        const byte collectable = 1;

        var save = world.Save;
        writer.Int32(save.Taaz);
        writer.Int32(save.RitualDemands.Count);
        foreach (var step in save.RitualDemands)
        {
            writer.Int32(step.Count);
            foreach (var demand in step)
                writer.Int32(demand.Id).Byte((byte)demand.Amount).Byte(demand.IsCollectable ? collectable : creature);
        }
        writer.Int32(save.Maana).Int32(save.Collectable).Int32(save.Health).Int32(save.Height).Int32(save.RitualStep);
        writer.Int32(save.Storages.Count);
        foreach (var (number, items) in save.Storages)
        {
            writer.Int32(number).Int32(items.Count);
            foreach (var item in items)
                writer.Int32(item);
        }
        writer.Int32(save.Constructions.Count);
        foreach (var construction in save.Constructions)
            construction.Write(writer);
        foreach (var text in save.Board)
            writer.Text(text);
    }
}
