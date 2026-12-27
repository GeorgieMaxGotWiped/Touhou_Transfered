namespace TouhouTransfered.Core.Config;

/// <summary>缩放模式：对应源版 SCALE_MODES 的 "integer" / "fill"。</summary>
public enum StretchMode
{
    /// <summary>整数倍放大，可能留较大黑边。</summary>
    Integer = 0,

    /// <summary>等比填充，黑边最小，允许小数倍。</summary>
    Fill = 1,
}
