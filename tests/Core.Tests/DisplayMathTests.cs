using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Tests;

public class DisplayMathTests
{
    [Theory]
    [InlineData(1920, 1440, StretchMode.Integer, 2)]
    [InlineData(1920, 1080, StretchMode.Integer, 1)]
    [InlineData(1919, 1439, StretchMode.Integer, 2)] // 2% 容差
    [InlineData(960, 720, StretchMode.Integer, 1)]
    [InlineData(1920, 1080, StretchMode.Fill, 1.5)]
    public void FitScale(int width, int height, StretchMode mode, double expected) =>
        Assert.Equal(expected, DisplayMath.FitScale(width, height, 960, 720, mode), 9);

    [Theory]
    [InlineData(StretchMode.Fill, 240, 0, 1440, 1080, 1.5)]
    [InlineData(StretchMode.Integer, 480, 180, 960, 720, 1)]
    public void CentersCanvasAndMapsCorners(StretchMode mode, int x, int y, int w, int h, double scale)
    {
        var rect = DisplayMath.Compute(1920, 1080, 960, 720, mode);
        Assert.Equal((x, y, w, h, scale), (rect.X, rect.Y, rect.Width, rect.Height, rect.Scale));
        Assert.Equal((0d, 0d), DisplayMath.WindowToLogical(x, y, rect));
        Assert.Equal((960d, 720d), DisplayMath.WindowToLogical(x + w, y + h, rect));
    }
}
