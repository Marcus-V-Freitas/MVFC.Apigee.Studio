using MVFC.Apigee.Studio.Blazor.Desktop;

namespace MVFC.Apigee.Studio.Tests;

public sealed class DesktopInstanceTests : IDisposable
{
    private const string Address = "http://127.0.0.1:50000";

    private readonly TempWorkspace _temp = new();
    private readonly ManualTimeProvider _time = new();
    private readonly List<string> _opened = [];

    [Fact]
    public async Task SecondExecution_OpensTheRunningInstance()
    {
        using var first = await AcquireAsync();
        first!.Publish(Address);

        using var second = await AcquireAsync(DesktopInstance.HealthResponse);

        second.Should().BeNull();
        _opened.Should().Equal(Address);
    }

    [Theory]
    [InlineData("another program")]
    [InlineData(null)]
    public async Task SecondExecution_WhenTheStudioDoesNotAnswer_FailsWithoutOpeningTheAddress(string? response)
    {
        using var first = await AcquireAsync();
        first!.Publish(Address);

        var act = () => AcquireAsync(response);

        await act.Should().ThrowAsync<TimeoutException>();
        _opened.Should().BeEmpty();
    }

    [Fact]
    public async Task SecondExecution_WhileTheFirstIsClosing_TakesItsPlace()
    {
        var first = await AcquireAsync();
        first!.Publish(Address);
        first.Withdraw();
        var waiting = DesktopInstance.AcquireAsync(_temp.Root, Client(DesktopInstance.HealthResponse), _opened.Add, _time);

        first.Dispose();
        using var second = await CompleteAsync(waiting);

        second.Should().NotBeNull();
        _opened.Should().BeEmpty();
    }

    [Fact]
    public async Task FilesLeftByACrash_DoNotBlockTheNextExecution()
    {
        await File.WriteAllTextAsync(Path.Combine(_temp.Root, "desktop.lock"), "", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_temp.Root, "desktop.url"), Address, TestContext.Current.CancellationToken);

        using var instance = await AcquireAsync(DesktopInstance.HealthResponse);

        instance.Should().NotBeNull();
        _opened.Should().BeEmpty();
        File.Exists(Path.Combine(_temp.Root, "desktop.url")).Should().BeFalse();
    }

    public void Dispose() => _temp.Dispose();

    private static HttpClient Client(string? response) => new(new FixedResponseHandler(response));

    private Task<DesktopInstance?> AcquireAsync(string? response = null) =>
        CompleteAsync(DesktopInstance.AcquireAsync(_temp.Root, Client(response), _opened.Add, _time));

    private async Task<DesktopInstance?> CompleteAsync(Task<DesktopInstance?> acquire)
    {
        while (!acquire.IsCompleted)
        {
            _time.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Yield();
        }

        return await acquire;
    }
}
