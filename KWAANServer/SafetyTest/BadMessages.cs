using System.Reflection;
using KwaanGame;
using KwaanNetwork;
using KwaanWorld;
using static SafetyTest.Program;

namespace SafetyTest;

/// <summary>A guest with a changed game, which sends messages with wrong contents.</summary>
internal static class BadMessages
{
    private static readonly int[] s_numbers = [0, 1, -1, 2, 7, 14, 28, 100, 1000, int.MaxValue, int.MinValue, 1 << 30];
    private static readonly float[] s_fractions = [0, 1, -1, 3587, -7292, 1e9f, -1e30f, float.MaxValue, float.NaN, float.PositiveInfinity];
    private static readonly string[] s_texts = ["", " ", "\0", "Hello", "TREE", "<size=900>x</size>", new('W', 5000), "\uD83C\uDF33", "\n\n\n"];

    [Check("Nothing that a guest sends can break the world or its saved file (first half)")]
    private static void SendNonsense() => SendNonsense(seed: 1);

    [Check("Nothing that a guest sends can break the world or its saved file (second half)")]
    private static void SendOtherNonsense() => SendNonsense(seed: 2);

    private static void SendNonsense(int seed)
    {
        const int messages = 60_000;

        using var server = new TestServer();
        using var guest = server.Join("Guest", $"127.0.9.{seed}");
        using var other = server.Join("Other", $"127.0.10.{seed}");
        var world = server.World.World;
        var names = new Dictionary<Type, string[]>();
        var commands = typeof(Service).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Service))).SelectMany(NamesFor).Distinct().ToArray();
        Expect(commands.Contains("BuyDancer") && NamesFor(typeof(Tree)).Contains("AddBrik") && NamesFor(typeof(Item)).Contains("Pickup"), "the messages' names");
        var random = new Random(seed);
        var refused = 0;
        var sent = new HashSet<string>();
        for (var i = 0; i < messages; i++)
        {
            var player = world.Players[random.Next(world.Players.Count)];
            player.Character.Paash = 1000;
            if (random.Next(20) == 0)
                player.Character.Items.Clear();
            if (random.Next(10) == 0 && player.HasRoomForItem)
                player.Character.Items.Add(Pick(World.Settings.Items.All).Id);
            if (random.Next(5) == 0)
                player.Body.Position = Pick(world.Objects).Position;
            var (type, number) = random.Next(6) switch
            {
                0 => (typeof(GameManager), GameManager.Number),
                1 => (typeof(Chat), Chat.Number),
                2 => (typeof(PlayerObject), player.Body.Number),
                _ => Pick(world.Objects) is var someObject ? (someObject.GetType(), someObject.Number) : default,
            };
            if (!names.TryGetValue(type, out var known))
                names.Add(type, known = [.. NamesFor(type), "Unknown"]);
            var name = Pick(known);
            sent.Add($"{type.Name}.{name}");
            var values = new MessageWriter();
            if (name == "SendInteractionCommand")
                values.Text(Pick(commands)).Int32(random.Next(2) - 1);
            for (var count = random.Next(8); count > 0; count--)
                WriteValue(values);
            try
            {
                world.Receive(player, number, name, new MessageReader(values.ToArray()));
            }
            catch (InvalidDataException)
            {
                refused++; // The connection ignores the message then.
            }
            if (i % 200 == 0)
                server.Run(() => true, 1, guest, other);
        }
        Expect(refused > messages / 20, $"many messages to be refused, not {refused}");
        Expect(sent.Count > 60, $"many kinds of messages, not {sent.Count}");
        Attacks.ExpectNoMistakes(server);
        Expect(guest.Goodbye == null && other.Goodbye == null, "both players to be still there");

        guest.Dispose();
        other.Dispose();
        server.Run(() => !world.Players.Any(), 5);
        Attacks.ExpectNoMistakes(server);
        using var again = new TestServer(prepare: folder =>
        {
            var saved = new SaveFolder(server.Folder);
            folder.Save("world", saved.Load<WorldSave>("world")!);
            folder.Save("characters", saved.Load<Dictionary<string, Character>>("characters")!);
        });
        using var returning = again.Join("Guest", $"127.0.9.{seed}");
        Attacks.ExpectNoMistakes(again);

        T Pick<T>(IReadOnlyList<T> choices) => choices[random.Next(choices.Count)];

        void WriteValue(MessageWriter writer)
        {
            switch (random.Next(5))
            {
                case 0:
                    writer.Int32(Pick(s_numbers));
                    break;
                case 1:
                    writer.Int32(random.Next(200));
                    break;
                case 2:
                    writer.Single(Pick(s_fractions));
                    break;
                case 3:
                    writer.Text(Pick(s_texts));
                    break;
                case 4:
                    writer.Byte((byte)random.Next(256));
                    break;
            }
        }
    }

    /// <summary>
    /// Every text in the methods with which this type receives messages. Those are the names it knows, so new ones are included without a list here.
    /// </summary>
    private static string[] NamesFor(Type? type)
    {
        const byte loadText = 0x72;
        const int textToken = 0x70;

        var names = new HashSet<string>();
        for (; type != null; type = type.BaseType)
        {
            var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            foreach (var code in methods.Where(method => method.Name == "Receive").Select(method => method.GetMethodBody()?.GetILAsByteArray()))
            {
                for (var i = 0; i + 4 < code?.Length; i++)
                {
                    if (code[i] == loadText && code[i + 4] == textToken)
                        names.Add(type.Module.ResolveString(BitConverter.ToInt32(code, i + 1)));
                }
            }
        }
        return [.. names];
    }
}
