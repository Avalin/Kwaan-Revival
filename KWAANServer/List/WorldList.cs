using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using KwaanGame;
using KwaanLobby;
using KwaanNetwork;

namespace KwaanList;

/// <summary>
/// The side of the list. Worlds of other people connect to it, and players find them here. It keeps all characters and lends them
/// to the worlds. It also passes the players' traffic on, so nobody needs to know where a world is.
/// </summary>
public sealed class WorldList : IDisposable
{
    /// <summary>How many worlds of other people there can be. Each one needs a port, because the game does not say which world it wants.</summary>
    public const int MaxWorlds = 20;

    // The game has no room for more.
    private const int MaxOffers = 7;

    private const string CharactersName = "characters";
    private const string FileName = "worlds";
    private const string SecretName = "list-secret";
    private const string CopyFolder = "Daily copies";
    private const int DaysToKeep = 14;

    // In milliseconds.
    private const int CheckInterval = 1_000;
    private const int SignalInterval = 1_000;
    private const int SaveInterval = 30_000;

    private readonly Entrance m_entrance;
    private readonly IPAddress m_address;
    private readonly int m_firstPort;
    private readonly SaveFolder m_folder;
    private readonly CharacterStore m_characters;
    private readonly Doorkeeper m_doorkeeper;
    private readonly WorldNames m_names;
    private readonly Action<string> m_log;
    private readonly byte[] m_secret;

    /// <summary>Everyone who has ever been in the list, by name.</summary>
    private readonly Dictionary<string, KnownWorld> m_known;

    private readonly Dictionary<Connection, MemberWorld> m_members = [];

    /// <summary>Which account a world means.</summary>
    private readonly Dictionary<string, string> m_accounts = [];

    /// <summary>Which worlds to tell that a character is safe, once it is saved.</summary>
    private readonly List<(MemberWorld World, string Alias, long Loan)> m_received = [];

    /// <summary>What was said about unknown worlds. They try again and again, and the owner should not have to read that.</summary>
    private readonly HashSet<string> m_reports = [];

    private DateOnly m_lastCopy;
    private bool m_mustSave;
    private bool m_isDiskBroken;
    private long m_nextSave;
    private long m_nextCheck;

    /// <param name="address">Where players connect.</param>
    /// <param name="firstPort">The first of the <see cref="MaxWorlds"/> ports for the worlds.</param>
    /// <param name="ownWorld">The name of the world on this server, or null if there is none.</param>
    public WorldList(
        Transport transport, IPAddress address, int firstPort, SaveFolder folder, CharacterStore characters, Doorkeeper doorkeeper, WorldNames names,
        string? ownWorld, Action<string> log)
    {
        m_address = address;
        m_firstPort = firstPort;
        m_folder = folder;
        m_characters = characters;
        m_doorkeeper = doorkeeper;
        m_names = names;
        m_log = log;
        OwnWorld = ownWorld;
        Loans = new Loans(folder);
        m_known = new(folder.Load<Dictionary<string, KnownWorld>>(FileName) ?? [], StringComparer.OrdinalIgnoreCase);
        m_secret = LoadSecret(folder);

        m_entrance = transport.AddEntrance(ListProtocol.Application, ListProtocol.PingInterval, ListProtocol.Timeout, ListProtocol.MessagesPerSecond);
        m_entrance.Opened += connection => m_members.Add(connection, new MemberWorld(connection));
        m_entrance.ContentReceived += Receive;
        m_entrance.Closed += (connection, _) => Leave(connection);
    }

    /// <summary>A player in one of the other worlds has paid to say something to all worlds.</summary>
    public event Action<(string Text, string World)>? SignalReceived;

    public Loans Loans { get; }

    /// <summary>The name of every connected world and who is there.</summary>
    public IEnumerable<(string World, string[] Players)> Players => m_members.Values.Where(member => member.Relay != null).Select(member =>
        (member.Name, Loans.AwayIn(member.Name).Select(account => m_characters.Find(account)?.Name ?? "?").ToArray()));

    /// <summary>The worlds that the owner has not decided about.</summary>
    public IEnumerable<string> Waiting => m_members.Values.Where(member => member.IsProven && member.Relay == null).Select(member => member.Name);

    private static long Now => Environment.TickCount64;

    private string? OwnWorld { get; }

    /// <summary>Saves. Worlds bring characters back later if they could not do it before.</summary>
    public void Dispose()
    {
        foreach (var member in m_members.Values)
            member.Relay?.Dispose();
        Save();
    }

    public void Tick()
    {
        foreach (var member in m_members.Values)
            member.Relay?.Tick();
        if (Now >= m_nextCheck)
        {
            m_nextCheck = Now + CheckInterval;
            Check();
        }
        if ((m_received.Count > 0 && !m_isDiskBroken) || ((m_mustSave || m_isDiskBroken) && Now >= m_nextSave))
            Save();
    }

    /// <summary>The worlds that this player can go to.</summary>
    /// <param name="ownWorld">The world on this server, if there is one.</param>
    /// <param name="host">Where the player's game finds this server.</param>
    public IReadOnlyCollection<WorldOffer> FindOffers(string account, WorldOffer? ownWorld, string host)
    {
        var name = m_characters.Find(account)?.Name ?? string.Empty;
        var offers = m_members.Values
            .Where(member => member is { Relay: not null, Description: not null } && member.IsOpenFor(name))
            .Select(member => new WorldOffer(host, member.Relay!.Port, member.Description!))
            .Concat(ownWorld == null ? [] : [ownWorld])
            .OrderBy(offer => offer.Description.KwaanHeight)
            .ToList();
        if (offers.Count <= MaxOffers)
            return offers;

        // The game lets everyone into the lowest world and locks high ones for beginners. So that one has to stay.
        var last = Loans.LastWorld(account);
        return [offers[0], .. offers.Skip(1)
            .OrderByDescending(offer => offer.Description.Name == last)
            .ThenByDescending(offer => offer.Description.Players)
            .Take(MaxOffers - 1)];
    }

    /// <summary>Allows or blocks a world of someone else.</summary>
    /// <returns>Whether it is connected right now.</returns>
    public bool SetWorldAllowed(string name, bool isAllowed)
    {
        m_names.Set(name, isAllowed);
        Check();
        return m_members.Values.Any(member => IsSameName(member.Name, name));
    }

    /// <summary>Forgets a world, so that another one can have its name. Also helps someone who has lost the files of their world.</summary>
    /// <returns>Whether it was known.</returns>
    public bool ForgetWorld(string name)
    {
        if (!m_known.ContainsKey(name))
            return false;
        SetWorldAllowed(name, isAllowed: false);
        if (!m_known.Remove(name))
            return false;
        m_folder.Save(FileName, m_known);
        return true;
    }

    /// <summary>Shows what someone in our own world has paid for in all others, too.</summary>
    public void SendSignal(string text) => SendSignal(text, OwnWorld ?? string.Empty, except: null);

    /// <summary>Sends this player away, if they are in one of the other worlds.</summary>
    public void SendAway(string account)
    {
        if (m_members.Values.FirstOrDefault(member => member.Relay != null && Loans.IsAway(account) && Loans.LastWorld(account) == member.Name) is { } member)
            Send(member, ListProtocol.Start(ListMessage.SendAway).Text(AliasOf(account)));
    }

    /// <summary>Gives a player the character back that they had on an earlier day.</summary>
    /// <returns>What happened.</returns>
    public string Restore(string name, DateOnly day)
    {
        if (m_characters.FindAccount(name) is not { } account)
            return $"There is no {name}.";
        if (Loans.IsAway(account))
            return $"{name} is playing. Type \"block {name}\" first, and \"allow {name}\" afterwards.";
        var copy = m_folder.LoadDailyCopy<Dictionary<string, Character>>(CharactersName, CopyFolder, day);
        if (copy?.GetValueOrDefault(account) is not { } character)
            return $"There is no copy of {name} from that day.";

        // A new number, so that no world can bring something newer back.
        Loans.Begin(account, string.Empty);
        Loans.End(account);
        m_characters.Replace(account, character);
        m_characters.Save();
        return $"{character.Name} is back to how it was at the beginning of {day:yyyy-MM-dd}.";
    }

    private static bool IsSameName(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);

    private static byte[] LoadSecret(SaveFolder folder)
    {
        if (folder.Load<string>(SecretName) is { } saved)
            return Convert.FromBase64String(saved);
        var secret = RandomNumberGenerator.GetBytes(32);
        folder.Save(SecretName, Convert.ToBase64String(secret));
        return secret;
    }

    /// <summary>
    /// What a world sees instead of a player's Steam number. It is always the same for the same player, but nobody can find out
    /// the number from it. So the owner of a world cannot pretend to be one of the players.
    /// </summary>
    private string AliasOf(string account)
    {
        var hash = HMACSHA256.HashData(m_secret, Encoding.UTF8.GetBytes(account));
        var alias = $"player-{Convert.ToHexStringLower(hash.AsSpan(0, 16))}";
        if (m_characters.Find(account) != null)
            m_accounts[alias] = account;
        return alias;
    }

    private void Receive(Connection connection, byte[] content)
    {
        try
        {
            var member = m_members[connection];
            var values = new MessageReader(content);
            var kind = (ListMessage)values.Byte();
            if (member.Relay != null)
                ReceiveFromWorld(member, kind, values);
            else
                ReceiveFromStranger(member, kind, values);
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            // One world's trouble should not end the list for everyone.
            m_log($"Something went wrong: {exception}");
        }
    }

    private void ReceiveFromStranger(MemberWorld member, ListMessage kind, MessageReader values)
    {
        switch (kind)
        {
            case ListMessage.Hello when member.Name.Length == 0:
                var name = values.Text();
                if (!WorldNames.IsName(name))
                    throw new InvalidDataException("Not a world's name");
                member.Name = name;
                member.Key = values.Text();
                Send(member, ListProtocol.Start(ListMessage.Question).Bytes(member.Question));
                break;
            case ListMessage.Answer when member.Name.Length > 0 && !member.HasAnswered:
                member.HasAnswered = true;
                member.IsProven = member.HasSigned(values.Rest());
                if (!member.IsProven)
                    Refuse(member, "Your world could not show that this name belongs to it.");
                else if (IsSameName(member.Name, OwnWorld ?? string.Empty))
                    Refuse(member, "The list's own world has this name. Please choose another one.");
                else if (m_known.TryGetValue(member.Name, out var known) && known.Key != member.Key)
                    Refuse(member, $"Another world has this name. Please choose another one, or ask the owner of the list to type: forget-world {member.Name}");
                else if (m_names.IsAllowed(member.Name) is { } isAllowed)
                    AddOrRefuse(member, isAllowed);
                else
                    AskOwner(member);
                break;

            // It may tell these already while it waits.
            case ListMessage.Description when member.IsProven:
                member.ReadDescription(values);
                break;
            case ListMessage.Doors when member.IsProven:
                member.ReadDoors(values);
                break;
        }
    }

    private void Report(string text)
    {
        const int most = 100; // Strangers can think of any number of names.

        if (m_reports.Count < most && m_reports.Add(text))
            m_log(text);
    }

    private void AskOwner(MemberWorld member)
    {
        Report($"The world \"{member.Name}\" wants to be in your list. If you trust its owner, type: allow-world {member.Name}");
        Send(member, ListProtocol.Start(ListMessage.Wait));
    }

    private void AddOrRefuse(MemberWorld member, bool isAllowed)
    {
        if (!isAllowed)
        {
            Refuse(member, "The owner of the list does not want this world.");
            return;
        }

        // The same world again, before we noticed that its old connection broke.
        foreach (var old in m_members.Values.Where(other => other != member && other.IsProven && IsSameName(other.Name, member.Name)).ToList())
            m_entrance.Disconnect(old.Connection);

        if (OpenPort(member) is not { } relay)
        {
            Refuse(member, "The list is full.");
            return;
        }
        member.Relay = relay;
        member.Connection.IsTrusted = true;
        m_known[member.Name] = new KnownWorld(member.Key, relay.Port - m_firstPort, DateTime.UtcNow);
        m_folder.Save(FileName, m_known);
        m_log($"The world \"{member.Name}\" is in the list now, on port {relay.Port}");
        Send(member, ListProtocol.Start(ListMessage.Welcome));
    }

    /// <summary>
    /// A world keeps its port, because players who look at the list for a while could end up in another world otherwise.
    /// When all are taken, the world that has been away for the longest time loses its own.
    /// </summary>
    private Relay? OpenPort(MemberWorld member)
    {
        var used = m_members.Values.Where(other => other.Relay != null).Select(other => other.Relay!.Port - m_firstPort).ToHashSet();
        var own = m_known.TryGetValue(member.Name, out var known) ? [known.Place] : Array.Empty<int>();
        var places = Enumerable.Range(0, MaxWorlds);
        var free = places.Except(m_known.Values.Select(world => world.Place));
        var abandoned = m_known.Values.OrderBy(world => world.LastSeen).Select(world => world.Place);
        foreach (var place in own.Concat(free).Concat(abandoned).Concat(places).Distinct().Where(place => place is >= 0 and < MaxWorlds && !used.Contains(place)))
        {
            try
            {
                return new Relay(m_address, m_firstPort + place, message => m_entrance.SendUnreliably(member.Connection, message), AliasOf);
            }
            catch (SocketException)
            {
                // Another program is using this one.
            }
        }
        return null;
    }

    private void Refuse(MemberWorld member, string why)
    {
        Report($"Refused the world \"{member.Name}\". It was told: {why}");
        Send(member, ListProtocol.Start(ListMessage.Refused).Text(why));
        member.IsProven = false; // It has to connect again, and does so after a while.
    }

    private void ReceiveFromWorld(MemberWorld member, ListMessage kind, MessageReader values)
    {
        switch (kind)
        {
            case ListMessage.Packet:
                var (player, packet) = ListProtocol.ReadPacket(values);
                member.Relay!.SendToGame(player, packet);
                break;
            case ListMessage.Description:
                member.ReadDescription(values);
                break;
            case ListMessage.Doors:
                member.ReadDoors(values);
                break;
            case ListMessage.Borrow:
                Lend(member, alias: values.Text());
                break;
            case ListMessage.Keep:
                TakeBack(member, alias: values.Text(), loan: values.Int64(), values.Rest(), isEnd: false);
                break;
            case ListMessage.GiveBack:
                TakeBack(member, alias: values.Text(), loan: values.Int64(), values.Rest(), isEnd: true);
                break;
            case ListMessage.Signal when Now >= member.NextSignal:
                var text = values.Text();
                if (!ListProtocol.IsSignal(text))
                    break;
                member.NextSignal = Now + SignalInterval;
                SendSignal(text, member.Name, except: member);
                SignalReceived?.Invoke((text, member.Name));
                break;
        }
    }

    private void Lend(MemberWorld member, string alias)
    {
        // A world can only ask for someone whose game is connected to it right now.
        if (member.Relay!.FindGuest(alias) is not { } address || !m_accounts.TryGetValue(alias, out var account)
            || m_characters.Find(account) is not { } character || !m_doorkeeper.Admits(account, character.Name, address) || Loans.IsAway(account))
        {
            Send(member, ListProtocol.Start(ListMessage.Decline).Text(alias));
            return;
        }
        long number;
        try
        {
            number = Loans.Begin(account, member.Name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            m_log($"{character.Name} cannot join: {exception.Message}");
            Send(member, ListProtocol.Start(ListMessage.Decline).Text(alias));
            return;
        }
        m_log($"{character.Name} goes to \"{member.Name}\"");
        Send(member, ListProtocol.Start(ListMessage.Lend).Text(alias).Int64(number).Bytes(CharacterCopy.Write(character)));
    }

    /// <param name="isEnd">Whether the player has left that world.</param>
    private void TakeBack(MemberWorld member, string alias, long loan, ReadOnlySpan<byte> bytes, bool isEnd)
    {
        if (FindAccount(alias) is { } account && Loans.IsLast(account, member.Name, loan) && m_characters.Find(account) is { } before)
        {
            try
            {
                var character = CharacterCopy.Read(bytes);
                if (character.Name != before.Name)
                    throw new InvalidDataException("Not the same character");
                m_characters.Replace(account, character);
                m_mustSave = true;
            }
            catch (InvalidDataException)
            {
                m_log($"\"{member.Name}\" brought back something impossible for {before.Name}, so the state from before counts");
            }
            if (isEnd && Loans.IsAway(account))
            {
                Loans.End(account);
                m_log($"{before.Name} is back from \"{member.Name}\"");
            }
        }

        // Also if it came too late. The world can forget it then.
        if (isEnd)
            m_received.Add((member, alias, loan));
    }

    /// <summary>After a restart we only know the aliases again of those who have come back.</summary>
    private string? FindAccount(string alias)
    {
        if (m_accounts.TryGetValue(alias, out var account))
            return account;
        foreach (var known in m_characters.All.Keys)
            AliasOf(known);
        return m_accounts.GetValueOrDefault(alias);
    }

    private void SendSignal(string text, string from, MemberWorld? except)
    {
        foreach (var member in m_members.Values.Where(member => member.Relay != null && member != except))
            Send(member, ListProtocol.Start(ListMessage.Signal).Text(text).Text(from));
    }

    /// <summary>Looks at everything that can change without a message.</summary>
    private void Check()
    {
        foreach (var member in m_members.Values.Where(member => member.IsProven).ToList())
        {
            var isAllowed = m_names.IsAllowed(member.Name);
            if (member.Relay == null && isAllowed != null)
            {
                AddOrRefuse(member, isAllowed.Value);
            }
            else if (member.Relay != null && isAllowed != true)
            {
                m_log($"The world \"{member.Name}\" is not in the list any more");
                Send(member, ListProtocol.Start(ListMessage.Refused).Text("The owner has taken this world out of the list."));
                CloseRelay(member);
                member.IsProven = false;
            }
        }

        // Someone whose game is gone does not have to wait for a world that has forgotten to say so.
        foreach (var member in m_members.Values.Where(member => member.Relay != null))
        {
            foreach (var account in Loans.AwayIn(member.Name).Where(account => member.Relay!.FindGuest(AliasOf(account)) == null).ToList())
                Loans.End(account);
        }
        KeepDailyCopy();
    }

    private void KeepDailyCopy()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (today == m_lastCopy)
            return;
        m_lastCopy = today;
        try
        {
            m_folder.KeepDailyCopy(CharactersName, m_characters.All, CopyFolder, today, DaysToKeep);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            m_log($"Could not keep today's copy of the Dwaals: {exception.Message}");
        }
    }

    private void Leave(Connection connection)
    {
        if (!m_members.Remove(connection, out var member) || member.Relay == null)
            return;
        m_log($"The connection to the world \"{member.Name}\" has ended");
        CloseRelay(member);
    }

    /// <summary>The players can go to another world at once. What this one brings back later still counts if they have not.</summary>
    private void CloseRelay(MemberWorld member)
    {
        foreach (var account in Loans.AwayIn(member.Name).ToList())
            Loans.End(account);
        member.Relay!.Dispose();
        member.Relay = null;
    }

    private void Save()
    {
        m_nextSave = Now + SaveInterval;
        try
        {
            if (m_mustSave)
                m_characters.Save();
            m_mustSave = m_isDiskBroken = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            m_isDiskBroken = true;
            m_log($"Could not save: {exception.Message}");
            return;
        }
        foreach (var (member, alias, loan) in m_received.Where(entry => m_members.ContainsKey(entry.World.Connection)))
            Send(member, ListProtocol.Start(ListMessage.Received).Text(alias).Int64(loan));
        m_received.Clear();
    }

    private void Send(MemberWorld member, MessageWriter message) => m_entrance.Send(member.Connection, message.ToArray());

    /// <param name="Key">The world has to sign with this one.</param>
    /// <param name="Place">Which of the ports it had.</param>
    private sealed record KnownWorld(string Key, int Place, DateTime LastSeen);
}
