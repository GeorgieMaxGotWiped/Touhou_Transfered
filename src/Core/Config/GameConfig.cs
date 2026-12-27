using System;

namespace TouhouTransfered.Core.Config;

/// <summary>
/// 用户配置（对应源项目根目录的 config.json）。
/// 字段、默认值与校验规则逐条对齐 src/engine/settings.py 的 load_user_config()，
/// 这样 Python 版写出的存档 Godot 版能原样读取，反过来也一样（验收 A5）。
/// </summary>
public sealed class GameConfig
{
    // --- 源版常量（src/engine/settings.py）---
    public const double MusicVolumeDefault = 0.8;
    public const double SfxVolumeDefault = 0.7;
    public const double GameSpeedDefault = 1.0;
    public const double GameSpeedMin = 0.25;
    public const double GameSpeedMax = 2.0;
    public const double GameSpeedStep = 0.25;

    public const string LatestArtSet = "5th";
    public const string BossArtDefault = LatestArtSet;
    public const string PlayerCharacterDefault = "mage";
    public const string ScaleModeDefault = "fill";
    public const bool FullscreenDefault = false;
    public const int ResolutionIndexDefault = 1;
    public const int RenderScaleIndexDefault = 2;

    /// <summary>BOSS_ART_SETS：套组顺序 = 设置界面的切换顺序。</summary>
    public static readonly string[] BossArtSets = { "new", "another", LatestArtSet };

    /// <summary>PLAYER_CHARACTER_KEYS：自机登记表顺序。</summary>
    public static readonly string[] PlayerCharacterKeys = { "mage", "archer", "tank", "frozen_blaze" };

    /// <summary>SCALE_MODES：integer=整数倍 / fill=等比填充。</summary>
    public static readonly string[] ScaleModes = { "integer", "fill" };

    public double MusicVolume { get; set; } = MusicVolumeDefault;
    public double SfxVolume { get; set; } = SfxVolumeDefault;
    public double GameSpeed { get; set; } = GameSpeedDefault;
    public string BossArt { get; set; } = BossArtDefault;
    public int ResolutionIndex { get; set; } = ResolutionIndexDefault;
    public string PlayerCharacter { get; set; } = PlayerCharacterDefault;
    public string ScaleMode { get; set; } = ScaleModeDefault;
    public bool Fullscreen { get; set; } = FullscreenDefault;
    public int RenderScaleIndex { get; set; } = RenderScaleIndexDefault;

    public StretchMode Mode => ScaleMode == "integer" ? StretchMode.Integer : StretchMode.Fill;

    public GameConfig Clone() => (GameConfig)MemberwiseClone();

    /// <summary>把越界值收回合法区间（读档与运行时改值共用）。</summary>
    public void Normalize()
    {
        MusicVolume = Math.Clamp(MusicVolume, 0.0, 1.0);
        SfxVolume = Math.Clamp(SfxVolume, 0.0, 1.0);
        GameSpeed = Math.Round(Math.Clamp(GameSpeed, GameSpeedMin, GameSpeedMax), 2, MidpointRounding.ToEven);
        if (Array.IndexOf(BossArtSets, BossArt) < 0) BossArt = BossArtDefault;
        if (Array.IndexOf(PlayerCharacterKeys, PlayerCharacter) < 0) PlayerCharacter = PlayerCharacterDefault;
        if (Array.IndexOf(ScaleModes, ScaleMode) < 0) ScaleMode = ScaleModeDefault;
        if (ResolutionIndex < 0 || ResolutionIndex >= Display.DisplayOptions.Resolutions.Length)
            ResolutionIndex = ResolutionIndexDefault;
        if (RenderScaleIndex < 0 || RenderScaleIndex >= Display.DisplayOptions.RenderScales.Length)
            RenderScaleIndex = RenderScaleIndexDefault;
    }
}
