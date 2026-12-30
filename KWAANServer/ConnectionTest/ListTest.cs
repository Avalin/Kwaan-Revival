using System.Text.RegularExpressions;
using KwaanServer;
using KwaanWorld;
using uLobby;

namespace ConnectionTest;

/// <summary>
/// Visits a world in someone else's list. Two of the real server programs run for that, as if they were on two computers. The game's
/// library talks to the list, which passes everything on to the world.
/// </summary>
internal static class ListTest
{
    private const int Port = 6940;
    private const string WorldName = "Berlin";
    private const string WorldText = "Be nice to grubs";
    private const string FriendsName = "Indie";

    internal static bool Run()
    {
        var limit = TimeSpan.FromSeconds(10);
        var account = new AccountID("76561190000001233"); // Both are too small for a real Steam account.
        var friend = new AccountID("76561190000001234");

        Program.Print("client", "A world in the list of another server:");
        using var list = new RunningServer(new ServerConfig { Address = Program.Host, Port = Port, HasOtherWorlds = true, HasOwnWorld = false });
        using var world = new RunningServer(new ServerConfig { List = $"{Program.Host}:{Port}", World = new WorldOptions { Name = WorldName, Text = WorldText } });

        var passed = Program.Check("the owner of the list is asked about a new world", list.Says($"type: allow-world {WorldName}"));
        passed &= Program.Check("the owner allows it by its name", list.Type($"allow-world {WorldName}", "is in the list now, on port") && world.Says("Your world is in the list"));
        var worldPort = int.Parse(Regex.Match(list.Lines.First(line => line.Contains("on port") && line.Contains(WorldName)), @"on port (\d+)").Groups[1].Value);

        passed &= new GameImitation(account, WorldName, WorldText).SignIn(Port, limit);
        passed &= new GameImitation(friend, WorldName, WorldText, FriendsName).SignIn(Port, limit);
        passed &= WorldImitation.Visit(account, worldPort, limit, startVisitor: () => Program.StartVisitor(friend, worldPort), checkInside: () =>
            Program.Check("the lobby turns away a character that is playing in the other world", new GameImitation(account).IsTurnedAway(Port, limit)));
        passed &= Program.Check("the Dwaal is back at the list", list.Says($"is back from \"{WorldName}\""));

        using (var relay = new Relay(Port + 30, worldPort))
        {
            Program.InBackground = relay.Tick;
            passed &= Program.Check("a player with a bad connection gets in", WorldImitation.VisitShortly(friend, Port + 30, needsCompany: false) && relay.Lost > 0);
            Program.InBackground = () => { };
        }

        passed &= Program.Check("the world never hears a Steam number", !world.Contains(friend.ToString()) && list.Contains(friend.ToString()));
        passed &= Program.Check("the other server saves and stops", world.Stop());
        passed &= Program.Check("the list notices that the world is gone", list.Says($"The connection to the world \"{WorldName}\" has ended"));
        passed &= Program.Check("the list saves and stops", list.Stop());
        passed &= Program.Check("no window shows trouble", list.Lines.Concat(world.Lines).All(line => !line.Contains("Something went wrong") && !line.Contains("Could not")));
        return passed;
    }
}
