using KwaanNetwork;

namespace KwaanWorld;

/// <summary>The numbers are the game's.</summary>
internal enum ChatEvent
{
    Joined = 1,
    Left = 2,
}

internal sealed class Chat(World world) : IReceiver
{
    internal const ushort Number = 4;

    // The game's own text box allows fewer.
    private const int MaxLength = 200;

    private const int GlobalPrice = 1;

    public void Receive(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "Send" when IsUsable(values.Text(), out var text):
                world.CallEveryone(Number, "Receive", message => message.Text(text).Text(player.Character.Name));
                break;

            // Meant for all worlds at once. Without a list there is only this one, but the coin is still spent.
            case "SendGlobal" when IsUsable(values.Text(), out var text) && player.Character.Paash >= GlobalPrice:
                player.Character.Paash -= GlobalPrice;
                player.Send();
                var signal = $"{player.Character.Name}> {text}";
                ShowSignal(signal, world.Options.Name);
                world.SignalSent(signal);
                break;
        }
    }

    /// <summary>Something that the server itself says to everyone.</summary>
    internal void Announce(string text) => ShowSignal(text, world.Options.Name);

    internal void ShowSignal(string text, string from) => world.CallEveryone(Number, "ReceiveGlobal", message => message.Text(text).Text(from));

    internal void Tell(ChatEvent what, Player who) =>
        world.CallEveryone(Number, "ReceiveEvent", message => message.Text(who.Character.Name).Int32((int)what), except: who);

    private static bool IsUsable(string text, out string usable)
    {
        usable = text.Trim();
        return usable.Length is > 0 and <= MaxLength && !usable.Any(char.IsControl);
    }
}
