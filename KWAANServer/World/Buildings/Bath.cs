using KwaanGame;
using KwaanNetwork;

namespace KwaanWorld;

/// <summary>A Baaf, which makes fat players thin again.</summary>
internal sealed class Bath(World world, ConstructionKind kind, BuildProgress progress) : Construction(world, kind, progress)
{
    // How long the game shows it, and a little more.
    private const int Duration = 13_000;

    private Player? m_visitor;
    private long m_freeAt;

    protected override void Use(Player player, string name, MessageReader values)
    {
        switch (name)
        {
            case "RequestEntrance" when World.Now >= m_freeAt && player.Character.Weight >= Character.Fat:
                m_visitor = player;
                m_freeAt = World.Now + Duration;
                Call(player, "EnterShower");
                break;
            case "ChangeState" when player == m_visitor:
                var state = values.Int32();
                CallEveryone("ChangeState", message => message.Int32(state));
                break;
            case "ResetWeight" when player == m_visitor && player.Character.Weight > 0:
                player.Body.SetWeight(0);
                World.Maana.Add(1);
                World.Quests.Progress(player, QuestType.DirtClean);
                break;
            case "RequestEntrance" or "ChangeState" or "ResetWeight":
                break;
            default:
                base.Use(player, name, values);
                break;
        }
    }
}
