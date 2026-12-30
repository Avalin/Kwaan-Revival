using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace KwaanServer;

/// <summary>Starts the server that the settings describe, and runs it until its owner stops it.</summary>
internal static class Program
{
    /// <param name="args">The folder for the settings, the lists of names and everything that is saved, if not the one with the program.</param>
    private static int Main(string[] args)
    {
        using var stop = new CancellationTokenSource();
        using var hasStopped = new ManualResetEventSlim();
        using var ctrlC = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
        using var windowClosed = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Stop);
        using var shutdown = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
        try
        {
            using var window = new ServerWindow();
            var result = Run(args.FirstOrDefault() ?? AppContext.BaseDirectory, window, stop);
            if (result != 0 && !Console.IsInputRedirected)
            {
                // The window may close at the end, and then nobody could read what is wrong.
                window.Print("server", "Press Enter to close.");
                while (!stop.IsCancellationRequested && !window.TryGetCommand(out _))
                    Thread.Sleep(100);
            }
            return result;
        }
        finally
        {
            hasStopped.Set();
        }

        void Stop(PosixSignalContext context)
        {
            context.Cancel = true;
            stop.Cancel();

            // Once this returns, Windows may end the program, even if it is still saving.
            hasStopped.Wait();
        }
    }

    private static int Run(string path, ServerWindow window, CancellationTokenSource stop)
    {
        try
        {
            var directory = Directory.CreateDirectory(path).FullName;
            var setup = Directory.CreateDirectory(Path.Combine(directory, ServerConfig.SetupFolder)).FullName;
            File.WriteAllText(Path.Combine(setup, ServerConfig.ExplanationName), ServerConfig.Explanation);
            var config = ServerConfig.LoadOrCreate(Path.Combine(directory, ServerConfig.FileName));
            window.Print("server", $"Settings: {Path.Combine(directory, ServerConfig.FileName)}");
            using IRunningServer server = config.List.Length > 0
                ? new MemberServer(config, directory, window.Print)
                : new HomeServer(config, directory, window.Print);
            server.Introduce();

            var commands = new Commands(window, server, stop);
            while (!stop.IsCancellationRequested)
            {
                server.Tick();
                commands.Tick();
                Thread.Sleep(10);
            }
            window.Print("server", "Saving and stopping.");
            return 0;
        }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
        {
            window.Print("server", "The port is in use. Is the server already running?");
            return 1;
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressNotAvailable)
        {
            window.Print("server", "This computer does not have the address from the settings right now. If it belongs to Tailscale, start that first.");
            return 1;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            window.Print("server", e.Message);
            return 1;
        }
    }
}
