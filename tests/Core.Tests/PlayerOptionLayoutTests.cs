using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Session;

namespace TouhouTransfered.Tests;

public class PlayerOptionLayoutTests
{
    [Fact]
    public void MageOptionsScaleWithPowerAndSwitchWingsToHyperionInLcm()
    {
        // Power 0: 1 slot
        var p0Fast = PlayerOptionLayout.Compute(MakeInput("mage", 0, focused: false));
        Assert.Single(p0Fast);
        Assert.Equal(PlayerOptionLayout.SpiritSceptreSprite, p0Fast[0].SpritePath);

        var p0Slow = PlayerOptionLayout.Compute(MakeInput("mage", 0, focused: true));
        Assert.Single(p0Slow);
        Assert.Equal(PlayerOptionLayout.HyperionSprite, p0Slow[0].SpritePath);
        Assert.True(p0Slow[0].GlowPulse);

        // Power 100: 2 core slots (smooth 1->2->3->4->5 progression)
        var p100Fast = PlayerOptionLayout.Compute(MakeInput("mage", 100, focused: false));
        Assert.Equal(2, p100Fast.Count);
        Assert.Equal(2, p100Fast.Count(s => s.SpritePath == PlayerOptionLayout.SpiritSceptreSprite));

        // Power 200: 3 slots (2 wings + 1 core)
        var p200Fast = PlayerOptionLayout.Compute(MakeInput("mage", 200, focused: false));
        Assert.Equal(3, p200Fast.Count);
        Assert.Equal(2, p200Fast.Count(s => s.SpritePath == PlayerOptionLayout.FrozenScytheSprite));
        Assert.Single(p200Fast, s => s.SpritePath == PlayerOptionLayout.SpiritSceptreSprite);

        var p200Slow = PlayerOptionLayout.Compute(MakeInput("mage", 200, focused: true));
        Assert.Equal(3, p200Slow.Count);
        Assert.Equal(2, p200Slow.Count(s => s.SpritePath == PlayerOptionLayout.HyperionSprite));
        Assert.Single(p200Slow, s => s.SpritePath == PlayerOptionLayout.SpiritSceptreSprite);

        // Power 300: 4 slots (2 wings + 2 core)
        var p300Fast = PlayerOptionLayout.Compute(MakeInput("mage", 300, focused: false));
        Assert.Equal(4, p300Fast.Count);
        Assert.Equal(2, p300Fast.Count(s => s.SpritePath == PlayerOptionLayout.FrozenScytheSprite));
        Assert.Equal(2, p300Fast.Count(s => s.SpritePath == PlayerOptionLayout.SpiritSceptreSprite));

        // Power 400: 5 slots (2 wings + 3 core)
        var p400Fast = PlayerOptionLayout.Compute(MakeInput("mage", 400, focused: false));
        Assert.Equal(5, p400Fast.Count);
        Assert.Equal(2, p400Fast.Count(s => s.SpritePath == PlayerOptionLayout.FrozenScytheSprite));
        Assert.Equal(3, p400Fast.Count(s => s.SpritePath == PlayerOptionLayout.SpiritSceptreSprite));

        var p400Slow = PlayerOptionLayout.Compute(MakeInput("mage", 400, focused: true));
        Assert.Equal(5, p400Slow.Count);
        var hyperions = p400Slow.Where(s => s.SpritePath == PlayerOptionLayout.HyperionSprite).ToList();
        Assert.Equal(2, hyperions.Count);
        // Hyperions converge inward to match LCM ray origins
        Assert.True(Math.Abs(hyperions[0].OffsetX) < Math.Abs(p400Fast[0].OffsetX) * 0.6);
    }

    [Fact]
    public void ArcherOptionsUseCenterTerminatorAndWingJujuShortbows()
    {
        foreach (int power in new[] { 0, 100, 200, 300, 400 })
        {
            int expected = 1 + power / 100;
            var slots = PlayerOptionLayout.Compute(MakeInput("archer", power, focused: false, explosiveReady: true));
            Assert.Equal(expected, slots.Count);
            Assert.Single(slots, s => s.SpritePath == PlayerOptionLayout.TerminatorSprite && s.GlowPulse);
            Assert.Equal(expected - 1, slots.Count(s => s.SpritePath == PlayerOptionLayout.JujuShortbowSprite));
        }
    }

    [Theory]
    [InlineData("tank", PlayerOptionLayout.AxeOfTheShreddedSprite, PlayerOptionLayout.SoulWhipSprite)]
    [InlineData("frozen_blaze", PlayerOptionLayout.SpiritBowSprite, PlayerOptionLayout.BlazePetSprite)]
    public void TankAndFrozenBlazeScaleFixedAndTrackingOptionsWithPower(
        string key, string fixedSprite, string trackingSprite)
    {
        var p0 = PlayerOptionLayout.Compute(MakeInput(key, 0, focused: false));
        Assert.Single(p0);
        Assert.Equal(fixedSprite, p0[0].SpritePath);

        // Combat tracking unlocks at 1.00 (100), not the legacy magic number 15
        var p15 = PlayerOptionLayout.Compute(MakeInput(key, 15, focused: false));
        Assert.Single(p15);
        Assert.Equal(fixedSprite, p15[0].SpritePath);

        var p100 = PlayerOptionLayout.Compute(MakeInput(key, 100, focused: false));
        Assert.Equal(3, p100.Count);
        Assert.Equal(2, p100.Count(s => s.SpritePath == fixedSprite));
        Assert.Single(p100, s => s.SpritePath == trackingSprite);

        var p200 = PlayerOptionLayout.Compute(MakeInput(key, 200, focused: false));
        Assert.Equal(4, p200.Count);
        Assert.Equal(2, p200.Count(s => s.SpritePath == fixedSprite));
        Assert.Equal(2, p200.Count(s => s.SpritePath == trackingSprite));

        var p300 = PlayerOptionLayout.Compute(MakeInput(key, 300, focused: false));
        Assert.Equal(5, p300.Count);
        Assert.Equal(3, p300.Count(s => s.SpritePath == fixedSprite));
        Assert.Equal(2, p300.Count(s => s.SpritePath == trackingSprite));

        var p400 = PlayerOptionLayout.Compute(MakeInput(key, 400, focused: false));
        Assert.Equal(6, p400.Count);
        Assert.Equal(3, p400.Count(s => s.SpritePath == fixedSprite));
        Assert.Equal(3, p400.Count(s => s.SpritePath == trackingSprite));
    }

    [Fact]
    public void LovingPrefixAdjustsFixedAndTrackingOptionCounts()
    {
        // Tank at power 100 normally has 2 fixed + 1 tracking
        var baseSlots = PlayerOptionLayout.Compute(MakeInput("tank", 100, focused: false));
        Assert.Equal(3, baseSlots.Count);

        var plus = PlayerOptionLayout.Compute(new PlayerOptionInput
        {
            CharacterKey = "tank",
            Power = 100,
            Focused = false,
            FixedBulletAdd = 1,
            TrackingBulletAdd = 1,
            UseCharacterAbilities = true,
        });
        Assert.Equal(3, plus.Count(s => s.Kind != PlayerOptionKind.Tracking));
        Assert.Equal(2, plus.Count(s => s.Kind == PlayerOptionKind.Tracking));

        var minus = PlayerOptionLayout.Compute(new PlayerOptionInput
        {
            CharacterKey = "tank",
            Power = 300,
            Focused = false,
            FixedBulletAdd = -1,
            TrackingBulletAdd = -1,
            UseCharacterAbilities = true,
        });
        Assert.Equal(2, minus.Count(s => s.Kind != PlayerOptionKind.Tracking));
        Assert.Single(minus, s => s.Kind == PlayerOptionKind.Tracking);
    }

    [Fact]
    public void AllOptionsAvoidHitboxAndHaveNonEmptySpritePaths()
    {
        int[] powers = { 0, 100, 200, 300, 400 };
        foreach (string key in PlayerCharacters.Keys)
        {
            foreach (int power in powers)
            {
                foreach (bool focused in new[] { false, true })
                {
                    IReadOnlyList<PlayerOptionSlot> slots = PlayerOptionLayout.Compute(MakeInput(key, power, focused));
                    Assert.NotEmpty(slots);
                    foreach (PlayerOptionSlot slot in slots)
                    {
                        Assert.False(string.IsNullOrWhiteSpace(slot.SpritePath));
                        double dist = Math.Sqrt(slot.OffsetX * slot.OffsetX + slot.OffsetY * slot.OffsetY);
                        Assert.True(dist >= 14.0,
                            $"{key} power={power} focused={focused} slot={slot.Id} too close to hitbox: {dist:0.##}");
                    }
                }
            }
        }
    }

    [Fact]
    public void EmitterAlignedWithOptionsWhenAbilitiesEnabledAndUnchangedWhenDisabled()
    {
        const double px = 288.0;
        const double py = 590.0;

        // 1) Parity mode (UseCharacterAbilities = false) keeps legacy offsets
        var legacyFb = new PlayerShotEmitter(PlayerShotSpec.Get("frozen_blaze"));
        var legacyBullets = new BulletManager();
        legacyFb.Fire(legacyBullets, new PlayerShotContext
        {
            PlayerX = px,
            PlayerY = py,
            Power = 400,
            Focused = true,
            UseCharacterAbilities = false,
        });
        var spec = PlayerShotSpec.Get("frozen_blaze");
        (double Dx, double Dy)[] legacyFixed = spec.SpawnOffsets(3, focused: true);
        double[] legacyTrack = spec.TrackingOffsets(2);
        Assert.Equal(5, legacyBullets.PlayerBullets.Count);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(px + legacyFixed[i].Dx, legacyBullets.PlayerBullets[i].X, 6);
            Assert.Equal(py - 8.0 + legacyFixed[i].Dy, legacyBullets.PlayerBullets[i].Y, 6);
        }
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(px + legacyTrack[i], legacyBullets.PlayerBullets[3 + i].X, 6);
            Assert.Equal(py - 12.0, legacyBullets.PlayerBullets[3 + i].Y, 6);
        }

        // 2) Combat mode (UseCharacterAbilities = true) spawns directly from each option slot
        var fbEmitter = new PlayerShotEmitter(PlayerShotSpec.Get("frozen_blaze"));
        var fbBullets = new BulletManager();
        fbEmitter.Fire(fbBullets, new PlayerShotContext
        {
            PlayerX = px,
            PlayerY = py,
            Power = 400,
            Focused = true,
            UseCharacterAbilities = true,
        });
        IReadOnlyList<PlayerOptionSlot> fbSlots = PlayerOptionLayout.Compute(MakeInput("frozen_blaze", 400, focused: true));
        Assert.Equal(fbSlots.Count, fbBullets.PlayerBullets.Count);
        for (int i = 0; i < fbSlots.Count; i++)
        {
            Assert.Equal(px + fbSlots[i].OffsetX, fbBullets.PlayerBullets[i].X, 6);
            Assert.Equal(py + fbSlots[i].OffsetY, fbBullets.PlayerBullets[i].Y, 6);
        }
    }

    private static PlayerOptionInput MakeInput(
        string key, int power, bool focused, bool explosiveReady = false, int axeStacks = 0) => new()
    {
        CharacterKey = key,
        Power = power,
        Focused = focused,
        UseCharacterAbilities = true,
        ExplosiveReady = explosiveReady,
        AxeStacks = axeStacks,
    };
}
