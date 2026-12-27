using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Enemy;

/// <summary>一波敌人：延迟若干帧后才「生成」，全部死亡后本波才算清空。</summary>
public sealed class EnemyWave
{
    public readonly List<EnemyEntity> Enemies;
    public readonly int Delay;
    public readonly string Name;

    public bool Spawned;
    public int DelayTimer;

    public EnemyWave(IEnumerable<EnemyEntity> enemies, int delay = 0, string name = "")
    {
        Enemies = new List<EnemyEntity>(enemies);
        Delay = delay;
        Name = name;
        DelayTimer = delay;
    }

    public void Update()
    {
        if (Spawned)
            return;

        // 注意：源版延迟 0 的波次也要等到第一次 update 才生成
        DelayTimer--;
        if (DelayTimer <= 0)
            Spawned = true;
    }

    public bool AllDead
    {
        get
        {
            if (!Spawned)
                return false;
            foreach (EnemyEntity e in Enemies)
            {
                if (e.Alive)
                    return false;
            }

            return true;
        }
    }
}

/// <summary>
/// 敌机管理器，对齐源版 `EnemyManager`：顺序波次 + 时间轴波次两条线。
///
/// 一个容易搞错的点：`ActiveEnemies` 是**每帧重建**的，而不是长期持有的列表。
/// 顺序波次只在「当前这一波」里贡献敌人，时间轴波次一旦生成就长期贡献。
/// 所以敌人对象不归管理器所有，管理器只负责决定这一帧谁在场。
/// </summary>
public sealed class EnemyManager
{
    public readonly List<EnemyWave> Waves = new();
    public readonly List<(int StartTime, EnemyWave Wave)> TimedWaves = new();
    public readonly List<EnemyEntity> ActiveEnemies = new();

    public int CurrentWaveIndex;
    public bool WaveComplete;
    public int StageTime;

    private int _nextId;

    public void AddWave(EnemyWave wave) => Waves.Add(wave);

    public void AddTimedWave(int startTime, EnemyWave wave) => TimedWaves.Add((startTime, wave));

    public void Update(double dt, BulletManager bulletManager, double playerX, double playerY)
    {
        StageTime++;
        ActiveEnemies.Clear();

        foreach ((int t, EnemyWave wave) in TimedWaves)
        {
            if (!wave.Spawned && StageTime >= t)
                wave.Spawned = true;
        }

        if (CurrentWaveIndex < Waves.Count)
        {
            EnemyWave wave = Waves[CurrentWaveIndex];
            wave.Update();
            if (wave.Spawned)
                ActiveEnemies.AddRange(wave.Enemies);
            if (wave.AllDead)
            {
                CurrentWaveIndex++;
                if (CurrentWaveIndex >= Waves.Count)
                    WaveComplete = true;
            }
        }
        else
        {
            WaveComplete = true;
        }

        foreach ((int _, EnemyWave wave) in TimedWaves)
        {
            if (wave.Spawned)
                ActiveEnemies.AddRange(wave.Enemies);
        }

        // 遍历快照：敌人射击会往 bulletManager 里塞弹，不会动本列表，
        // 但子类可能在自己 update 里改 Alive，所以先拷一份索引。
        int count = ActiveEnemies.Count;
        for (int i = 0; i < count; i++)
        {
            EnemyEntity enemy = ActiveEnemies[i];
            if (!enemy.Alive)
                continue;

            AssignId(enemy);
            enemy.Update(dt, playerX, playerY);
            if (enemy.CanShoot())
                enemy.Shoot(bulletManager, playerX, playerY);
        }

        foreach (EnemyEntity enemy in ActiveEnemies)
            if (enemy is SkeletorEnemy skeletor)
                skeletor.EmitTransformationBurst(bulletManager);
    }

    /// <summary>给新生成的敌人分配 id（子弹归属、事件记录都用它）。</summary>
    public int AssignId(EnemyEntity enemy)
    {
        if (enemy.Id < 0)
            enemy.Id = _nextId++;
        return enemy.Id;
    }

    public int AssignIds(EnemyWave wave)
    {
        foreach (EnemyEntity e in wave.Enemies)
            AssignId(e);
        return wave.Enemies.Count;
    }

    public bool IsCleared()
    {
        if (!WaveComplete)
            return false;
        foreach ((int _, EnemyWave wave) in TimedWaves)
        {
            if (!wave.AllDead)
                return false;
        }

        return true;
    }

    /// <summary>立即撤走全部小怪（Boss 接管战场前清场）。</summary>
    public void DismissAll()
    {
        foreach (EnemyWave wave in Waves)
        {
            foreach (EnemyEntity e in wave.Enemies)
                e.Alive = false;
            wave.Spawned = true;
        }

        foreach ((int _, EnemyWave wave) in TimedWaves)
        {
            foreach (EnemyEntity e in wave.Enemies)
                e.Alive = false;
            wave.Spawned = true;
        }

        ActiveEnemies.Clear();
        CurrentWaveIndex = Waves.Count;
        WaveComplete = true;
    }

    /// <summary>让已出场的在场敌机平滑撤离，并取消尚未刷出的后续波次。</summary>
    public void RetreatActiveAndCancelPending()
    {
        foreach (EnemyWave wave in Waves)
        {
            if (wave.Spawned)
            {
                foreach (EnemyEntity e in wave.Enemies)
                    if (e.Alive)
                        e.TriggerRetreat();
            }
            else
            {
                foreach (EnemyEntity e in wave.Enemies)
                    e.Alive = false;
                wave.Spawned = true;
            }
        }

        foreach ((int _, EnemyWave wave) in TimedWaves)
        {
            if (wave.Spawned)
            {
                foreach (EnemyEntity e in wave.Enemies)
                    if (e.Alive)
                        e.TriggerRetreat();
            }
            else
            {
                foreach (EnemyEntity e in wave.Enemies)
                    e.Alive = false;
                wave.Spawned = true;
            }
        }

        CurrentWaveIndex = Waves.Count;
        WaveComplete = true;
    }

    public void Reset()
    {
        Waves.Clear();
        TimedWaves.Clear();
        ActiveEnemies.Clear();
        CurrentWaveIndex = 0;
        WaveComplete = false;
        StageTime = 0;
    }

    /// <summary>当前在场的活敌人，转成碰撞系统的目标列表。</summary>
    public List<ICombatTarget> GetCombatTargets()
    {
        var list = new List<ICombatTarget>(ActiveEnemies.Count);
        foreach (EnemyEntity e in ActiveEnemies)
        {
            if (e.Alive)
                list.Add(e);
        }

        return list;
    }

    /// <summary>当前在场的活敌人（结算用）。</summary>
    public List<EnemyEntity> GetActiveEnemies()
    {
        var list = new List<EnemyEntity>(ActiveEnemies.Count);
        foreach (EnemyEntity e in ActiveEnemies)
        {
            if (e.Alive)
                list.Add(e);
        }

        return list;
    }
}
