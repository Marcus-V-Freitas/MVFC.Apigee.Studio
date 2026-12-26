namespace MVFC.Apigee.Studio.Tests;

public sealed class EmulatorViewCacheTests
{
    private readonly EmulatorViewCache _cache = new()
    {
        Images = ["image"],
        LiveState = new EmulatorLiveState(null, null, null, null, null),
        Logs = "logs",
    };

    public EmulatorViewCacheTests() => _cache.SetOnline("image");

    [Fact]
    public void InvalidateData_KeepsTheStatusAndImages()
    {
        _cache.InvalidateData();

        _cache.LiveState.Should().BeNull();
        _cache.Logs.Should().BeNull();
        _cache.Online.Should().Be(true);
        _cache.RunningImage.Should().Be("image");
        _cache.Images.Should().ContainSingle();
    }

    [Fact]
    public void InvalidateData_WhenOffline_ChecksAgain()
    {
        _cache.SetOffline();
        _cache.Online.Should().Be(false);

        _cache.InvalidateData();

        _cache.Online.Should().BeNull();
    }

    [Fact]
    public void Invalidate_DiscardsEverything()
    {
        _cache.Invalidate();

        _cache.Should().BeEquivalentTo(new EmulatorViewCache());
    }
}
