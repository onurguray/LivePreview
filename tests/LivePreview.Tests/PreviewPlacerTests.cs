using System.Drawing;

namespace LivePreview.Tests;

public class PreviewPlacerTests
{
    private static readonly Rectangle Screen = new(0, 0, 1920, 1032);
    private static readonly Size Wide = new(400, 225);

    [Theory]
    [InlineData(1920, 1080, 400, 225)]
    [InlineData(1080, 1920, 225, 400)]
    [InlineData(200, 100, 200, 100)] // small videos are not enlarged
    public void Fit_keeps_aspect_ratio(int w, int h, int expectedW, int expectedH) =>
        Assert.Equal(new Size(expectedW, expectedH), PreviewPlacer.Fit(w, h, 400));

    [Fact]
    public void Centered_above_cursor_when_there_is_room() =>
        Assert.Equal(new Rectangle(800, 259, 400, 225), PreviewPlacer.Place(new Point(1000, 500), Wide, Screen, 16));

    [Fact]
    public void Below_cursor_at_top_of_screen() =>
        Assert.True(PreviewPlacer.Place(new Point(1000, 50), Wide, Screen, 16).Top > 50);

    [Fact]
    public void Never_covers_cursor_and_stays_on_screen()
    {
        // The second area is a monitor to the left; the third is too short to fit the preview above or below.
        foreach (Rectangle area in new[] { Screen, new Rectangle(-1280, 100, 1280, 1024), new Rectangle(0, 0, 1366, 500) })
        foreach (Size size in new[] { Wide, new Size(225, 400) })
        for (int x = area.Left; x < area.Right; x += 7)
        for (int y = area.Top; y < area.Bottom; y += 7)
        {
            var cursor = new Point(x, y);
            Rectangle r = PreviewPlacer.Place(cursor, size, area, 16);
            Assert.False(r.Contains(cursor), $"{area} {cursor} -> {r}");
            Assert.True(area.Contains(r), $"{area} {cursor} -> {r}");
        }
    }
}
