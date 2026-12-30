using KwaanGame;

namespace KwaanWorld;

/// <summary>
/// Stories (the game calls them mysteries), quests that characters offer, and daily deeds.
/// Every player has one story at a time: first the two that teach the game, then that of the current Taaz.
/// </summary>
internal sealed class Quests(World world)
{
    private static readonly TimeSpan s_deedInterval = TimeSpan.FromHours(24);

    /// <summary>The story that the player is in, or null if there is nothing left today.</summary>
    internal Mystery? StoryOf(Character character)
    {
        var id = World.Settings.PriorityMysteries.Where(id => !character.CompletedMysteries.Contains(id))
            .Append(World.Settings.Taaz[world.Save.Taaz].Mystery).First();
        return character.CompletedMysteries.Contains(id) ? null : World.Settings.Mysteries.Find(id);
    }

    /// <summary>The number of the story's quest that the player is at, or 0.</summary>
    internal int CurrentQuest(Character character) =>
        StoryOf(character) is { } story ? character.Mysteries.Find(mystery => mystery.Id == story.Id)?.Quest.Id ?? 0 : 0;

    /// <summary>Begins the story that the player should be in now. The game expects that this has happened.</summary>
    internal void BeginStory(Character character)
    {
        if (StoryOf(character) is { } story && !character.Mysteries.Exists(mystery => mystery.Id == story.Id))
            character.Mysteries.Add(new MysteryProgress { Id = story.Id, Quest = Begin(story.Quests[0]) });
    }

    /// <summary>The player has done something that a quest may ask for.</summary>
    /// <param name="subject">What it was done with or to, for example the kind of creature.</param>
    internal void Progress(Player player, QuestType type, int subject = 0, int amount = 1) =>
        Progress(player, type, amount, (kind, quest) => type switch
        {
            QuestType.Exploration => subject == kind.Id,
            _ => kind.Parameters.Length == 0 || kind.ParameterFor(quest.Seed) == subject,
        });

    /// <summary>The player gave an item to a character or creature.</summary>
    internal void ProgressGift(Player player, QuestType type, int receiver, int item) =>
        Progress(player, type, 1, (kind, _) => kind.Parameters.SequenceEqual([receiver, item]));

    /// <param name="seed">Decides what the quest is about. The player's game has shown it already.</param>
    internal void Accept(Player player, int id, int seed)
    {
        var character = player.Character;
        if (World.Settings.Quests.Find(id) is not { } kind
            || character.SideQuests.Count >= Character.MaximumSideQuests
            || character.SideQuests.Exists(quest => quest.Id == id || quest.Seed == seed)
            || character.Level < kind.MinLevel
            || kind.MaxLevel != 0 && character.Level > kind.MaxLevel)
            return;
        character.SideQuests.Add(Begin(id, seed));
        player.Send();
        world.Log($"{player} accepted quest {id}: {kind.Kind} {kind.ParameterFor(seed)}, {QuantityOf(kind)} times, for {kind.RewardFor(seed)}");
    }

    /// <summary>Removes quests whose time is over.</summary>
    internal void Tick()
    {
        foreach (var player in world.Players)
        {
            if (player.Character.SideQuests.RemoveAll(quest => IsOver(World.Settings.Quests[quest.Id], quest)) > 0)
                player.Send();
        }
    }

    // Many quests ask for nothing in particular, which means once.
    private static int QuantityOf(QuestKind kind) => Math.Max(1, kind.Quantity);

    private bool IsOver(QuestKind kind, QuestProgress quest) => kind.Minutes > 0 && world.Time - quest.StartedAt > TimeSpan.FromMinutes(kind.Minutes);

    private QuestProgress Begin(int id, int seed = 0) => new() { Id = id, StartedAt = world.Time, Seed = seed };

    private void Progress(Player player, QuestType type, int amount, Func<QuestKind, QuestProgress, bool> isAsked)
    {
        DoDeed(player, type);
        var character = player.Character;
        var story = StoryOf(character);
        if (character.Mysteries.Find(mystery => mystery.Id == story?.Id) is { } mystery && Advance(mystery.Quest))
            ContinueStory(player, story!, mystery);
        foreach (var quest in character.SideQuests.ToArray())
        {
            if (!Advance(quest))
                continue;
            character.SideQuests.Remove(quest);
            Reward(player, quest);
            player.Send();
        }

        // Returns whether the quest is done.
        bool Advance(QuestProgress quest)
        {
            var kind = World.Settings.Quests[quest.Id];
            if (kind.Kind != type || !isAsked(kind, quest))
                return false;
            quest.Progress = Math.Min(quest.Progress + amount, QuantityOf(kind));
            world.Call(player, GameManager.Number, "UpdateQuest", message => message.Int32(quest.Id).Int32(quest.Progress));
            return quest.Progress == QuantityOf(kind);
        }
    }

    private void ContinueStory(Player player, Mystery story, MysteryProgress mystery)
    {
        var finished = mystery.Quest;
        var next = Array.IndexOf(story.Quests, finished.Id) + 1;
        var isOver = next == story.Quests.Length;
        if (isOver)
        {
            player.Character.Mysteries.Remove(mystery);
            player.Character.CompletedMysteries.Add(story.Id);
            BeginStory(player.Character);
        }
        else
        {
            mystery.Quest = Begin(story.Quests[next]);
        }
        world.Log($"{player} finished part {next} of {story.Quests.Length} of \"{story.Name}\"");
        Reward(player, finished);

        // The game looks at the next quest when it hears that this one is finished.
        player.Send();
        world.Call(player, GameManager.Number, "MainQuestFinish", message => message.Int32(finished.Id));
        if (isOver)
            world.Call(player, GameManager.Number, "OnCompleteMystery", message => message.Int32(story.Id));
    }

    private void Reward(Player player, QuestProgress quest)
    {
        if (World.Settings.Quests[quest.Id].RewardFor(quest.Seed) is not { } reward)
            return;
        world.Log($"{player} got {reward.Value} {reward.Kind} for quest {quest.Id}");
        switch (reward.Kind)
        {
            case "Xp":
                player.AddXp(reward.Value);
                break;
            case "BrikOod":
                player.AddPixels(PixelColour.Brown, reward.Value);
                break;
            case "BrikOrycon":
                player.AddPixels(PixelColour.Blue, reward.Value);
                break;
            case "BrikMaigen":
                player.AddPixels(PixelColour.Green, reward.Value);
                break;
            case "BrikMiom":
                player.AddPixels(PixelColour.Yellow, reward.Value);
                break;
            case "BrikFlowa":
                player.AddPixels(PixelColour.Pink, reward.Value);
                break;
        }
    }

    private void DoDeed(Player player, QuestType type)
    {
        var place = Array.FindIndex(World.Settings.DailyDeeds, id => World.Settings.Quests[id].Kind == type);
        if (place < 0 || world.Time - player.Character.DailyDeeds[place] < s_deedInterval)
            return;
        player.Character.DailyDeeds[place] = world.Time;
        world.Log($"{player} did a daily deed: {type}");
        Reward(player, new QuestProgress { Id = World.Settings.DailyDeeds[place] });
        player.Send();
    }
}
