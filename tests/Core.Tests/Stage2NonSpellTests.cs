using System;
using System.Linq;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Player;
using TouhouTransfered.Core.Stage;

namespace TouhouTransfered.Tests;

public class Stage2NonSpellTests
{
    private const double Dt = 1.0 / 60.0;
    private const double PlayerY = 590.0;

    [Fact]
    public void EnderDragonHasAllThreeNonSpellsWired()
    {
        BossEntity dragon = StageCatalog2.Stage2().CreateBoss!.Invoke();

        Assert.True(dragon.NonSpellFuncs.ContainsKey(0));
        Assert.True(dragon.NonSpellFuncs.ContainsKey(1));
        Assert.True(dragon.NonSpellFuncs.ContainsKey(2));
        Assert.Equal((NonSpellPattern)Stage2Spells.NonSpellEnderDragon1, dragon.NonSpellFuncs[0]);
        Assert.Equal((NonSpellPattern)Stage2Spells.NonSpellEnderDragon2, dragon.NonSpellFuncs[1]);
        Assert.Equal((NonSpellPattern)Stage2Spells.NonSpellEnderDragon3, dragon.NonSpellFuncs[2]);
    }

    [Theory]
    [InlineData(0, 2400)]
    [InlineData(1, 2400)]
    [InlineData(2, 2400)]
    public void EnderDragonNonSpellsAreFairNativeUntintedAndHaveNoSafeSpots(int index, int frames)
    {
        BossEntity dragon = StageCatalog2.Stage2().CreateBoss!.Invoke();
        var bullets = new BulletManager();
        dragon.Entering = false;
        dragon.ArmCombat(0);
        dragon.CurrentSpellIndex = index;
        dragon.Phase = BossPhase.NonSpell;
        dragon.NonSpellTimer = 0;

        // 测试低速横移可达性与无固定安地（x = 32..544，每 2px 一格）
        const int positions = 257;
        var reachable = new bool[positions];
        var next = new bool[positions];
        var reachableComfy = new bool[positions];
        var nextComfy = new bool[positions];
        var threatened = new bool[positions];
        reachable[positions / 2] = true;
        reachableComfy[positions / 2] = true;

        bool nativeOnly = true;
        bool singleShapePerPart = true;
        bool smallHitboxPreserved = true;
        double maxSpeedAtPlayer = 0.0;
        int peakActive = 0;

        for (int f = 0; f < frames; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            dragon.Update(Dt, bullets, 288.0, PlayerY);
            bullets.Compact();

            peakActive = Math.Max(peakActive, bullets.EnemyAlive);

            for (int i = 0; i < positions; i++)
            {
                next[i] = reachable[i] || (i > 0 && reachable[i - 1]) || (i + 1 < positions && reachable[i + 1]);
                nextComfy[i] = reachableComfy[i] || (i > 0 && reachableComfy[i - 1]) || (i + 1 < positions && reachableComfy[i + 1]);
            }

            foreach (BulletEntity b in bullets.EnemyBullets)
            {
                if (!b.Alive || b.CancelTimer > 0)
                    continue;

                if (b.SpriteTint != null || b.ModulateAtlasWithColor || b.HasCustomSprite)
                    nativeOnly = false;

                if (b.Kind is not (BulletKind.Scale or BulletKind.Big or BulletKind.Rice or BulletKind.Circle or BulletKind.Arrow))
                    singleShapePerPart = false;

                if (b.Kind != BulletKind.Big && b.Radius > 2.6)
                    smallHitboxPreserved = false;

                if (Math.Abs(b.Y - PlayerY) <= b.CollisionRadius + PlayerState.DefaultHitboxRadius + 12.0)
                {
                    for (int i = 0; i < positions; i++)
                    {
                        if (BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius + 12.0))
                            nextComfy[i] = false;
                    }
                }

                if (Math.Abs(b.Y - PlayerY) > b.CollisionRadius + PlayerState.DefaultHitboxRadius)
                    continue;

                maxSpeedAtPlayer = Math.Max(maxSpeedAtPlayer, Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy));
                for (int i = 0; i < positions; i++)
                {
                    if (!BulletManager.HitsPlayer(b, 32.0 + 2.0 * i, PlayerY, PlayerState.DefaultHitboxRadius))
                        continue;
                    threatened[i] = true;
                    next[i] = false;
                }
            }

            (reachable, next) = (next, reachable);
            (reachableComfy, nextComfy) = (nextComfy, reachableComfy);
        }

        Assert.True(nativeOnly, $"NonSpell {index} used tint or custom sprite.");
        Assert.True(singleShapePerPart);
        Assert.True(smallHitboxPreserved, $"NonSpell {index} had small bullet radius > 2.6.");
        Assert.InRange(peakActive, 40, 180);
        Assert.True(maxSpeedAtPlayer <= 3.2, $"NonSpell {index} maxSpeedAtPlayer={maxSpeedAtPlayer:F2}");
        int missedCount = threatened.Count(hit => !hit);
        string missedSample = string.Join(",", Enumerable.Range(0, positions).Where(i => !threatened[i]).Take(15).Select(i => 32 + 2 * i));
        Assert.True(threatened.All(hit => hit), $"NonSpell {index} left {missedCount}/257 safe spots at y={PlayerY} (e.g. x={missedSample}).");
        Assert.True(reachable.Any(open => open), $"NonSpell {index} had no reachable path.");
        Assert.True(reachableComfy.Any(open => open), $"NonSpell {index} had no +12px comfy path.");
    }

    [Theory]
    [InlineData(1, 48)]
    [InlineData(2, 106)]
    public void FormThenMoveNonSpellsDoNotLeakAfterBombCancel(int index, int cancelAtFrame)
    {
        BossEntity dragon = StageCatalog2.Stage2().CreateBoss!.Invoke();
        var bullets = new BulletManager();
        dragon.Entering = false;
        dragon.ArmCombat(0);
        dragon.CurrentSpellIndex = index;
        dragon.Phase = BossPhase.NonSpell;
        dragon.NonSpellTimer = 0;

        for (int f = 0; f < cancelAtFrame; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            dragon.Update(Dt, bullets, 288.0, PlayerY);
            bullets.Compact();
        }

        Assert.True(bullets.EnemyAlive > 0);
        bullets.CancelAllEnemyBullets(288.0, PlayerY);

        for (int f = 0; f < 40; f++)
        {
            bullets.Update(Dt, 288.0, PlayerY);
            bullets.Compact();
        }

        Assert.Equal(0, bullets.EnemyAlive);
    }
}
