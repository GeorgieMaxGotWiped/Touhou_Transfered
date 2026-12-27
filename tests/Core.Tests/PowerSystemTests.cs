using System;
using System.Linq;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Items;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;

namespace TouhouTransfered.Tests;

public class PowerSystemTests
{
    [Fact]
    public void RunStateStartsAtOneHundredAndPenalizesMissWithFloor()
    {
        var normal = RunState.Create("mage", Difficulties.DefaultKey, extra: false);
        Assert.Equal(RunState.StartPower, normal.Power);
        Assert.Equal(100, normal.Power);

        var extra = RunState.Create("mage", Difficulties.DefaultKey, extra: true);
        Assert.Equal(RunState.FullPower, extra.Power);
        Assert.Equal(400, extra.Power);

        extra.OnMiss();
        Assert.Equal(320, extra.Power);

        extra.Power = 130;
        extra.OnMiss();
        Assert.Equal(RunState.MissPowerFloor, extra.Power);

        // Debug power below floor must not be artificially raised on miss
        var low = RunState.Create("mage", Difficulties.DefaultKey, power: 40);
        low.OnMiss();
        Assert.Equal(40, low.Power);
    }

    [Fact]
    public void PickupSupportsBigPowerCoinConversionLatchedPocAndWallBounce()
    {
        var small = Pickup.Power(100, 100);
        var big = Pickup.BigPower(100, 100);
        Assert.Equal(PickupKind.Power, small.Kind);
        Assert.Equal(Pickup.SmallPowerValue, small.Value);
        Assert.Equal(Pickup.SmallPowerSize, small.Size);
        Assert.Equal(PickupKind.PowerBig, big.Kind);
        Assert.Equal(Pickup.BigPowerValue, big.Value);
        Assert.Equal(Pickup.BigPowerSize, big.Size);

        big.ConvertToCoin(Pickup.BigCoinValue);
        Assert.Equal(PickupKind.Coin, big.Kind);
        Assert.Equal(Pickup.BigCoinValue, big.Value);
        Assert.True(big.Size > small.Size);

        // Wall bounce keeps fanned drops inside play area
        var leftEdge = Pickup.Power(20, 200, vx: -10.0, vy: -3.5);
        leftEdge.Update(670, 576);
        Assert.Equal(16.0, leftEdge.X);
        Assert.True(leftEdge.Vx > 0.0);

        // Latched POC auto-collect never times out and reaches player smoothly
        var latched = Pickup.Power(200, 400);
        latched.LatchAutoCollect(fromPoc: true);
        Assert.True(latched.AutoCollect);
        Assert.True(latched.CollectedByPoc);
        for (int i = 0; i < 60; i++)
            latched.MoveToward(200, 620, Pickup.PocCollectSpeed);
        Assert.True(latched.Alive);
        Assert.Equal(200, latched.X, 4);
        Assert.Equal(620, latched.Y, 4);
    }

    [Theory]
    [InlineData("tank")]
    [InlineData("frozen_blaze")]
    public void CombatTrackingFiresEveryShotWithoutHomingSkipAndMatchesFullPowerDamage(string charKey)
    {
        foreach (int power in new[] { 100, 200, 300, 400 })
        {
            var emitter = new PlayerShotEmitter(PlayerShotSpec.Get(charKey));
            var bullets = new BulletManager();
            int expectedHoming = power switch { 100 => 1, 200 or 300 => 2, _ => 3 };

            for (int shot = 0; shot < 2; shot++)
            {
                bullets.PlayerBullets.Clear();
                emitter.Fire(bullets, new PlayerShotContext
                {
                    PlayerX = 288,
                    PlayerY = 590,
                    Power = power,
                    Focused = false,
                    UseCharacterAbilities = true,
                });
                int homingCount = bullets.PlayerBullets.Count(b => b.Homing);
                Assert.Equal(expectedHoming, homingCount);
            }
        }

        // At 400 power, combat tracking damage ratio equals legacy full-power 2/3
        var spec = PlayerShotSpec.Get(charKey);
        var combatEmitter = new PlayerShotEmitter(spec);
        var combatBullets = new BulletManager();
        combatEmitter.Fire(combatBullets, new PlayerShotContext
        {
            PlayerX = 288,
            PlayerY = 590,
            Power = 400,
            Focused = false,
            UseCharacterAbilities = true,
        });
        double combatHomingDmg = combatBullets.PlayerBullets.First(b => b.Homing).Damage;
        double expectedMult = charKey == "tank" ? 0.65 : 0.80;
        double expectedDmg = PlayerShotEmitter.BulletPlayerDamage * spec.DamageMult * (2.0 / 3.0) * expectedMult;
        Assert.Equal(expectedDmg, combatHomingDmg, 6);
    }

    [Fact]
    public void LegacyParityModeStillUsesTrackingMinPower15AndHomingSkip()
    {
        var emitter = new PlayerShotEmitter(PlayerShotSpec.Get("frozen_blaze"));
        var bullets = new BulletManager();

        emitter.Fire(bullets, new PlayerShotContext
        {
            PlayerX = 288, PlayerY = 590, Power = 15, Focused = false, UseCharacterAbilities = false,
        });
        Assert.Equal(2, bullets.PlayerBullets.Count(b => b.Homing));

        bullets.PlayerBullets.Clear();
        emitter.Fire(bullets, new PlayerShotContext
        {
            PlayerX = 288, PlayerY = 590, Power = 15, Focused = false, UseCharacterAbilities = false,
        });
        Assert.Equal(0, bullets.PlayerBullets.Count(b => b.Homing));
    }

    [Fact]
    public void FrozenBlazeAuraRadiusScalesAcrossPowerTiers()
    {
        var state = new CharacterAbilityState("frozen_blaze");
        state.Tick(focused: false, power: 100);
        Assert.Equal(CharacterAbilityState.FbAuraBaseRadius, state.AuraRadius);

        state.Tick(focused: false, power: 200);
        Assert.Equal(CharacterAbilityState.FbAuraTier2Radius, state.AuraRadius);

        state.Tick(focused: false, power: 300);
        Assert.Equal(CharacterAbilityState.FbAuraFocusRadius, state.AuraRadius);

        state.Tick(focused: false, power: 400);
        Assert.Equal(CharacterAbilityState.FbAuraFullPowerRadius, state.AuraRadius);
    }
}
