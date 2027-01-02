using System.Diagnostics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>What the server list shows about the world.</summary>
public sealed record WorldSummary(int Players, int TimeZone, int Taaz, int Health, int Height, int RitualStep, string Text);

/// <summary>
/// Connects players to the <see cref="World"/>: lets them in, passes messages in both directions, and saves.
/// Everything runs inside <see cref="Tick"/>, so call that often and always from the same thread.
/// </summary>
public sealed class WorldServer : IDisposable
{
    internal const string GameVersion = "58";

    private const string FileName = "world";

    // The game must have loaded its main scene before it can receive anything, and it does not say when.
    private const int SceneLoadTime = 2_000;

    // How long a refused player has to read why, before we say goodbye. With a bad connection it can take longer to arrive.
    private const int RefusalTime = 1_000;
    private const int MaxRefusalTime = 10_000;

    private const int SaveInterval = 30_000;

    // How long players have to read that the world has ended.
    private const int GoodbyeTime = 20_000;

    private readonly Entrance m_entrance;
    private readonly WorldOptions m_options;
    private readonly SaveFolder m_folder;
    private readonly ICharacterSource m_characters;
    private readonly Action<string> m_log;
    private readonly Stopwatch m_clock = Stopwatch.StartNew();
    private readonly Dictionary<Connection, Player> m_players = [];
    private readonly Dictionary<Player, Connection> m_connections = [];
    private readonly Dictionary<Connection, long> m_refused = [];

    /// <summary>Whose character is on its way.</summary>
    private readonly HashSet<Connection> m_expected = [];

    /// <summary>For everyone who has loaded the level.</summary>
    private readonly Dictionary<Connection, LineReport> m_lines = [];

    private ushort m_lastPlayerNumber;
    private long m_nextSave = SaveInterval;
    private bool m_mustSave;
    private long? m_end;

    /// <exception cref="InvalidDataException">The saved world is damaged.</exception>
    public WorldServer(
        Transport transport, WorldOptions options, SaveFolder folder, ICharacterSource characters, Action<string> log)
    {
        m_options = options;
        m_folder = folder;
        m_characters = characters;
        m_log = log;
        m_entrance = transport.AddEntrance("uLink 1.5.6", pingInterval: 3_000, timeout: 30_000);
        m_entrance.ContentReceived += Receive;
        m_entrance.Closed += (connection, _) => Leave(connection);

        World = CreateWorld(folder.Load<WorldSave>(FileName) ?? new WorldSave());
    }

    /// <summary>Someone has paid to say something to all worlds. This one has shown it already.</summary>
    public event Action<string>? SignalSent;

    public WorldSummary Summary => new(
        m_players.Count, World.TimeZone, World.Save.Taaz, World.Save.Health, World.Save.Height, World.Save.RitualStep,
        m_options.Text.Length > 0 ? m_options.Text : World.Save.Board[0]);

    /// <summary>The names of everyone who is here.</summary>
    public IEnumerable<string> Players => m_players.Values.Select(player => player.ToString());

    internal World World { get; private set; }

    private long Now => m_clock.ElapsedMilliseconds;

    /// <summary>Someone whose connection broke counts until we notice, which takes half a minute.</summary>
    public bool IsPlaying(string account) => m_players.Values.Any(player => player.Account == account);

    /// <summary>Sends everyone away and saves.</summary>
    public void Dispose()
    {
        foreach (var connection in m_players.Keys.ToArray())
            m_entrance.Disconnect(connection);
        Save();
    }

    /// <summary>Shows what someone in another world has paid for.</summary>
    /// <param name="world">Its name.</param>
    public void ShowSignal(string text, string world) => World.Chat.ShowSignal(text, world);

    public void Tick()
    {
        World.Tick(Now, DateTime.UtcNow);

        foreach (var player in m_players.Values)
        {
            if (player.Step == JoinStep.LoadingScene && Now - player.JoinedAt >= SceneLoadTime)
            {
                World.Prepare(player);
                m_log($"Asked {player}'s game to load the level");
            }
        }
        foreach (var (connection, refusedAt) in m_refused)
        {
            if (Now - refusedAt >= (connection.HasEverything ? RefusalTime : MaxRefusalTime))
                m_entrance.Disconnect(connection); // This also removes it from the list.
        }
        foreach (var (connection, line) in m_lines)
        {
            if (line.FindTrouble(Now) is { } trouble)
                m_log($"{m_players[connection]} has a bad connection: {trouble}");
        }
        if (World.HasEnded)
        {
            EndWorld();
        }
        else if (Now >= m_nextSave)
        {
            m_nextSave = Now + SaveInterval;
            if (m_players.Count > 0 || m_mustSave)
                Save();
        }
    }

    /// <summary>Closes the connection of this player, if they are here.</summary>
    /// <param name="reason">Comes after the name in the server's window.</param>
    public void SendAway(string account, string reason)
    {
        foreach (var (connection, player) in m_players)
        {
            if (player.Account != account)
                continue;
            m_log($"{player} {reason}");
            m_entrance.Disconnect(connection);
            return;
        }
    }

    private World CreateWorld(WorldSave save)
    {
        var timeZone = (int)Math.Round(TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalHours);
        return new World(save, m_options, timeZone, DateTime.UtcNow, Send, m_log)
        {
            SignalSent = text => SignalSent?.Invoke(text),
        };
    }

    /// <summary>Gives everyone time to read what happened. Then the next world begins, and the old one is kept.</summary>
    private void EndWorld()
    {
        if (m_end == null)
        {
            m_end = Now + (m_players.Count > 0 ? GoodbyeTime : 0);
            World.Chat.Announce("Kwaan is dead. A new world begins in a moment. Please start the game again.");
        }
        if (Now < m_end)
            return;

        foreach (var connection in m_players.Keys.Concat(m_refused.Keys).ToArray())
            m_entrance.Disconnect(connection);
        if (!Save())
        {
            m_end = Now + SaveInterval; // The old world must not get lost, so try again later.
            return;
        }
        var path = m_folder.SetAside(FileName, "Old worlds", $"{FileName} until {World.LocalTime:yyyy-MM-dd}");
        m_log($"Nobody saved Kwaan, so a new world begins. The old one is in {path}");
        m_end = null;
        m_clock.Restart();
        m_nextSave = SaveInterval;
        World = CreateWorld(new WorldSave());
    }

    /// <summary>Returns whether it worked. If not, it is tried again soon.</summary>
    private bool Save()
    {
        try
        {
            World.PrepareSave();
            m_folder.Save(FileName, World.Save);
            m_characters.Save();
            m_mustSave = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            m_mustSave = true;
            m_log($"Could not save: {exception.Message}");
        }
        return !m_mustSave;
    }

    private void Send(Player player, byte[] message, bool mayGetLost)
    {
        if (mayGetLost)
            m_entrance.SendUnreliably(m_connections[player], message);
        else
            m_entrance.Send(m_connections[player], message);
    }

    private void Receive(Connection connection, byte[] content)
    {
        try
        {
            Read(connection, content);
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            // A mistake in the answer to one player should not end the world for everyone.
            m_log($"Something went wrong: {exception}");
        }
    }

    private void Read(Connection connection, byte[] content)
    {
        var message = new ReceivedMessage(content);
        if (!message.IsForServer)
            return;
        if (m_players.TryGetValue(connection, out var player))
            Receive(player, message);
        else if (message.System == SystemMessage.Join && !m_refused.ContainsKey(connection) && !m_expected.Contains(connection))
            Join(connection, message.Values);
    }

    private void Receive(Player player, ReceivedMessage message)
    {
        if (player.Step == JoinStep.LoadingLevel && message is { ObjectNumber: GameManager.Number, Name: "OnGameLevelLoaded" })
        {
            World.Enter(player);
            m_lines.Add(m_connections[player], new LineReport(m_connections[player], Now));
            m_log($"{player} is in the world");
        }
        else
        {
            World.Receive(player, message.ObjectNumber, message.Name, message.Values);
        }
    }

    private void Join(Connection connection, MessageReader values)
    {
        const int tooManyPlayers = 17;
        const int wrongVersion = 64;
        const int notAllowed = 81;

        var arrivedAt = Now;
        values.UInt16(); // How many object numbers the game would like. It never uses them, so it gets none.
        var account = values.Text();
        if (values.Text() != GameVersion)
        {
            Refuse(connection, wrongVersion, $"Refused a game that is not version {GameVersion}");
            return;
        }
        SendAway(account, "joins again"); // The lobby lets nobody in twice, but a game that was still in its server list could join here.
        m_expected.Add(connection);
        m_characters.Fetch(account, connection.Address.Address, character =>
        {
            if (!m_expected.Remove(connection))
            {
                if (character != null)
                    m_characters.Return(account); // Gone already.
            }
            else if (character == null)
            {
                Refuse(connection, notAllowed);
            }
            else if (m_players.Count >= m_options.MaxPlayers || m_end != null)
            {
                Refuse(connection, tooManyPlayers, $"Refused {character.Name}: the world is {(m_end == null ? "full" : "about to end")}");
                m_characters.Return(account);
            }
            else
            {
                LetIn(connection, account, character, arrivedAt);
            }
        });
    }

    private void LetIn(Connection connection, string account, Character character, long arrivedAt)
    {
        connection.IsTrusted = true;
        var player = new Player(World, NextPlayerNumber(), account, character, arrivedAt);
        m_players.Add(connection, player);
        m_connections.Add(player, connection);
        m_log($"{player} joined");
        m_entrance.Send(connection, WorldMessage.ToEveryone(SystemMessage.Welcome)
            .UInt16(player.Number).ShortNumber(0).Int64(arrivedAt).Int64(Now).ToArray());
    }

    private void Refuse(Connection connection, int reason, string? text = null)
    {
        if (text != null)
            m_log(text);
        m_refused.Add(connection, Now);
        m_entrance.Send(connection, WorldMessage.ToEveryone(SystemMessage.Refused).Int32(reason).ToArray());
    }

    private void Leave(Connection connection)
    {
        m_refused.Remove(connection);
        m_expected.Remove(connection);
        if (!m_players.Remove(connection, out var player))
            return;
        World.Leave(player);
        m_connections.Remove(player);
        m_log($"{player} left");
        if (m_lines.Remove(connection, out var line) && line.Summary is { } summary)
            m_log($"{player}'s connection: {summary}");
        m_characters.Return(player.Account);
        Save();
    }

    // 0 means "nobody" and the highest number is the server.
    private ushort NextPlayerNumber()
    {
        do
            m_lastPlayerNumber = m_lastPlayerNumber == WorldObject.Server - 1 ? (ushort)1 : (ushort)(m_lastPlayerNumber + 1);
        while (m_players.Values.Any(player => player.Number == m_lastPlayerNumber));
        return m_lastPlayerNumber;
    }
}
