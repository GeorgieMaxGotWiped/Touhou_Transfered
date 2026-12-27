using System;
using System.IO;
using System.Text;
using TouhouTransfered.Core.Config;

namespace TouhouTransfered.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    public void Dispose() => File.Delete(_file);

    [Fact]
    public void MissingFileUsesDefaultsWithoutWriting()
    {
        var config = ConfigStore.Load(_file, out string error);
        Assert.Empty(error);
        Assert.False(File.Exists(_file));
        Assert.Equal((0.8, 0.7, 1d), (config.MusicVolume, config.SfxVolume, config.GameSpeed));
        Assert.Equal((GameConfig.LatestArtSet, "mage"), (config.BossArt, config.PlayerCharacter));
        Assert.Equal((1, "fill", false, 2),
            (config.ResolutionIndex, config.ScaleMode, config.Fullscreen, config.RenderScaleIndex));
    }

    [Fact]
    public void RoundTripUsesPythonFieldOrderUtf8AndCrLf()
    {
        const string expected = """
            {
              "music_volume": 0.9,
              "sfx_volume": 0.51,
              "game_speed": 1.0,
              "boss_art": "another",
              "resolution_index": 3,
              "player_character": "mage",
              "scale_mode": "integer",
              "fullscreen": false,
              "render_scale_index": 2
            }
            """;
        var config = new GameConfig
        {
            MusicVolume = 0.9, SfxVolume = 0.51, BossArt = "another",
            ResolutionIndex = 3, ScaleMode = "integer"
        };
        ConfigStore.Save(_file, config);
        byte[] bytes = Encoding.UTF8.GetBytes(expected.ReplaceLineEndings("\r\n"));
        Assert.Equal(bytes, File.ReadAllBytes(_file));
        var loaded = ConfigStore.Load(_file, out string error);
        Assert.Empty(error);
        Assert.Equal(bytes, ConfigStore.Serialize(loaded));
    }

    [Fact]
    public void IgnoresInvalidFieldsButPreservesValidOnes()
    {
        File.WriteAllText(_file, """
            {"music_volume":"loud","sfx_volume":0.5,"game_speed":0.5,"scale_mode":"zoom",
             "resolution_index":9,"fullscreen":"yes","render_scale_index":1,"unknown_key":1}
            """);
        var config = ConfigStore.Load(_file, out string error);
        Assert.Empty(error);
        Assert.Equal((0.8, 0.5, 0.5), (config.MusicVolume, config.SfxVolume, config.GameSpeed));
        Assert.Equal(("fill", 1, false, 1),
            (config.ScaleMode, config.ResolutionIndex, config.Fullscreen, config.RenderScaleIndex));
    }

    [Theory]
    [InlineData("{ this is not json")]
    [InlineData("[]")]
    public void BadDocumentReturnsDefaultsAndWarning(string text)
    {
        File.WriteAllText(_file, text);
        var config = ConfigStore.Load(_file, out string error);
        Assert.NotEmpty(error);
        Assert.Equal(ConfigStore.Serialize(new GameConfig()), ConfigStore.Serialize(config));
    }
}
