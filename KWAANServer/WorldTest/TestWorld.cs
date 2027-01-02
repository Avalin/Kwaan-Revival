using System.Collections.Concurrent;
using System.Numerics;
using KwaanGame;
using KwaanNetwork;
using KwaanWorld;

namespace WorldTest;

/// <summary>A call that a player's game received.</summary>
/// <param name="MayGetLost">Whether the network would not repeat it.</param>
internal sealed record Call(ushort ObjectNumber, string Name, byte[] Values, bool MayGetLost)
{
    /// <summary>All values, if they are whole numbers.</summary>
    internal int[] Numbers
    {
        get
        {
            var reader = new MessageReader(Values);
            var numbers = new List<int>();
            while (!reader.AtEnd)
                numbers.Add(reader.Int32());
            return [.. numbers];
        }
    }
}

/// <summary>A world without a network, whose clock only moves when a test says so.</summary>
internal sealed class TestWorld
{
    private const int Step = 100;

    private static readonly ConcurrentBag<TestWorld> s_all = [];

    private readonly Dictionary<Player, List<Call>> m_calls = [];

    private long m_now;
    private DateTime m_time;
    private ushort m_players;

    internal TestWorld(WorldSave? save = null, DateTime? time = null, WorldOptions? options = null)
    {
        // The middle of a phase that is not the night.
        m_time = time ?? new DateTime(2027, 3, 10, 12, 25, 0, DateTimeKind.Utc);
        World = new World(save ?? new WorldSave { Day = DateOnly.FromDateTime(m_time), RitualDemands = { new(), new(), new(), new() } },
            options ?? new WorldOptions(), 0, m_time, Record, text => Log.Add(text));
        s_all.Add(this);
    }

    /// <summary>All characters that have been in any world, in the state at the end.</summary>
    internal static IEnumerable<Character> AllCharacters => s_all.SelectMany(world => world.m_calls.Keys).Select(player => player.Character);

    internal World World { get; }

    internal List<string> Log { get; } = [];

    internal IEnumerable<string> Mistakes => Log.Where(text => text.StartsWith("Something went wrong"));

    internal Player Join(string name = "Tester", Action<Character>? change = null)
    {
        var character = Character.CreateNew(name);

        // Most tests are not about the stories.
        character.CompletedMysteries.AddRange(World.Settings.PriorityMysteries);
        change?.Invoke(character);
        var player = new Player(World, ++m_players, name, character, m_now);
        m_calls.Add(player, []);
        World.Prepare(player);
        World.Enter(player);
        return player;
    }

    /// <summary>What the player's game heard since the last time this was asked.</summary>
    internal List<Call> Heard(Player player)
    {
        var calls = m_calls[player].ToList();
        m_calls[player].Clear();
        return calls;
    }

    internal void Send(Player player, WorldObject to, string name, Action<MessageWriter>? writeValues = null) =>
        Send(player, to.Number, name, writeValues);

    internal void Send(Player player, ushort to, string name, Action<MessageWriter>? writeValues = null)
    {
        var values = new MessageWriter();
        writeValues?.Invoke(values);
        World.Receive(player, to, name, new MessageReader(values.ToArray()));
    }

    /// <summary>Uses something that a character offers.</summary>
    internal void Use(Player player, int npc, string command, params int[] values) =>
        Send(player, Npc(npc), "SendInteractionCommand", message =>
        {
            message.Text(command).Int32(-1);
            foreach (var value in values)
                message.Int32(value);
        });

    internal Npc Npc(int id) => All<Npc>().First(npc => npc.Id == id);

    internal T[] All<T>() where T : WorldObject => [.. World.Objects.OfType<T>()];

    internal void Wait(double seconds)
    {
        for (var passed = 0; passed < seconds * 1000; passed += Step)
        {
            m_now += Step;
            m_time = m_time.AddMilliseconds(Step);
            World.Tick(m_now, m_time);
        }
    }

    /// <summary>Goes to the start of the next phase without everything that would happen until then.</summary>
    internal void NextPhase(int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            var next = m_time.AddMinutes(10 - m_time.Minute % 10).AddSeconds(-m_time.Second);
            m_now += (long)(next - m_time).TotalMilliseconds;
            m_time = next;
            World.Tick(m_now, m_time);
        }
    }

    internal static void MoveTo(Player player, Vector3 position) => player.Body.Position = position;

    internal static void Give(Player player, params int[] items) => player.Character.Items.AddRange(items);

    private void Record(Player player, byte[] message, bool mayGetLost)
    {
        const int named = 0x2A;

        if (message[0] != named)
            return;
        var reader = new MessageReader(message);
        reader.Bytes(3);
        var number = reader.UInt16();
        var name = reader.Text();
        reader.UInt16();
        m_calls[player].Add(new Call(number, name, reader.Rest().ToArray(), mayGetLost));
    }
}
