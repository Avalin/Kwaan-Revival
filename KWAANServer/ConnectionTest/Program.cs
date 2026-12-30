using System.Diagnostics;
using uLobby;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ConnectionTest;

/// <summary>
/// Checks the server without the game. It uses the original network libraries, exactly as the game does,
/// so a PASS means that they understand our server.
/// </summary>
internal static class Program
{
    internal const string Host = "127.0.0.1";

    private const string VisitorArgument = "visitor";
    private const string BadConnectionArgument = "bad-connection";
    private const string ServerArgument = "server";
    private const string ListArgument = "list";

    /// <summary>Runs all the time while waiting for something.</summary>
    internal static Action InBackground { get; set; } = () => { };

    private static int Main(string[] args)
    {
        Debug.Output = (level, text) => Print(level, text);
        Lobby.config.localIP = Host;
        WorldImitation.UseGameSettings();
        try
        {
            if (args is [VisitorArgument, var visitor, var port])
                return WorldImitation.VisitShortly(new AccountID(visitor), int.Parse(port)) ? 0 : 1;

            // Bad luck differs every time, so this makes it possible to run only the bad connection, many times at once.
            if (args is [BadConnectionArgument, var firstPort])
            {
                BadNetworkTest.Port = int.Parse(firstPort);
                return BadNetworkTest.Run() ? 0 : 1;
            }

            // The three parts use different ports, so they can also run at the same time.
            if (args is [ServerArgument])
                return CheckRunningServer() ? 0 : 1;
            if (args is [ListArgument])
                return ListTest.Run() ? 0 : 1;

            var passed = BadNetworkTest.Run();
            passed &= CheckRunningServer();
            return passed & ListTest.Run() ? 0 : 1;
        }
        finally
        {
            StandInLoop.Quit();
        }
    }

    private static bool CheckRunningServer()
    {
        var limit = TimeSpan.FromSeconds(8);
        const int port = RunningServer.Port;
        const string friendsName = "Indie";

        Print("client", "Now the server program, which takes no new players unless its owner allows them:");
        using var server = new RunningServer();
        var account = new AccountID("76561190000001233"); // Both are too small for a real Steam account.
        var friend = new AccountID("76561190000001234");
        var stranger = new AccountID("local-player");
        var passed = Check("the lobby sends someone without a Steam number away", new GameImitation(stranger).IsSentAway(port, limit));
        passed &= Check("the owner allows a name before its player comes", server.Type($"allow {GameImitation.Name}", $"{GameImitation.Name} can join now"));
        passed &= new GameImitation(account, RunningServer.Name, RunningServer.Text).SignIn(port, limit);
        passed &= Check("someone new gets in as soon as the owner allows the name", new GameImitation(friend, name: friendsName).GetsInLater(port, limit, () =>
            server.Lines.Any(line => line.Contains($"type: allow {friendsName}")) && server.Type($"allow {friendsName}", $"{friendsName} can join now")));
        passed &= WorldImitation.Visit(account, port, limit, startVisitor: () => StartVisitor(friend, port), checkInside: () =>
            Check("the lobby turns away a character that is playing already", new GameImitation(account).IsTurnedAway(port, limit)));
        passed &= Check("the same character can come back after leaving", new GameImitation(account).FindCharacter(port, limit) == GameImitation.Name);
        BadNetworkTest.Port = port + 5;
        passed &= BadNetworkTest.RunWithoutConfirmation(friend.ToString(), port, friendsName);
        passed &= Check("the owner can block someone", server.Type("block " + friendsName, "cannot join any more"));
        passed &= Check("the lobby sends someone who is blocked away", new GameImitation(friend).IsSentAway(port, limit));
        passed &= Check("the server saves and stops when its owner types \"stop\"", server.Stop());
        passed &= Check("the server's window shows no trouble", !server.Lines.Any(line => line.Contains("Something went wrong") || line.Contains("Could not")));
        return passed;
    }

    /// <summary>Runs the libraries until <paramref name="finished"/>, but not longer than <paramref name="limit"/>.</summary>
    internal static void Loop(Func<bool> finished, TimeSpan limit)
    {
        var end = DateTime.UtcNow + limit;
        while (!finished() && DateTime.UtcNow < end)
        {
            InBackground();
            StandInLoop.Tick();
            Thread.Sleep(10);
        }
    }

    internal static bool Check(string what, bool ok)
    {
        Print("client", $"{(ok ? "PASS" : "FAIL")}  {what}");
        return ok;
    }

    internal static void Print(string who, string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{who}] {text}");

    /// <summary>A second player needs a program of its own, because the original library can only be one player at a time.</summary>
    internal static void StartVisitor(AccountID account, int port)
    {
        var start = new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location, VisitorArgument, account.ToString(), port.ToString()]) { RedirectStandardOutput = true };
        var visitor = Process.Start(start)!;
        visitor.OutputDataReceived += (_, _) => { }; // Its messages would only get mixed up with ours.
        visitor.BeginOutputReadLine();
    }
}
