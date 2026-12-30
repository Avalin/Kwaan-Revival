namespace KwaanServer;

/// <summary>Makes the config.xml with which every game finds this server, also the one of the server's owner.</summary>
internal static class GameFiles
{
    internal const string ConfigName = "config.xml";

    private const string FolderName = "For all players";

    /// <summary>Makes the file. It is the same for everyone, because the game itself sends the player's Steam number.</summary>
    /// <param name="folder">Where the server keeps its files.</param>
    /// <param name="host">Where the games find the server.</param>
    /// <param name="reach">From where that address works. The file says so if it does not work from everywhere.</param>
    /// <returns>The path of the file.</returns>
    internal static string Write(string folder, string host, int port, Reach reach)
    {
        var directory = Directory.CreateDirectory(Path.Combine(folder, FolderName)).FullName;
        var limit = reach switch
        {
            Reach.ThisComputer => "ONLY FOR THIS COMPUTER: with 127.0.0.1, nobody else can join.",
            Reach.PrivateNetwork => $"ONLY FOR YOUR PRIVATE NETWORK, such as Tailscale: {host} does not work for anyone else.",
            Reach.HomeNetwork => $"""
                ONLY FOR YOUR HOME NETWORK: {host} does not work from anywhere else.
                     For friends who live elsewhere, write your public address after "address =" in {ServerConfig.FileName}
                     and start the server again. Then it writes that address into this file.
                """,
            _ => "This address works from everywhere, if the owner's router forwards the port.",
        };
        var path = Path.Combine(directory, ConfigName);
        File.WriteAllText(path, $"""
            <!-- The way to a KWAAN server, the same for everyone. This file belongs next to Kwaan.exe. Delete it to undo that. -->
            <!-- {limit} -->
            <!-- To play on another server, change the address and the port here. -->
            <config noDatabase="true">
            	<masterHost value="{host}"/>
            	<masterPort value="{port}"/>
            </config>

            """.ReplaceLineEndings());
        File.WriteAllText(Path.Combine(directory, "How to join.txt"), """
            🌳 You are invited to a KWAAN server!

            1. 📂 In Steam, right-click KWAAN in your library, then choose "Manage" and "Browse local files".
            2. 📄 Copy the file "config.xml" into that folder, next to Kwaan.exe.
            3. 🎮 Start KWAAN in Steam and choose a name for your Dwaal.

            🤔 Nothing happens when you press "Create"?
               Someone else has that name already, or the server's owner has to let you in first.

            🔌 "Unable to connect to master server"?
               The server is off or cannot be reached. Start the game again to try once more.

            👤 Your Dwaal belongs to your Steam account.
            ↩️ The file changes nothing else in the game. Delete it to undo everything.

            """.ReplaceLineEndings());
        return path;
    }
}
