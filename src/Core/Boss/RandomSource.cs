using System.Collections.Generic;

namespace TouhouTransfered.Core.Boss;

/// <summary>
/// 随机源（源版直接用 `random` 全局模块）。
///
/// 两种模式：自己摇（正式运行），或按脚本吐（对拍时把源版的随机数序列灌进来，
/// 这样带随机的符卡也能逐帧对齐——否则一条 `random.uniform` 就能让两边弹幕全错位）。
/// </summary>
public sealed class RandomSource
{
    private readonly System.Random? _rng;
    private readonly IEnumerator<double>? _script;

    public RandomSource(int seed = 20261107)
    {
        _rng = new System.Random(seed);
    }

    public RandomSource(IEnumerable<double> script)
    {
        _script = script.GetEnumerator();
    }

    public double Next()
    {
        if (_script != null)
            return _script.MoveNext() ? _script.Current : 0.0;
        return _rng!.NextDouble();
    }

    /// <summary>源版 `random.uniform(a, b)`。</summary>
    public double Uniform(double a, double b) => a + Next() * (b - a);
}
