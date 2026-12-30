using System.Globalization;
using System.Net;
using System.Net.Sockets;
using KwaanGame;
using KwaanList;
using KwaanWorld;

namespace KwaanServer;

/// <summary>What the owner of the server can change, in a short text file with another one that explains it.</summary>
internal sealed record ServerConfig
{
    internal const string FileName = "server_config.txt";
    internal const string SetupFolder = "Setup";
    internal const string ExplanationName = "Settings explained.txt";

    /// <summary>Whether Dwaals that are not on the list may join.</summary>
    internal bool TakesNewPlayers { get; init; } = true;

    /// <summary>Where people find the server over the internet: a public address or a name that leads to it. May be empty.</summary>
    internal string Address { get; init; } = string.Empty;

    /// <summary>The first five digits of the game's number at Steam.</summary>
    internal const int UsualPort = 33679;

    internal int Port { get; init; } = UsualPort;

    /// <summary>The server whose list this world is in: an address and maybe a port. Empty if people come here directly.</summary>
    internal string List { get; init; } = string.Empty;

    /// <summary>Whether worlds of other people can be in our list.</summary>
    internal bool HasOtherWorlds { get; init; }

    /// <summary>Whether there is a world on this server.</summary>
    internal bool HasOwnWorld { get; init; } = true;

    internal WorldOptions World { get; init; } = new();

    /// <summary>Reads the file, or makes one with the usual values if there is none.</summary>
    /// <exception cref="InvalidDataException">Something in the file cannot be right. The message says what and in which line.</exception>
    internal static ServerConfig LoadOrCreate(string path)
    {
        if (File.Exists(path))
            return Parse(File.ReadAllLines(path));
        var config = new ServerConfig();
        File.WriteAllText(path, config.ToText());
        return config;
    }

    /// <exception cref="InvalidDataException">Something cannot be right.</exception>
    internal static ServerConfig Parse(IEnumerable<string> lines)
    {
        var values = new Values(lines);
        var usual = new ServerConfig();
        var list = values.Text("list", usual.List, IsList, "an address such as 203.0.113.5 or kwaan.example.com, or empty. If the list has another port "
            + $"than {UsualPort}, it comes after a colon, such as 203.0.113.5:12345");
        var hasOtherWorlds = values.Choice("other-worlds", usual.HasOtherWorlds, "no", "yes");
        if (list.Length > 0 && hasOtherWorlds)
            throw new InvalidDataException($"{FileName}: a server can only be in someone else's list or have worlds in its own. Empty \"list\", or write \"other-worlds = no\".");
        var hasOwnWorld = values.Choice("own-world", usual.HasOwnWorld, "no", "yes");
        if (!hasOwnWorld && !hasOtherWorlds)
            throw new InvalidDataException($"{FileName}: \"own-world = no\" only makes sense together with \"other-worlds = yes\".");
        var config = new ServerConfig
        {
            TakesNewPlayers = values.Choice("new-players", usual.TakesNewPlayers, "no", "yes"),
            Address = values.Text("address", usual.Address, IsAddress, "an address such as 203.0.113.5 or kwaan.example.com, without a port. "
                + "For Tailscale, use this computer's number there, which begins with 100"),
            Port = values.Number("port", usual.Port, 1, ushort.MaxValue - (hasOtherWorlds ? WorldList.MaxWorlds : 0)),
            List = list,
            HasOtherWorlds = hasOtherWorlds,
            HasOwnWorld = hasOwnWorld,
            World = new WorldOptions
            {
                Name = values.Text("name", usual.World.Name, text => text.Length is > 0 and <= WorldNames.MaxLength && (list.Length == 0 || WorldNames.IsName(text)),
                    list.Length == 0 ? "1 to 30 characters" : $"1 to {WorldNames.MaxLength} characters, not begin with #, and not end with \"blocked\""),
                Text = values.Text("text", usual.World.Text, text => text.Length <= 300, "at most 300 characters"),
                MaxPlayers = values.Number("max-players", usual.World.MaxPlayers, 1, 50),
                StartsOverWhenDead = values.Choice("when-kwaan-dies", usual.World.StartsOverWhenDead, "looks-dead", "new-world"),
                DaysUntilSadder = values.Number("days-until-sadder", usual.World.DaysUntilSadder, 0, 1000),
                CountsDaysOff = values.Choice("sad-while-server-is-off", usual.World.CountsDaysOff, "no", "yes"),
                RotSpeed = values.Number("rot-speed", usual.World.RotSpeed, 0, 1000),
                CanDanceAlone = values.Choice("dance-alone", usual.World.CanDanceAlone, "no", "yes"),
                HasLaunchDayBranches = values.Choice("tree", usual.World.HasLaunchDayBranches, "bare", "launch-day"),
                GravityRoomHeight = values.Number("gravity-room-level", usual.World.GravityRoomHeight, 0, 51),
            },
        };
        values.ExpectNothingElse();
        return config;
    }

    /// <summary>Only the settings, so that they are easy to find. <see cref="Explanation"/> goes into a file of its own.</summary>
    internal string ToText() => $"""
        # What each setting does: see "{ExplanationName}" in the folder "{SetupFolder}"

        name = {World.Name}
        text = {World.Text}
        max-players = {World.MaxPlayers}

        new-players = {(TakesNewPlayers ? "yes" : "no")}
        address = {Address}
        port = {Port}

        list = {List}
        other-worlds = {(HasOtherWorlds ? "yes" : "no")}
        own-world = {(HasOwnWorld ? "yes" : "no")}

        days-until-sadder = {World.DaysUntilSadder}
        sad-while-server-is-off = {(World.CountsDaysOff ? "yes" : "no")}
        when-kwaan-dies = {(World.StartsOverWhenDead ? "new-world" : "looks-dead")}
        rot-speed = {World.RotSpeed}
        dance-alone = {(World.CanDanceAlone ? "yes" : "no")}
        gravity-room-level = {World.GravityRoomHeight}
        tree = {(World.HasLaunchDayBranches ? "launch-day" : "bare")}

        """.ReplaceLineEndings();

    /// <summary>What every setting does. It shows the usual values.</summary>
    internal static string Explanation => $"""
        THE SETTINGS OF YOUR KWAAN SERVER

        Change what comes after a "=" in {FileName}, save it, and start the server again.
        This file only explains them and shows the usual values. Changing it does nothing.


        WHAT PLAYERS SEE

        name = Kwaan
            The name in the game's server list.

        text =
            Your rules or a greeting in the server list. If it is empty, the game shows the first note of the village board.

        max-players = 20
            How many can play in your world at once, from 1 to 50.


        WHO CAN JOIN

        new-players = yes
            yes    Everyone who has your address can join.
            no     Only the Dwaals in {PlayerList.FileName} can join. Everyone who has joined before is in there.

        address =
            From where people can reach you:
            (empty)            Only from your home network.
            203.0.113.5        From the internet. Use your own public address, which you find by searching for "what is my IP".
            100.101.102.103    Only from your Tailscale network. Use this computer's number there. It begins with 100.
            127.0.0.1          Only from this computer.

        port = {UsualPort}
            For the internet, your router has to forward this port to this computer, as UDP. Tailscale does not need that.


        TOGETHER WITH THE WORLDS OF OTHER PEOPLE

        list =
            Puts your world into the list of another server. Enter its address, such as 203.0.113.5.
            If its port is not {UsualPort}, add it: 203.0.113.5:12345. The owner of that server has to allow your world once.
            Then everyone joins through that server, you too. The Dwaals on this server wait until this is empty again.

        other-worlds = no
            With yes, worlds of other people can be in the list of your server. You allow each of them by its name.
            For the internet, your router then has to forward all ports from {UsualPort} to {UsualPort + WorldList.MaxWorlds}, as UDP.

        own-world = yes
            With no, this server has no world of its own, only a list with those of other people.


        HOW FORGIVING THE WORLD IS

        days-until-sadder = 1
            After how many days without the first step of the ritual Kwaan gets sadder. 0 means never.

        sad-while-server-is-off = yes
            Whether days also count while the server is off.

        when-kwaan-dies = looks-dead
            looks-dead    He only looks dead. The first step of the ritual brings him back.
            new-world     If nobody saves him for a whole day, a new world begins. Everyone keeps their Dwaal,
                          and the old world goes to the folder "Old worlds" in "Save".

        rot-speed = 100
            How fast items rot, in percent. 50 is half as fast, and 0 means never.

        dance-alone = no
            The third step of the ritual needs two players, as in the original. With yes, one player can hire enough dancers.

        gravity-room-level = 25
            From which level of Kwaan on the Gravity room can be reached, from 0 to 50. 51 means never.


        ONLY FOR A NEW WORLD

        tree = launch-day
            launch-day    Kwaan has the branches that players had painted on one of Ankama's servers by the day after the launch.
            bare          Kwaan is a trunk without branches, as every world was at its start.

        """.ReplaceLineEndings();

    /// <summary>Where the list is that this world should be in.</summary>
    internal (string Address, int Port) ListAddress =>
        List.IndexOf(':') is var colon and >= 0 ? (List[..colon], int.Parse(List[(colon + 1)..], CultureInfo.InvariantCulture)) : (List, UsualPort);

    private static bool IsList(string text)
    {
        if (text.Length == 0)
            return true;
        var parts = text.Split(':');
        return parts[0].Length > 0 && IsHost(parts[0]) && parts.Length <= 2
            && (parts.Length == 1 || (int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= ushort.MaxValue));
    }

    /// <summary>
    /// A name in Tailscale is not possible here, because the server would not notice that it should stay away from the internet.
    /// </summary>
    private static bool IsAddress(string text) => text.Length == 0 || (IsHost(text) && !text.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase));

    private static bool IsHost(string text) =>
        (IPAddress.TryParse(text, out var address)
            ? address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == text && !address.Equals(IPAddress.Any)
            : Uri.CheckHostName(text) == UriHostNameType.Dns && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') && text.Any(char.IsAsciiLetter));

    /// <summary>The lines of the file. Every setting may be missing, but none may be wrong, unknown or there twice.</summary>
    private sealed class Values
    {
        private readonly Dictionary<string, (string Text, int Line)> m_values = [];

        internal Values(IEnumerable<string> lines)
        {
            foreach (var (index, line) in lines.Index())
            {
                var text = line.Trim();
                if (text.Length == 0 || text.StartsWith('#'))
                    continue;
                var separator = text.IndexOf('=');
                if (separator < 0)
                    throw Wrong(index + 1, "a setting looks like \"name = Kwaan\"");
                var name = text[..separator].Trim().ToLowerInvariant();
                if (!m_values.TryAdd(name, (text[(separator + 1)..].Trim(), index + 1)))
                    throw Wrong(index + 1, $"\"{name}\" is there twice");
            }
        }

        internal string Text(string name, string usual, Func<string, bool> isRight, string expected)
        {
            if (!m_values.Remove(name, out var value))
                value = (usual, 0);
            if (isRight(value.Text) && !value.Text.Any(char.IsControl))
                return value.Text;
            throw Wrong(value.Line, $"\"{name}\" should be {expected}");
        }

        internal int Number(string name, int usual, int least, int most)
        {
            var text = Text(name, usual.ToString(CultureInfo.InvariantCulture), text => Read(text) is { } number && number >= least && number <= most,
                $"a whole number from {least} to {most}");
            return Read(text)!.Value;

            static int? Read(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
        }

        /// <summary>One of two words. Returns whether it is the second one.</summary>
        internal bool Choice(string name, bool usual, string first, string second)
        {
            var text = Text(name, usual ? second : first, text => Is(text, first) || Is(text, second), $"\"{first}\" or \"{second}\"");
            return Is(text, second);

            static bool Is(string text, string word) => text.Equals(word, StringComparison.OrdinalIgnoreCase);
        }

        internal void ExpectNothingElse()
        {
            foreach (var (name, value) in m_values)
                throw Wrong(value.Line, $"there is no setting \"{name}\"");
        }

        private static InvalidDataException Wrong(int line, string what) => new($"{FileName}, line {line}: {what}.");
    }
}
