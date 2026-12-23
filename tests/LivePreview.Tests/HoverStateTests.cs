namespace LivePreview.Tests;

public class HoverStateTests
{
    private readonly HoverState _state = new(300, 100);

    private void Open(string path)
    {
        _state.Update(path, 0);
        Assert.Equal(HoverAction.Load, _state.Tick(300));
    }

    [Fact]
    public void Loads_only_after_the_delay()
    {
        Assert.Equal(HoverAction.Prepare, _state.Update("a", 0));
        Assert.Equal(HoverAction.None, _state.Tick(299));
        Assert.Equal(HoverAction.Load, _state.Tick(300));
        Assert.Equal("a", _state.Active);
        Assert.Equal(HoverAction.None, _state.Tick(1000));
    }

    [Fact]
    public void Passing_over_videos_restarts_the_delay()
    {
        _state.Update("a", 0);
        _state.Update("b", 250);
        Assert.Equal(HoverAction.None, _state.Tick(400));
        Assert.Equal(HoverAction.Load, _state.Tick(550));
        Assert.Equal("b", _state.Active);
    }

    [Fact]
    public void Moving_within_the_same_video_does_not_restart_it()
    {
        Open("a");
        Assert.Equal(HoverAction.None, _state.Update("a", 400));
        Assert.Equal(HoverAction.None, _state.Tick(2000));
    }

    [Fact]
    public void Switching_keeps_the_window_and_uses_the_short_delay()
    {
        Open("a");
        Assert.Equal(HoverAction.None, _state.Update("b", 1000));
        Assert.Equal(HoverAction.None, _state.Tick(1099));
        Assert.Equal(HoverAction.Load, _state.Tick(1100));
        Assert.Equal("b", _state.Active);
    }

    [Fact]
    public void Returning_to_the_playing_video_cancels_the_switch()
    {
        Open("a");
        _state.Update("b", 1000);
        _state.Update("a", 1050);
        Assert.Equal(HoverAction.None, _state.Tick(2000));
        Assert.Equal("a", _state.Active);
    }

    [Fact]
    public void Leaving_hides_once()
    {
        Open("a");
        Assert.Equal(HoverAction.Hide, _state.Update(null, 400));
        Assert.Equal(HoverAction.None, _state.Update(null, 500));
        Assert.True(_state.IsIdle);
    }

    [Fact]
    public void Leaving_before_the_delay_never_loads()
    {
        _state.Update("a", 0);
        Assert.Equal(HoverAction.None, _state.Update(null, 100));
        Assert.Equal(HoverAction.None, _state.Tick(1000));
    }
}
