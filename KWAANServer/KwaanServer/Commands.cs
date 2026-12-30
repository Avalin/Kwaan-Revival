using System.Globalization;
using KwaanGame;

namespace KwaanServer;

/// <summary>What can be typed into the server's window.</summary>
internal sealed class Commands(ServerWindow window, IRunningServer server, CancellationTokenSource stop)
{
    internal void Tick()
    {
        while (window.TryGetCommand(out var line))
        {
            var parts = line.Split(' ', 2, StringSplitOptions.TrimEntries);
            Run(parts[0].ToLowerInvariant(), parts.ElementAtOrDefault(1) ?? string.Empty);
        }
    }

    private void Run(string command, string value)
    {
        switch (command)
        {
            case "":
                break;
            case "allow":
            case "block":
                SetAllowed(value, isAllowed: command == "allow");
                break;
            case "players":
                ShowPlayers();
                break;
            case "stop":
                stop.Cancel();
                break;
            case "worlds" when server.List != null:
                ShowWorlds(server.List.Waiting.ToArray());
                break;
            case "allow-world" or "block-world" when server.List != null:
                SetWorldAllowed(value, isAllowed: command == "allow-world");
                break;
            case "forget-world" when server.List != null:
                Print(server.List.ForgetWorld(value)
                    ? $"Someone else can use the name \"{value}\" now. To let a world with that name in, type: allow-world {value}"
                    : $"There was no world \"{value}\" in your list.");
                break;
            case "restore" when server.List != null:
                Restore(value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                break;
            default:
                ShowHelp();
                break;
        }
    }

    private void ShowHelp()
    {
        Print("allow NAME          lets a Dwaal in, also one that does not exist yet.");
        Print("block NAME          sends a Dwaal away and does not let it in again.");
        Print("players             shows who is here.");
        if (server.List != null)
        {
            Print("worlds              shows the worlds in your list, and those that wait for you to allow them.");
            Print("allow-world NAME    lets the world of someone else into your list.");
            Print("block-world NAME    takes a world out of your list.");
            Print("forget-world NAME   lets someone else use the name of a world.");
            Print("restore NAME DATE   makes a Dwaal what it was at the beginning of a day, such as 2027-01-31.");
        }
        Print("stop                saves and stops the server. Closing the window does the same.");
    }

    private void ShowPlayers()
    {
        var worlds = server.Players.Where(world => world.Players.Length > 0).ToArray();
        if (worlds.Length == 0)
            Print("Nobody is here.");
        foreach (var (world, players) in worlds)
            Print($"{players.Length} {(server.List == null ? "here" : $"in \"{world}\"")}: {string.Join(", ", players)}");
    }

    private void ShowWorlds(string[] waiting)
    {
        foreach (var (world, players) in server.Players)
            Print($"\"{world}\" is in the list. Players: {players.Length}");
        foreach (var world in waiting)
            Print($"\"{world}\" is waiting. If you trust its owner, type: allow-world {world}");
        if (!server.Players.Any() && waiting.Length == 0)
            Print("There are no worlds.");
    }

    private void SetAllowed(string name, bool isAllowed)
    {
        if (!PlayerList.IsName(name))
        {
            Print("Type the name of a Dwaal behind that. A name has 4 to 20 letters and digits.");
            return;
        }
        var isKnown = server.SetAllowed(name, isAllowed);
        Print((isAllowed, isKnown) switch
        {
            (true, false) => $"{name} can join now. Whoever makes a Dwaal with that name first gets it.",
            (true, _) => $"{name} can join.",
            _ => $"{name} cannot join any more.",
        });
    }

    private void SetWorldAllowed(string name, bool isAllowed)
    {
        if (!WorldNames.IsName(name))
        {
            Print("Type the name of a world behind that.");
            return;
        }
        var isConnected = server.List!.SetWorldAllowed(name, isAllowed);
        Print((isAllowed, isConnected) switch
        {
            (true, false) => $"\"{name}\" can be in your list, but it is not connected right now.",
            (true, _) => $"\"{name}\" can be in your list.",
            _ => $"\"{name}\" cannot be in your list any more.",
        });
    }

    private void Restore(string[] values)
    {
        try
        {
            Print(values.Length == 2 && DateOnly.TryParseExact(values[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? server.List!.Restore(values[0], day)
                : "Type the name of a Dwaal and a day behind that, for example: restore Indie 2027-01-31");
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Print(exception.Message);
        }
    }

    private void Print(string text) => window.Print("server", text);
}
