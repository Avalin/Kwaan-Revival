using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>
/// The game world: everything in it and the rules it follows. It knows players, but not how messages reach them.
/// Rules that the original server kept to itself are guesses. They are marked with "Guess" where they are written down.
/// </summary>
internal sealed class World
{
    // The original server started here. Lower numbers are fixed ones or belong to the game.
    private const ushort FirstObjectNumber = 51_000;

    // Objects do not need more than this, and it saves work.
    private const int ObjectTickInterval = 100;

    private readonly Action<Player, byte[], bool> m_send;
    private readonly Action<string> m_log;
    private readonly List<Player> m_players = [];
    private readonly List<Player> m_loadingPlayers = [];
    private readonly List<WorldObject> m_objects = [];
    private readonly Dictionary<ushort, IReceiver> m_receivers = [];
    private readonly PriorityQueue<Action, long> m_planned = new();
    private readonly HashSet<string> m_unknownMessages = [];

    private ushort m_lastObjectNumber = FirstObjectNumber - 1;
    private long m_nextObjectTick;

    /// <param name="options">What the owner of the server decided.</param>
    /// <param name="send">Sends a message to one player. The last value says whether it may get lost on the way.</param>
    /// <param name="timeZone">Hours from UTC. A new day starts at midnight there.</param>
    internal World(WorldSave save, WorldOptions options, int timeZone, DateTime time, Action<Player, byte[], bool> send, Action<string> log)
    {
        Save = save;
        Options = options;
        TimeZone = timeZone;
        Time = time;
        m_send = send;
        m_log = log;

        GameManager = new GameManager(this);
        Calendar = new Calendar(this);
        Maana = new MaanaPool(this);
        Chat = new Chat(this);
        Zones = new Zones(this);
        Items = new DroppedItems(this);
        Creatures = new Herd(this);
        Flowers = new Flowers(this);
        Quests = new Quests(this);
        Rituals = new Rituals(this);
        Storages = new Storages(this);
        AddReceiver(GameManager.Number, GameManager);
        AddReceiver(Chat.Number, Chat);

        Tree = Add(new Tree(this));
        Tree.Start();
        Constructions = new Constructions(this);
        foreach (var kind in Settings.Npcs.All)
            Add(new Npc(this, kind));
        foreach (var kind in Settings.Triggers.All)
            Add(new Trigger(this, kind));
        foreach (var kind in Settings.MovingObjects.All)
            Add(new MovingObject(this, kind));
        foreach (var place in Settings.Respawns.All)
            Add(new RespawnBooth(this, place));
        Block.AddAll(this);
        Painting.AddAll(this);
        Flowers.Start();
        Creatures.Start();
        Items.Start();
        Supplies = new Supplies(this);
        GravityRoom = new GravityRoom(this);
        Calendar.Start();
    }

    internal static Settings Settings => Settings.Current;

    internal WorldSave Save { get; }

    internal WorldOptions Options { get; }

    /// <summary>Passes a player's message on to the other worlds.</summary>
    internal Action<string> SignalSent { get; init; } = _ => { };

    /// <summary>Nobody saved Kwaan, and the owner of the server wants a new world then.</summary>
    internal bool HasEnded { get; set; }

    internal int TimeZone { get; }

    internal Random Random { get; } = new();

    /// <summary>Milliseconds since the server started.</summary>
    internal long Now { get; private set; }

    /// <summary>UTC.</summary>
    internal DateTime Time { get; private set; }

    internal DateTime LocalTime => Time.AddHours(TimeZone);

    /// <summary>Everyone who has loaded the level.</summary>
    internal IReadOnlyList<Player> Players => m_players;

    /// <summary>Everyone who knows the current phase, and so must hear about the next one.</summary>
    internal IEnumerable<Player> InformedPlayers => m_players.Concat(m_loadingPlayers);

    internal IReadOnlyList<WorldObject> Objects => m_objects;

    internal GameManager GameManager { get; }

    internal Calendar Calendar { get; }

    internal MaanaPool Maana { get; }

    internal Chat Chat { get; }

    internal Zones Zones { get; }

    internal DroppedItems Items { get; }

    internal Herd Creatures { get; }

    internal Flowers Flowers { get; }

    internal Quests Quests { get; }

    internal Rituals Rituals { get; }

    internal Storages Storages { get; }

    internal Constructions Constructions { get; }

    internal Supplies Supplies { get; }

    internal GravityRoom GravityRoom { get; }

    internal Tree Tree { get; }

    internal void Tick(long now, DateTime time)
    {
        Now = now;
        Time = time;
        Calendar.Tick();
        while (m_planned.TryPeek(out var action, out var at) && at <= Now)
        {
            m_planned.Dequeue();
            Try(action);
        }
        if (Now < m_nextObjectTick)
            return;
        m_nextObjectTick = Now + ObjectTickInterval;
        ForEachObject(worldObject => worldObject.Tick());
        Try(Rituals.Tick);
        Try(Quests.Tick);
        Try(GravityRoom.Tick);
    }

    /// <summary>The day that has just begun is already in the calendar.</summary>
    /// <param name="daysPassed">Since the day before it in the calendar.</param>
    internal void StartDay(int daysPassed)
    {
        Try(ChangeTaaz);
        Try(() => Rituals.StartDay(daysPassed));
        Try(Constructions.StartDay);
        Try(Supplies.StartDay);

        // Everyone gets the new Taaz's story.
        foreach (var player in InformedPlayers)
        {
            Quests.BeginStory(player.Character);
            player.Send();
        }
    }

    internal void StartPhase()
    {
        ForEachObject(worldObject => worldObject.StartPhase());
        Try(Creatures.StartPhase);
        Try(Supplies.Refill);
        Try(GravityRoom.PlaceStash);
    }

    /// <summary>Does something later. It must check for itself whether it still makes sense by then.</summary>
    internal void After(TimeSpan delay, Action action) => m_planned.Enqueue(action, Now + (long)delay.TotalMilliseconds);

    internal void Receive(Player player, ushort objectNumber, string name, MessageReader values)
    {
        // The object may just have disappeared, so an unknown number is nothing special.
        if (player.Step == JoinStep.InWorld && m_receivers.TryGetValue(objectNumber, out var receiver))
            receiver.Receive(player, name, values);
    }

    /// <summary>Tells the player's game what it needs to know for loading the level.</summary>
    internal void Prepare(Player player)
    {
        m_loadingPlayers.Add(player);
        player.Step = JoinStep.LoadingLevel;
        Quests.BeginStory(player.Character);
        GameManager.SendState(player, Options.Name);
    }

    /// <summary>The player's game has loaded the level, so show it everything.</summary>
    internal void Enter(Player player)
    {
        m_loadingPlayers.Remove(player);
        GameManager.SendState(player); // Something may have changed meanwhile.

        var existing = WorldMessage.ToPlayer(player.Number, SystemMessage.ExistingObjects).ShortNumber(m_objects.Count);
        foreach (var worldObject in m_objects)
        {
            var appearance = worldObject.Appearance();
            existing.ShortNumber(appearance.Length).Bytes(appearance);
        }
        m_send(player, existing.ToArray(), false);

        player.Step = JoinStep.InWorld;
        m_players.Add(player);
        player.Body = Add(new PlayerObject(this, player));
        player.Body.Enter();
        foreach (var worldObject in m_objects)
            worldObject.Greet(player);
        Zones.Greet(player);
        Rituals.Greet(player);
        Chat.Tell(ChatEvent.Joined, player);
    }

    internal void Leave(Player player)
    {
        m_loadingPlayers.Remove(player);
        if (!m_players.Remove(player))
            return;
        player.Body.Leave();
        Forget(player.Body);
        foreach (var someone in m_players)
            m_send(someone, WorldMessage.ToEveryone(SystemMessage.RemovePlayersObjects).UInt16(player.Number).ToArray(), false);
        Chat.Tell(ChatEvent.Left, player);
    }

    internal T Add<T>(T worldObject) where T : WorldObject
    {
        do
            m_lastObjectNumber = m_lastObjectNumber == ushort.MaxValue ? FirstObjectNumber : (ushort)(m_lastObjectNumber + 1);
        while (m_receivers.ContainsKey(m_lastObjectNumber));
        worldObject.Number = m_lastObjectNumber;
        m_objects.Add(worldObject);
        AddReceiver(worldObject.Number, worldObject);
        var appearance = worldObject.Appearance();
        foreach (var player in m_players)
            m_send(player, appearance, false);
        return worldObject;
    }

    internal void Remove(WorldObject worldObject)
    {
        if (!worldObject.IsInWorld)
            return;
        var message = WorldMessage.ObjectDisappears(worldObject.Number).ToArray();
        Forget(worldObject);
        foreach (var player in m_players)
            m_send(player, message, false);
    }

    /// <summary>Calls one of the game's own methods on an object in that player's game.</summary>
    /// <param name="mayGetLost">For what is out of date a moment later. Then nothing that comes after it has to wait if it gets lost.</param>
    internal void Call(Player player, ushort objectNumber, string name, Action<MessageWriter>? writeValues = null, bool mayGetLost = false)
    {
        var message = WorldMessage.ToPlayer(player.Number, objectNumber, name, Now);
        writeValues?.Invoke(message);
        m_send(player, message.ToArray(), mayGetLost);
    }

    internal void CallEveryone(
        ushort objectNumber, string name, Action<MessageWriter>? writeValues = null, Player? except = null, bool mayGetLost = false)
    {
        foreach (var player in m_players)
        {
            if (player != except)
                Call(player, objectNumber, name, writeValues, mayGetLost);
        }
    }

    /// <summary>Puts what only lives in objects into <see cref="Save"/>.</summary>
    internal void PrepareSave()
    {
        Items.Save(Save);
        Creatures.Save(Save);
        Tree.Save(Save);
        Flowers.Save(Save);
        Painting.SaveAll(this);
    }

    internal void Log(string text) => m_log(text);

    /// <summary>Says once which of the game's messages have no answer.</summary>
    internal void LogUnknown(object receiver, string name)
    {
        const int maxNames = 200;
        if (m_unknownMessages.Count < maxNames && name.Length < 50 && name.All(char.IsAsciiLetterOrDigit) && m_unknownMessages.Add(name))
            m_log($"The game sent \"{name}\" to {receiver.GetType().Name}, which has no answer for it");
    }

    /// <summary>Another one every day, among those for which Kwaan is tall enough.</summary>
    private void ChangeTaaz()
    {
        Save.Taaz = Random.Pick([.. Settings.Taaz.All.Where(taaz => taaz.MinHeight <= Save.Height && taaz.Id != Save.Taaz)]).Id;
        Log($"A new day. The Taaz is \"{Settings.Taaz[Save.Taaz].Name}\"");
    }

    private void ForEachObject(Action<WorldObject> action)
    {
        foreach (var worldObject in m_objects.ToArray())
        {
            if (worldObject.IsInWorld)
                Try(() => action(worldObject));
        }
    }

    /// <summary>A mistake in one rule should not end the world for everyone, so it is only written down.</summary>
    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log($"Something went wrong: {exception}");
        }
    }

    private void AddReceiver(ushort number, IReceiver receiver) => m_receivers.Add(number, receiver);

    private void Forget(WorldObject worldObject)
    {
        m_objects.Remove(worldObject);
        m_receivers.Remove(worldObject.Number);
        worldObject.Number = 0;
    }
}
