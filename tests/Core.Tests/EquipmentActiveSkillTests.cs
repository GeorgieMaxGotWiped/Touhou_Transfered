using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Tests;

public class EquipmentActiveSkillTests
{
    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 5)]
    [InlineData(-1, 4)]
    public void ChargesArePerStageAndCannotGoNegative(int bonus, int expected)
    {
        var def = new CSkillDef { Id = "golem_sword", PerStage = 4 };
        var skill = new EquipmentActiveSkill(def, new PlayerState(288, 500), new BulletManager(),
            new BattleEffects(null), _ => { }, extraCharges: bonus);
        Assert.Equal(expected, skill.Remaining);
        for (int i = 0; i < expected; i++)
            Assert.True(skill.TryActivate(null));
        Assert.False(skill.TryActivate(null));
        Assert.Equal(0, skill.Remaining);
    }

    [Fact]
    public void RefusedLifeCostKeepsChargeAndDamageExpiresAt600()
    {
        var player = new PlayerState(288, 500) { Lives = 1 };
        var effects = new BattleEffects(null);
        var skill = new EquipmentActiveSkill(new CSkillDef { Id = "sword_of_bad_health" },
            player, new BulletManager(), effects, _ => { });
        Assert.False(skill.TryActivate(null));
        Assert.Equal(1, skill.Remaining);
        Assert.Equal(0, effects.BadHealthTimer);
        player.Lives = 3;
        Assert.True(skill.TryActivate(null));
        Assert.Equal((2, 0, 1, 600), (player.Lives, skill.Remaining, effects.LivesLostThisStage, effects.BadHealthTimer));
        for (int i = 0; i < 599; i++) effects.TickTimers();
        Assert.Equal(200, effects.DamagePct);
        effects.TickTimers();
        Assert.Equal(0, effects.DamagePct);
    }
}
