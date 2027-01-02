using System.Numerics;
using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>The numbers are the game's.</summary>
internal enum Pose
{
    None = 0,
    Dance = 1,
    Meditate = 2,
    Eat = 3,
}

/// <summary>
/// A player's character in the world. Its own game decides how it moves, so here that is only passed on to the others.
/// </summary>
internal sealed class PlayerObject(World world, Player player) : WorldObject(world, ObjectNames.Player, StartOf(world, player))
{
    // Guess: one bite of dirt.
    private const int BiteTime = 2_000;

    // Guess: about half as wide as the hut in which the ritual takes place.
    private const float DanceDistance = 50;

    private bool m_isVisible = true;
    private long m_nextBite;
    private Meditation? m_meditation;
    private bool m_hasMeditated;
    private long? m_restsSince;

    internal override ushort Owner => player.Number;

    internal Player Player => player;

    internal Pose Pose { get; private set; }

    /// <summary>For how long the character has not moved, in milliseconds. 0 while it moves.</summary>
    internal long RestTime => World.Now - (m_restsSince ?? World.Now);

    /// <summary>What must happen once the character is there.</summary>
    internal void Enter()
    {
        if (player.Character.Weight > 0)
            SetWeight(player.Character.Weight);
    }

    internal void Leave() => EndPose();

    /// <summary>The game does not say who dances at an altar or in the hut of the ritual. Only the distance tells.</summary>
    internal bool DancesAt(Vector3 place) =>
        IsInWorld && Pose == Pose.Dance && Math.Abs(Position.X - place.X) <= DanceDistance && Math.Abs(Position.Y - place.Y) <= DanceDistance;

    internal override void Tick()
    {
        if (Pose == Pose.Eat && World.Now >= m_nextBite)
            EatDirt();
        m_meditation?.Tick();
    }

    internal override void StartPhase()
    {
        // The wiki says that calm is lost little by little.
        if (!m_hasMeditated && m_meditation == null)
            ChangeCalm(-1);
        m_hasMeditated = false;
    }

    public override void Receive(Player sender, string name, MessageReader values)
    {
        // Another player's game has just made its copy of this character.
        if (name == "OnInstantiated")
        {
            Call(sender, "Synchronize", WriteState);
            return;
        }
        if (sender != player)
            return;
        switch (name)
        {
            case "SynchronizePosition":
                // The game sends this whenever the character stops or lands.
                Position = values.Position();
                m_restsSince = World.Now;
                PassOn("SynchronizePosition", message => message.Position(Position));
                break;
            case "MoveTo":
                var target = values.Position();
                m_restsSince = null;
                PassOn("MoveTo", message => message.Position(target));
                break;
            case "AttachOok":
                var anchor = values.Position();
                m_restsSince = null;
                PassOn("AttachOok", message => message.Position(anchor));
                break;
            case "MoveOok":
                MoveTongue(values.Position(), values.Position(), values.Position());
                break;
            case "DettachOok":
                LoosenTongue(values.Position(), values.Position());
                break;
            case "StartPose":
                StartPose((Pose)values.Int32());
                break;
            case "StopPose":
                StopPose();
                break;
            case "ToggleTweenAlpha":
                m_isVisible = values.Flag();
                PassOn("ToggleTweenAlphaOnRemote", message => message.Flag(m_isVisible));
                break;
            case "Teleport":
                GoThroughDoor(values.Int32());
                break;
            case "Kill":
                Die(values.Int32());
                break;
            case "SummonCrit":
                World.Creatures.Summon(player, values.Int32());
                break;
            case "DropItem":
                DropItem(values.Int32(), values.Int32());
                break;
            case "AddToHouseStorage":
                Storages.PutHome(player, values.Int32());
                break;
            case "RemoveFromHouseStorage":
                Storages.TakeFromHome(player, values.Int32());
                break;
            case "BuySkill":
                LearnSkill(values.Int32());
                break;
            case "BuyCustomization":
                BuyHat(values.Int32());
                break;
            case "ChangeCustomization":
                WearHat(values.Int32(), values.Flag());
                break;
            default:
                World.LogUnknown(this, name);
                break;
        }
    }

    internal void MoveTo(Vector3 place) => MoveTo(place, Cutscene.None);

    internal void GoThroughDoor(int number)
    {
        if (World.Settings.Doors.Find(number) is not { } door)
            return;

        // The game has already closed its eyes, so it needs an answer in any case.
        if (!World.Constructions.IsOpen(door) || !HasKeyFor(door))
        {
            MoveTo(Position);
            return;
        }
        World.Log($"{player} went through a door to \"{door.Name}\"");
        MoveTo(door.Position, door.Cutscene);

        // Nothing in this room tells the camera to come along. When someone comes back to life, it always does.
        if (number == GravityRoom.Entrance)
            Call(player, "Respawn", message => message.Position(Position));
    }

    internal void SetWeight(int weight)
    {
        player.Character.Weight = Math.Clamp(weight, 0, Character.Fat);
        CallEveryone("ModifyWeightState", message => message.Int32(player.Character.Weight));
    }

    /// <summary>Shows the others that something about the character's looks has changed.</summary>
    internal void ShowLooks() => PassOn("Synchronize", WriteState);

    internal void ShowXp(bool newLevel)
    {
        Call(player, "GainXp");
        if (newLevel)
            Call(player, "GainLevel", message => message.Int32(player.Character.Level));
    }

    /// <summary>Shows how the player gives something, or that it is not wanted.</summary>
    internal void ShowGift(bool isAccepted) =>
        CallEveryone("RpcChangeState", message => message.Text(isAccepted ? "GiveItem" : "GiveItemFail"));

    internal void StopPose()
    {
        if (Pose == Pose.None)
            return;
        EndPose();
        CallEveryone("StopPose");
    }

    /// <summary>The game calls this Zaaz.</summary>
    internal void ChangeCalm(int amount)
    {
        var before = player.Character.Zazen;
        var after = Math.Clamp(before + amount, 0, Character.MaximumZazen);
        if (after == before)
            return;

        // The game compares this with what it knows, so the player's data must come second.
        Call(player, "ModifyZazenLevel", message => message.Int32(after));
        player.Character.Zazen = after;
        player.Send();
        if (after == Character.MaximumZazen)
            World.Quests.Progress(player, QuestType.ZazenMax);
    }

    /// <summary>Shows one of the pictures of someone who meditates.</summary>
    internal void ShowMeditation(int state)
    {
        m_hasMeditated = true;
        CallEveryone("ModifyMeditationState", message => message.Int32(state));
    }

    protected override void WriteData(MessageWriter writer) => writer.Text(player.Character.Name);

    // A story can begin somewhere else than the others.
    private static Vector3 StartOf(World world, Player player) =>
        world.Quests.StoryOf(player.Character)?.Spawn ?? World.Settings.PlayerSpawn;

    private void PassOn(string name, Action<MessageWriter>? writeValues = null) => CallOthers(player, name, writeValues);

    private void WriteState(MessageWriter writer) => writer.Flag(m_isVisible).Position(Position)
        .Int32((int)Pose).Int32(player.Character.Hat).Int32(player.Character.Weight);

    private void MoveTongue(Vector3 position, Vector3 velocity, Vector3 anchor)
    {
        Position = position;

        // The game sends this ten times a second while the character swings, and does not repeat it either.
        CallOthers(player, "MoveOok", message => message.Position(position).Position(velocity).Position(anchor), mayGetLost: true);
    }

    private void LoosenTongue(Vector3 position, Vector3 velocity)
    {
        Position = position;
        PassOn("DettachOok", message => message.Position(position).Position(velocity));
    }

    private void StartPose(Pose pose)
    {
        if (!Enum.IsDefined(pose) || pose == Pose.None || pose == Pose.Eat && player.Character.Weight >= Character.Fat)
            return;
        EndPose();
        Pose = pose;
        CallEveryone("StartPose", message => message.Int32((int)pose));
        m_nextBite = World.Now + BiteTime;
        if (pose == Pose.Meditate)
            m_meditation = Meditation.TryStart(World, this);
    }

    private void EndPose()
    {
        Pose = Pose.None;
        m_meditation?.End();
        m_meditation = null;
    }

    /// <summary>Someone has to clean up. It makes fat.</summary>
    private void EatDirt()
    {
        m_nextBite = World.Now + BiteTime;
        if (World.Zones.At(Position) is not { } zone || World.Zones.LevelOf(zone) == 0)
            return;
        World.Zones.Add(zone, -1);
        SetWeight(player.Character.Weight + 1);
        if (player.Character.Weight >= Character.Fat)
            StopPose();
    }

    private void DropItem(int item, int slot)
    {
        if (item == 0 || player.ItemAt(slot) != item)
            return;
        player.RemoveItemAt(slot);
        World.Items.Drop(item, Position);
    }

    private void LearnSkill(int id)
    {
        var character = player.Character;
        if (World.Settings.Skills.Find(id) is not { } skill || character.Skills.Contains(id) || character.SkillPoints < skill.Price)
            return;
        if (World.Settings.Skills.Find(skill.Parent) != null && !character.Skills.Contains(skill.Parent))
            return;
        character.SkillPoints -= skill.Price;
        character.Skills.Add(id);
        player.Send();
        World.Log($"{player} learned to summon {World.Settings.Creatures[skill.Creature].Name}");
    }

    private void BuyHat(int id)
    {
        var character = player.Character;
        if (World.Settings.Hats.Find(id) is not { } hat || character.Hats.Contains(id)
            || character.Level < hat.Level || character.SkillPoints < hat.Price)
            return;
        character.SkillPoints -= hat.Price;
        character.Hats.Add(id);
        character.Hat = id;
        player.Send();
        ShowLooks();
    }

    private void WearHat(int id, bool isDecided)
    {
        // Until then, the player only tries it on, which nobody else needs to see.
        if (!isDecided || !player.Character.Hats.Contains(id))
            return;
        player.Character.Hat = id;
        player.Send();
        ShowLooks();
    }

    private void MoveTo(Vector3 place, Cutscene cutscene)
    {
        StopPose();
        Position = place;
        m_restsSince = null;
        Call(player, "AfterTeleport", message => message.Position(Position).Byte((byte)cutscene));
        PassOn("SynchronizePosition", message => message.Position(Position));
    }

    private bool HasKeyFor(Door door)
    {
        if (door.Item == 0)
            return true;
        return door.TakesItem ? player.TryTakeItems([door.Item]) : player.Character.Items.Contains(door.Item);
    }

    private void Die(int place)
    {
        const int price = 1;

        World.Maana.Add(-price);
        StopPose();

        // The game hides a dead character until it is told where to come back.
        var booth = World.Objects.OfType<RespawnBooth>().FirstOrDefault(booth => booth.Id == place);
        Position = booth?.Exit ?? World.Settings.PlayerSpawn;
        m_restsSince = null;
        World.Log($"{player} died and came back at place {place}");
        CallEveryone("Respawn", message => message.Position(Position));
        booth?.Open();
    }
}
