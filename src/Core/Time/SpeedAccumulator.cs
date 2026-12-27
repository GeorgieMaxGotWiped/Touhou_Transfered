using System;
using TouhouTransfered.Core.Config;

namespace TouhouTransfered.Core.Time;

/// <summary>
/// 游戏流速的「子步进累加器」，逐行对齐源版 Game._update() 的 _speed_accum 逻辑：
///
///   每渲染帧 _accum += game_speed; steps = int(_accum); _accum -= steps;
///   单帧最多追赶 4 步；高速时中间子步会清掉一次性输入（避免 Bomb 重复触发）。
///
/// 注意源版不是固定步长：每一步传给 state.update() 的 dt 仍是**本帧真实耗时**，
/// 流速只控制「这一帧跑几步」。所以这里也不做 1/60 定步长——照抄才对得上手感。
/// </summary>
public sealed class SpeedAccumulator
{
    public const int MaxStepsPerFrame = 4;

    public double Speed { get; private set; } = GameConfig.GameSpeedDefault;
    public double Accumulator { get; private set; }

    /// <summary>本帧实际执行的逻辑步数（0 表示这一帧没有推进逻辑）。</summary>
    public int LastSteps { get; private set; }

    public void SetSpeed(double speed)
    {
        Speed = Math.Round(
            Math.Clamp(speed, GameConfig.GameSpeedMin, GameConfig.GameSpeedMax),
            2, MidpointRounding.ToEven);
    }

    public void AdjustSpeed(double delta) => SetSpeed(Speed + delta);

    public void ResetSpeed() => SetSpeed(GameConfig.GameSpeedDefault);

    /// <summary>本帧要跑几步。调用方在每步之后自行处理「一次性输入只在首步生效」。</summary>
    public int Advance()
    {
        Accumulator += Speed;
        int steps = (int)Accumulator;
        if (steps <= 0)
        {
            LastSteps = 0;
            return 0;
        }

        Accumulator -= steps;
        if (steps > MaxStepsPerFrame)
        {
            steps = MaxStepsPerFrame;
            Accumulator = Math.Min(Accumulator, 1.0);
        }

        LastSteps = steps;
        return steps;
    }

    /// <summary>状态切换发生在某个子步内：清空累计，避免新状态在同一渲染帧被多跑一步。</summary>
    public void ResetAccumulator() => Accumulator = 0.0;
}
