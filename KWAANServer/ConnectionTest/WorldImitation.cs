using System.IO.Compression;
using KwaanGame;
using KwaanWorld;
using uLink;
using uLobby;
using UnityEngine;
using Network = uLink.Network;
using NetworkPlayer = uLink.NetworkPlayer;
using NetworkView = uLink.NetworkView;

namespace ConnectionTest;

/// <summary>
/// Joins a world through the same steps as the game's "GameManager" object, so the world can be checked without it.
/// </summary>
internal sealed class WorldImitation : uLink.MonoBehaviour
{
    private const string WrongVersion = "57";

    private static readonly TimeSpan s_visitLength = TimeSpan.FromSeconds(2);

    /// <summary>Where the second player swings.</summary>
    private static readonly Vector3 s_swing = new(-4300, 1800, 0);

    /// <summary>What else the game can be told to create, and whether it wants to know more about it.</summary>
    private static readonly string[] s_thingNames =
    [
        "RemoteCrit", "RemoteCritObject", "RemoteGlyph", "RemoteBrik", "RemotePaash", "RemoteTreasure", "RemoteCollectable", "RemoteItem",
        "RemoteMeditationZone", "RemoteUpgrade", "RemoteNpc", "RemoteFlower", "RemotePainting", "RemoteIdeaPattern", "RemotePhysicBlock",
        "RemoteMovingObject", "RemoteTrigger", "RemoteRespawn",
    ];

    private static WorldImitation s_instance;

    private readonly List<string> m_order = [];
    private readonly List<NetworkPlayer> m_others = [];
    private int m_swings;
    private readonly List<(string Name, int Number, int FirstValue)> m_things = [];
    private NetworkConnectionError? m_refusal;
    private bool m_connected;
    private GameWorldData m_data;
    private CharacterData m_character;
    private DateTime m_clock;
    private int m_phase;
    private ImitatedPlayer m_player;
    private int m_drawnCells = -1;

    /// <summary>The same settings that the game makes when it starts.</summary>
    internal static void UseGameSettings()
    {
        Network.config.localIP = Program.Host;
        Network.maxManualViewIDs = 1000;
        Network.minimumAllocatableViewIDs = 50000;
        AddCreator<ImitatedPlayer>("LocalDwaal");
        AddCreator<OtherPlayer>("RemoteDwaal");
        AddCreator<ImitatedTree>("RemoteKwaan");
        foreach (var name in s_thingNames)
            AddCreator<Thing>(name);
    }

    /// <param name="startVisitor">Makes a second player come and go. Leave it out to skip those checks.</param>
    /// <param name="checkInside">More to check while the player is in the world.</param>
    /// <param name="expectedObjects">How many objects there are, if that can be known.</param>
    internal static bool Visit(
        AccountID account, int port, TimeSpan limit, Action startVisitor = null, Func<bool> checkInside = null, Func<int> expectedObjects = null)
    {
        var world = Create();
        var passed = world.Check(account, port, limit, expectedObjects);
        if (passed && startVisitor != null)
            passed = world.CheckVisitor(startVisitor, limit);
        if (checkInside != null)
            passed &= checkInside();
        world.Leave();
        return passed;
    }

    /// <summary>What the second player does.</summary>
    /// <param name="needsCompany">Whether another player should be there.</param>
    internal static bool VisitShortly(AccountID account, int port, bool needsCompany = true)
    {
        var world = Create();
        var limit = TimeSpan.FromSeconds(8);
        world.Join(account, port, limit);
        Program.Loop(() => world.m_player != null, limit);
        var nextSwing = DateTime.UtcNow;
        Program.Loop(() =>
        {
            // As often as the game does while the character swings, and just as carelessly.
            if (world.m_player != null && DateTime.UtcNow >= nextSwing)
            {
                nextSwing = DateTime.UtcNow.AddSeconds(0.1);
                world.m_player.networkView.UnreliableRPC("MoveOok", uLink.RPCMode.Server, s_swing, Vector3.zero, s_swing);
            }
            return false;
        }, s_visitLength);
        var isRight = needsCompany ? world.m_others.Count > 0 : world.m_player != null;
        world.Leave();
        return isRight;
    }

    // The game puts its main object in place just after connecting, so do the same here.
    private static WorldImitation Create()
    {
        var gameObject = new GameObject("GameManager");
        gameObject.AddComponent<NetworkView>();
        return s_instance = gameObject.AddComponent<WorldImitation>();
    }

    /// <summary>Tells uLink how to make an object that has the given name on the other side.</summary>
    private static void AddCreator<T>(string name) where T : UnityEngine.MonoBehaviour =>
        NetworkInstantiator.Add(name, (_, args, info) =>
        {
            var gameObject = new GameObject(name);
            var view = gameObject.AddComponent<NetworkView>();
            view.stateSynchronization = uLink.NetworkStateSynchronization.Off;
            args.SetupNetworkView(view);
            gameObject.AddComponent<T>();
            NetworkInstantiatorUtility.BroadcastOnNetworkInstantiate(view, info);
            return view;
        }, view => UnityEngine.Object.Destroy(view.gameObject));

    private static bool Near(Vector3 position, System.Numerics.Vector3 expected) =>
        (position - new Vector3(expected.X, expected.Y, expected.Z)).sqrMagnitude < 1f;

    private void Join(AccountID account, int port, TimeSpan limit)
    {
        Network.Connect(Program.Host, port, string.Empty, account, KwaanConstants.GAME_VERSION);
        Program.Loop(() => m_connected, limit);
        networkView.SetManualViewID(KwaanConstants.GAME_MANAGER_NETWORK_ID);
    }

    private void Leave()
    {
        Network.Disconnect();
        Program.Loop(() => Network.status == uLink.NetworkStatus.Disconnected, TimeSpan.FromSeconds(2));
        Destroy(gameObject);
        Program.Loop(() => false, TimeSpan.FromMilliseconds(100));
    }

    private bool Check(AccountID account, int port, TimeSpan limit, Func<int> expectedObjects)
    {
        void WaitFor(Func<bool> done) => Program.Loop(done, limit);

        Network.Connect(Program.Host, port, string.Empty, account, WrongVersion);
        WaitFor(() => m_refusal != null || m_connected);
        var passed = Program.Check("world refuses a different game version", m_refusal == NetworkConnectionError.IncompatibleVersions && !m_connected);

        Join(account, port, limit);
        passed &= Program.Check("world lets the right version in", m_connected);
        if (!m_connected)
            return false;

        WaitFor(() => m_drawnCells >= 0);
        passed &= Program.Check("world state arrives before the request to load the level",
            m_order.IndexOf("state") >= 0 && m_order.IndexOf("state") < m_order.IndexOf("load"));
        passed &= Program.Check("world state is readable", m_data is { TaazId: >= 1 and <= 10, KwaanHealth: >= 0 and <= 4, RitualLevels.Count: 4, Storages.Count: 3 }
                && Settings.Current.Constructions.All.All(kind => m_data.GetUpgradeProgressById(kind.Id) != null));
        passed &= Program.Check("character is readable, and at the beginning of its first story",
            m_character is { Name: GameImitation.Name, Level: 1 } && m_character.GetQuestProgress(101) != null);
        passed &= Program.Check("clock is the world's local time",
            Math.Abs((m_clock - DateTime.Now).TotalSeconds) < limit.TotalSeconds + 5);
        passed &= Program.Check("a phase from 1 to 6 starts before the request to load the level",
            m_phase is >= 1 and <= 6 && m_order.IndexOf("phase") < m_order.IndexOf("load"));
        passed &= Program.Check("player appears where the first story begins, before the tree's drawing",
            m_player != null && Near(m_player.transform.position, Settings.Current.Mysteries[0].Spawn!.Value)
            && m_order.IndexOf("player") < m_order.IndexOf("drawing"));
        passed &= Program.Check("every step of joining happens exactly once",
            m_order.Count(step => step == "load") == 1 && m_order.Count(step => step == "player") == 1 && m_order.Count(step => step == "drawing") == 1);
        passed &= Program.Check("tree's drawing can be unpacked", m_drawnCells > 1000);
        passed &= CheckThings(expectedObjects);
        if (m_player == null)
            return false;

        m_player.networkView.RPC("Teleport", uLink.RPCMode.Server, 1);
        WaitFor(() => m_player.LastDoor != null);
        passed &= Program.Check("door 1 leads outside the home", m_player.LastDoor is { } door && Near(door, Settings.Current.Doors[1].Position));

        m_player.networkView.RPC("Kill", uLink.RPCMode.Server, 2);
        WaitFor(() => m_player.LastRespawn != null);
        passed &= Program.Check("dying brings the player back above place 2",
            m_player.LastRespawn is { } place && Near(place, Settings.Current.Respawns[2].Position + new System.Numerics.Vector3(0, 10, 0)));
        return passed;
    }

    private bool CheckThings(Func<int> expectedObjects)
    {
        Program.Print("client", string.Join(", ", m_things.CountBy(thing => thing.Name).Select(pair => $"{pair.Value} {pair.Key}")));
        const int playerAndTree = 2;
        var passed = Program.Check("every object has a number of its own", m_things.Select(thing => thing.Number).Distinct().Count() == m_things.Count);
        if (expectedObjects != null)
        {
            // Something may have appeared in the world just now, and the message about it is still on its way.
            Program.Loop(() => m_things.Count + playerAndTree == expectedObjects(), TimeSpan.FromSeconds(5));
            passed &= Program.Check("no object is missing", m_things.Count + playerAndTree == expectedObjects());
        }
        passed &= Program.Check("all characters, buildings, platforms and switches are there",
            HasAll("RemoteNpc", Settings.Current.Npcs.All) && HasAll("RemoteUpgrade", Settings.Current.Constructions.All)
            && HasAll("RemoteMovingObject", Settings.Current.MovingObjects.All) && HasAll("RemoteTrigger", Settings.Current.Triggers.All));
        return passed;

        bool HasAll(string name, IEnumerable<IHasId> kinds) =>
            m_things.Where(thing => thing.Name == name).Select(thing => thing.FirstValue).Order().SequenceEqual(kinds.Select(kind => kind.Id).Order());
    }

    private bool CheckVisitor(Action startVisitor, TimeSpan limit)
    {
        // Someone may be playing on the server at the same time.
        var before = m_others.Count;
        startVisitor();
        Program.Loop(() => m_others.Count > before, limit + limit);
        var passed = Program.Check("a second player appears as someone else", m_others.Count == before + 1 && !m_others.Contains(Network.player));
        Program.Loop(() => m_others.Count == before, limit + s_visitLength);
        passed &= Program.Check("the second player's swinging could be seen", m_swings > 0);
        return passed & Program.Check("the second player disappears after leaving", m_others.Count == before);
    }

    private void uLink_OnConnectedToServer(System.Net.IPEndPoint server) => m_connected = true;

    private void uLink_OnFailedToConnect(NetworkConnectionError error) => m_refusal = error;

    [RPC]
    private void SetServerData(string serverName, int gmtTime) { }

    [RPC]
    private void SynchronizeClock(long tick) => m_clock = new DateTime(tick);

    [RPC]
    private void SynchronizeClockSeed(int seed) { }

    [RPC]
    private void SynchronizeGameData(uLink.BitStream stream)
    {
        m_order.Add("state");
        m_data = new GameWorldData();
        m_data.Deserialize(stream);
    }

    [RPC]
    private void SynchronizePlayerData(uLink.BitStream stream)
    {
        m_character = new CharacterData();
        m_character.Deserialize(stream);
    }

    [RPC]
    private void LoadGameLevel()
    {
        m_order.Add("load");
        networkView.RPC("OnGameLevelLoaded", uLink.RPCMode.Server);
    }

    [RPC]
    private void OnPhaseStarted(byte phase, int phaseSinceStart, bool newDay)
    {
        m_order.Add("phase");
        m_phase = phase;
    }

    [RPC]
    private void OnPhaseFinished(byte phase, bool newDay) { }

    private sealed class ImitatedPlayer : uLink.MonoBehaviour
    {
        internal Vector3? LastDoor { get; private set; }

        internal Vector3? LastRespawn { get; private set; }

        private void uLink_OnNetworkInstantiate(uLink.NetworkMessageInfo info)
        {
            s_instance.m_order.Add("player");
            s_instance.m_player = this;
        }

        [RPC]
        private void AfterTeleport(Vector3 position, byte cutscene) => LastDoor = position;

        [RPC]
        private void Respawn(Vector3 position) => LastRespawn = position;
    }

    private sealed class OtherPlayer : uLink.MonoBehaviour
    {
        private NetworkPlayer m_owner;

        private void uLink_OnNetworkInstantiate(uLink.NetworkMessageInfo info)
        {
            m_owner = networkView.owner;
            s_instance.m_others.Add(m_owner);
        }

        private void OnDestroy() => s_instance.m_others.Remove(m_owner);

        [RPC]
        private void MoveOok(Vector3 position, Vector3 velocity, Vector3 anchor)
        {
            if ((position - s_swing).sqrMagnitude < 1f && (anchor - s_swing).sqrMagnitude < 1f)
                s_instance.m_swings++;
        }
    }

    private sealed class Thing : uLink.MonoBehaviour
    {
        private void uLink_OnNetworkInstantiate(uLink.NetworkMessageInfo info)
        {
            // Not all of them have a value.
            var hasValue = info.networkView.initialData is { bytesRemaining: >= sizeof(int) };
            s_instance.m_things.Add((gameObject.name, info.networkView.viewID.id, hasValue ? info.networkView.initialData.ReadInt32() : 0));
        }
    }

    private sealed class ImitatedTree : uLink.MonoBehaviour
    {
        private void uLink_OnNetworkInstantiate(uLink.NetworkMessageInfo info) => networkView.RPC("OnInstantiated", info.sender);

        [RPC]
        private void SynchronizeState(uLink.BitStream stream, uLink.NetworkMessageInfo info) { }

        [RPC]
        private void SynchronizeCanvas(uLink.BitStream stream, uLink.NetworkMessageInfo info)
        {
            var width = stream.ReadInt32();
            var height = stream.ReadInt32();
            var columns = -stream.ReadInt32() + stream.ReadInt32() + 1;
            var rows = -stream.ReadInt32() + stream.ReadInt32() + 1;
            using var cells = new MemoryStream();
            using (var zlib = new ZLibStream(new MemoryStream(stream.ReadBytes()), CompressionMode.Decompress))
                zlib.CopyTo(cells);
            s_instance.m_order.Add("drawing");
            if (width == 512 && height == 1024 && cells.Length == columns * rows)
                s_instance.m_drawnCells = cells.ToArray().Count(cell => cell != 0);
        }
    }
}
