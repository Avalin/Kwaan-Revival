using System.Net;
using KwaanGame;
using KwaanList;
using KwaanLobby;
using KwaanNetwork;
using KwaanWorld;

namespace KwaanServer;

/// <summary>
/// A server that keeps the Dwaals and that players join directly. Usually it has a world. It can also have a list of other people's worlds.
/// </summary>
internal sealed class HomeServer : IRunningServer
{
    private readonly ServerConfig m_config;
    private readonly Action<string, string> m_print;
    private readonly Reachability m_reachability;
    private readonly string m_gameFile;
    private readonly bool m_leadsBack;
    private readonly Doorkeeper m_doorkeeper;
    private readonly Transport m_transport;

    /// <param name="directory">For everything that this server keeps.</param>
    /// <param name="print">Shows the owner who says what.</param>
    internal HomeServer(ServerConfig config, string directory, Action<string, string> print)
    {
        m_config = config;
        m_print = print;
        m_reachability = new Reachability(config.Address);
        m_gameFile = GameFiles.Write(directory, m_reachability.PlayerHost, config.Port, m_reachability.Reach);
        m_leadsBack = m_reachability.Reach != Reach.Internet || m_reachability.LeadsBack(config.Port);

        var door = PrinterFor("door");
        m_doorkeeper = new Doorkeeper(new PlayerList(directory, door), config.TakesNewPlayers, door);
        var folder = new SaveFolder(Path.Combine(directory, "Save"));
        Characters = new CharacterStore(folder);
        ICharacterSource characters = new LocalCharacters(Characters, m_doorkeeper, door);

        m_transport = new Transport(m_reachability.ListenAddress, config.Port);
        if (config.HasOtherWorlds)
        {
            var log = PrinterFor("list");
            List = new WorldList(m_transport, m_reachability.ListenAddress, config.Port + 1, folder, Characters, m_doorkeeper,
                new WorldNames(directory, log), config.HasOwnWorld ? config.World.Name : null, log);
            characters = new OwnWorldCharacters(characters, List.Loans, config.World.Name, log);
        }
        if (config.HasOwnWorld)
            World = new WorldServer(m_transport, config.World, folder, characters, PrinterFor("world"));
        if (World != null && List != null)
        {
            World.SignalSent += List.SendSignal;
            List.SignalReceived += signal => World.ShowSignal(signal.Text, signal.World);
        }
        _ = new LobbyServer(m_transport, Characters, m_doorkeeper, IsPlaying, FindOffers, PrinterFor("lobby"));
    }

    public WorldList? List { get; }

    internal CharacterStore Characters { get; }

    internal WorldServer? World { get; }

    public IEnumerable<(string World, string[] Players)> Players =>
        (World == null ? [] : new[] { (m_config.World.Name, World.Players.ToArray()) }).Concat(List?.Players ?? []);

    public void Dispose()
    {
        World?.Dispose();
        List?.Dispose();
        m_transport.Dispose();
    }

    public void Introduce()
    {
        Print($"File for everyone who plays, you too: {m_gameFile}");
        var ports = List == null ? $"port {m_config.Port}" : $"the ports {m_config.Port} to {m_config.Port + WorldList.MaxWorlds}";
        switch (m_reachability.Reach)
        {
            case Reach.ThisComputer:
                Print("Only this computer can join, because the address in the settings is 127.0.0.1.");
                break;
            case Reach.PrivateNetwork:
                Print($"Only people in the same private network can join, because the address in the settings is {m_config.Address}.");
                break;
            case Reach.HomeNetwork:
                Print($"NOTE: that file only works in your home network, because {m_reachability.PlayerHost} is this computer's address there.");
                Print($"For friends who live elsewhere, write your public address after \"address =\" in {ServerConfig.FileName}, and start the server again.");
                break;
            default:
                Print($"For guests from the internet, your router or firewall has to let {ports} (UDP) through to this computer, {Reachability.HomeAddress}.");
                if (m_leadsBack)
                {
                    Print("Your address leads to this server, also from this computer. So the same file works for you.");
                    break;
                }
                Print($"NOTE: from this computer, your address does not lead to this server. If the port is open, that is normal for many routers.");
                Print($"Then write {Reachability.ThisComputer} into the {GameFiles.ConfigName} next to your own game. For your friends, the file stays as it is.");
                break;
        }

        if (!m_config.TakesNewPlayers)
            Print($"Only the Dwaals in {PlayerList.FileName} can join. Type \"allow\" and a name to let someone new in.");
        else if (m_reachability.Reach != Reach.ThisComputer)
            Print("New players are welcome.");
        if (List != null)
            Print($"Worlds of other people can be in your list. They enter this in their settings: list = {ListAddress}");
        Print($"Ready on port {m_config.Port}. Type \"help\" to see what you can do here.");
    }

    public void Tick()
    {
        // The list comes first, because it hands the players' packets to the transport, which sends them right away.
        List?.Tick();
        m_transport.Tick();
        World?.Tick();
    }

    public bool SetAllowed(string name, bool isAllowed)
    {
        m_doorkeeper.SetAllowed(name, isAllowed);
        if (Characters.FindAccount(name) is not { } account)
            return false;
        if (!isAllowed)
        {
            World?.SendAway(account, "was sent away");
            List?.SendAway(account);
        }
        return true;
    }

    private string ListAddress
    {
        get
        {
            var address = m_reachability.PlayerHost;
            return m_config.Port == ServerConfig.UsualPort ? address : $"{address}:{m_config.Port}";
        }
    }

    private bool IsPlaying(string account) => World?.IsPlaying(account) == true || List?.Loans.IsAway(account) == true;

    private IReadOnlyCollection<WorldOffer> FindOffers(string account, IPAddress visitor)
    {
        if (m_reachability.Reach == Reach.HomeNetwork && !Reachability.IsPrivate(visitor))
            Print($"{visitor} is on the internet and cannot find the world, because the settings do not have your public address.");
        var host = m_reachability.HostFor(visitor);
        var own = World == null ? null : new WorldOffer(host, m_config.Port, World.Describe(m_config.World.Name));
        return List?.FindOffers(account, own, host) ?? (own == null ? [] : [own]);
    }

    private void Print(string text) => m_print("server", text);

    private Action<string> PrinterFor(string who) => text => m_print(who, text);
}
