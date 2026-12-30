using System.Diagnostics;
using KwaanServer;
using KwaanWorld;

namespace ConnectionTest;

/// <summary>The real server program, with a folder of its own. It is used like its owner would: with a settings file and typed commands.</summary>
internal sealed class RunningServer : IDisposable
{
    internal const int Port = 6981;
    internal const string Name = "Test server";
    internal const string Text = "Be nice to moles";

    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(15);

    private readonly string m_folder = Directory.CreateTempSubdirectory("kwaan-server").FullName;
    private readonly Process m_process;
    private readonly List<string> m_lines = [];
    private readonly ServerConfig m_config;

    /// <summary>It uses an address that only this computer can reach, so Windows does not ask whether to open the firewall.</summary>
    internal RunningServer() : this(new ServerConfig
    {
        TakesNewPlayers = false,
        Address = Program.Host,
        Port = Port,
        World = new WorldOptions { Name = Name, Text = Text },
    })
    {
    }

    internal RunningServer(ServerConfig config)
    {
        m_config = config;
        File.WriteAllText(Path.Combine(m_folder, ServerConfig.FileName), config.ToText());

        var program = Path.Combine(AppContext.BaseDirectory, "KwaanServer.dll");
        m_process = Process.Start(new ProcessStartInfo("dotnet", [program, m_folder]) { RedirectStandardInput = true, RedirectStandardOutput = true });
        m_process.OutputDataReceived += (_, line) =>
        {
            lock (m_lines)
                m_lines.Add(line.Data ?? string.Empty);
        };
        m_process.BeginOutputReadLine();
        if (!Says("Ready"))
            throw new InvalidOperationException("The server does not start: " + string.Join('\n', Lines));
    }

    internal string[] Lines
    {
        get
        {
            lock (m_lines)
                return [.. m_lines];
        }
    }

    public void Dispose()
    {
        if (!m_process.HasExited)
            m_process.Kill();
        m_process.Dispose();
        Directory.Delete(m_folder, recursive: true);
    }

    /// <summary>Types a command into the server's window. Returns whether it answers with this text.</summary>
    internal bool Type(string command, string answer)
    {
        m_process.StandardInput.WriteLine(command);
        return Says(answer);
    }

    /// <summary>Types "stop" and returns whether the server saved everything and ended well.</summary>
    internal bool Stop()
    {
        m_process.StandardInput.WriteLine("stop");
        return m_process.WaitForExit(s_patience) && m_process.ExitCode == 0
            && File.Exists(Path.Combine(m_folder, "Save", m_config.HasOwnWorld ? "world.json" : "characters.json"));
    }

    /// <summary>Whether this text is in the window or in any file of the server.</summary>
    internal bool Contains(string text) =>
        Lines.Any(line => line.Contains(text)) || Directory.EnumerateFiles(m_folder, "*", SearchOption.AllDirectories).Any(path => File.ReadAllText(path).Contains(text));

    /// <summary>Waits until the window shows this text. Returns whether it does.</summary>
    internal bool Says(string text)
    {
        for (var end = DateTime.UtcNow + s_patience; DateTime.UtcNow < end && !m_process.HasExited; Thread.Sleep(20))
        {
            if (Lines.Any(line => line.Contains(text)))
                return true;
        }
        return false;
    }
}
