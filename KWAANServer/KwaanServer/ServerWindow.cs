using System.Collections.Concurrent;

namespace KwaanServer;

/// <summary>
/// The text in the server's window and the commands that are typed there. Both have threads of their own, because Windows stops
/// a program that writes while someone selects text in its window, and that must not stop the world.
/// </summary>
internal sealed class ServerWindow : IDisposable
{
    private const int MaxLines = 1000;

    private static readonly TimeSpan s_lastLinesTime = TimeSpan.FromSeconds(2);

    private readonly BlockingCollection<string> m_lines = new(MaxLines);
    private readonly ConcurrentQueue<string> m_commands = [];
    private readonly Thread m_writer;

    internal ServerWindow()
    {
        m_writer = new Thread(Write) { IsBackground = true };
        m_writer.Start();
        new Thread(Read) { IsBackground = true }.Start();
    }

    /// <summary>Writes the last lines.</summary>
    public void Dispose()
    {
        m_lines.CompleteAdding();
        m_writer.Join(s_lastLinesTime);
    }

    /// <summary>Lines that do not fit any more are left out.</summary>
    internal void Print(string who, string text) => m_lines.TryAdd($"{DateTime.Now:HH:mm:ss} [{who}] {text}");

    internal bool TryGetCommand(out string command) => m_commands.TryDequeue(out command!);

    private void Write()
    {
        foreach (var line in m_lines.GetConsumingEnumerable())
            Console.WriteLine(line);
    }

    private void Read()
    {
        while (Console.ReadLine() is { } line)
            m_commands.Enqueue(line.Trim());
    }
}
