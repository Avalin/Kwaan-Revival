using KwaanWorld;
using uGameDB;
using uLobby;

namespace ConnectionTest;

/// <summary>Goes through the same sign-in steps as the game.</summary>
internal sealed class GameImitation(AccountID account, string expectedWorldName = "", string expectedWorldText = "", string name = GameImitation.Name)
{
    internal const string Name = "Tester";

    // The list is only readable while connected, so keep the last one seen.
    private List<string[]> m_servers = [];

    /// <param name="largeName">A far too long name to try first. It does not fit into one packet, and the lobby should refuse it.</param>
    internal bool SignIn(int port, TimeSpan limit, string largeName = null)
    {
        var replies = Connect(port, limit, largeName, finished: replies =>
        {
            ReadServers();
            return replies.ClockReceived && m_servers.Count > 0;
        });

        var passed = Program.Check("connected, and told that there is no character yet", replies.NoCharacterReceived);
        passed &= Program.Check("new character came back with the right name", replies.CharacterName == name);
        passed &= Program.Check("lobby clock received after the character", replies.ClockReceived);
        passed &= Program.Check("server list has one entry with the right data", m_servers is [[var worldName, _, _, _, _, _, _, var text]] && worldName == expectedWorldName && text == expectedWorldText);
        return passed;
    }

    /// <summary>While this account's character is playing, the lobby must not let it in a second time.</summary>
    internal bool IsTurnedAway(int port, TimeSpan limit)
    {
        var replies = Connect(port, limit, largeName: null, replies => replies.WasTurnedAway || replies.CharacterName != null);
        return replies.WasTurnedAway && replies.CharacterName == null;
    }

    /// <summary>The game shows that it cannot connect when the lobby says goodbye.</summary>
    internal bool IsSentAway(int port, TimeSpan limit)
    {
        var wasConnected = false;
        var replies = Connect(port, limit, largeName: null, _ =>
        {
            wasConnected |= Lobby.isConnected;
            return wasConnected && Lobby.connectionStatus == LobbyConnectionStatus.Disconnected;
        });
        return wasConnected && Lobby.connectionStatus == LobbyConnectionStatus.Disconnected && replies is { CharacterName: null, NoCharacterReceived: false };
    }

    /// <summary>Asks for a new character with a name that the server's owner has not allowed, and waits. The game shows nothing then.</summary>
    /// <param name="allow">What the owner does once they see the question. Returns whether that has happened. It must not wait for it.</param>
    /// <returns>Whether the player gets the character by pressing the button again.</returns>
    internal bool GetsInLater(int port, TimeSpan limit, Func<bool> allow)
    {
        var isAllowed = false;
        var replies = Connect(port, limit, largeName: null, replies =>
        {
            if (replies.NoCharacterReceived && !isAllowed && allow())
            {
                isAllowed = true;
                Lobby.RPC(LobbyMessageFlags.TypeUnsafe, "CreateCharacter", LobbyPeer.lobby, account, name);
            }
            return replies.CharacterName != null;
        });
        return isAllowed && replies.CharacterName == name;
    }

    /// <summary>The character that already belongs to this account.</summary>
    internal string FindCharacter(int port, TimeSpan limit) =>
        Connect(port, limit, largeName: null, replies => replies.WasTurnedAway || replies.CharacterName != null).CharacterName;

    /// <summary>Connects, asks for the character, waits for the answers and disconnects.</summary>
    private Replies Connect(int port, TimeSpan limit, string largeName, Func<Replies, bool> finished)
    {
        var replies = new UnityEngine.GameObject("Game").AddComponent<Replies>();
        replies.Account = account;
        replies.WantedName = name;
        Lobby.OnConnectedHandler load = () =>
        {
            if (largeName != null)
                Lobby.RPC(LobbyMessageFlags.TypeUnsafe, "CreateCharacter", LobbyPeer.lobby, account, largeName);
            Lobby.RPC(LobbyMessageFlags.TypeUnsafe, "LoadCharacter", LobbyPeer.lobby, account);
        };
        Lobby.OnFailedToConnectHandler report = reason => Program.Print("client", $"Could not connect: {reason}. Is the server running?");
        Lobby.AddListener(replies);
        Lobby.OnConnected += load;
        Lobby.OnFailedToConnect += report;
        Lobby.ConnectAsClient(Program.Host, port);

        Program.Loop(() => finished(replies), limit);

        Lobby.Disconnect();
        Program.Loop(() => Lobby.connectionStatus == LobbyConnectionStatus.Disconnected, TimeSpan.FromSeconds(2));
        Lobby.OnConnected -= load;
        Lobby.OnFailedToConnect -= report;
        Lobby.RemoveListener(replies);
        return replies;
    }

    private void ReadServers()
    {
        if (!Lobby.isConnected)
            return;
        m_servers = ServerRegistry.GetServers().Select(server =>
        {
            var data = server.data;
            return new[]
            {
                data.ReadString(), $"{data.ReadInt32()}", $"{data.ReadInt32()}", $"{data.ReadInt32()}",
                $"{data.ReadInt32()}", $"{data.ReadInt32()}", $"{data.ReadInt32()}", data.ReadString(),
            };
        }).ToList();
    }

    /// <summary>The answers the game listens for.</summary>
    private sealed class Replies : UnityEngine.MonoBehaviour
    {
        internal AccountID Account { get; set; }

        internal string WantedName { get; set; }

        internal bool ClockReceived { get; private set; }

        internal bool NoCharacterReceived { get; private set; }

        internal string CharacterName { get; private set; }

        internal bool WasTurnedAway { get; private set; }

        [UnityEngine.RPC]
        private void OnPlayerAlreadyConnected(LobbyMessageInfo info) => WasTurnedAway = true;

        [UnityEngine.RPC]
        private void OnSyncMasterClock(long tick, LobbyMessageInfo info) =>
            // Like the game, ignore a clock that comes before the character.
            ClockReceived = CharacterName != null && Math.Abs((new DateTime(tick) - DateTime.UtcNow).TotalSeconds) < 10;

        [UnityEngine.RPC]
        private void OnLoadCharacterFailed(RequestError error, LobbyMessageInfo info)
        {
            NoCharacterReceived = error == RequestError.NotFound;
            Lobby.RPC(LobbyMessageFlags.TypeUnsafe, "CreateCharacter", LobbyPeer.lobby, Account, WantedName);
        }

        [UnityEngine.RPC]
        private void OnLoadCharacterSucceeded(uLink.BitStream stream, LobbyMessageInfo info)
        {
            var character = new CharacterData();
            character.Deserialize(stream);
            CharacterName = character.Name;
        }
    }
}
