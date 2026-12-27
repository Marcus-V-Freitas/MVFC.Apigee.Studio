using Microsoft.Extensions.Hosting;
using MVFC.Apigee.Studio.Blazor.Desktop;

namespace MVFC.Apigee.Studio.Tests;

public sealed class DesktopCircuitHandlerTests : IDisposable
{
    private static readonly TimeSpan AlmostAll = DesktopCircuitHandler.GracePeriod - TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(1);

    private readonly ManualTimeProvider _time = new();
    private readonly IHostApplicationLifetime _lifetime = Substitute.For<IHostApplicationLifetime>();
    private readonly DesktopCircuitHandler _handler;

    public DesktopCircuitHandlerTests() =>
        _handler = new DesktopCircuitHandler(_lifetime, _time, NullLogger<DesktopCircuitHandler>.Instance);

    [Fact]
    public void WithoutAnyConnection_KeepsRunning()
    {
        _handler.Disconnect("never-connected");
        _time.Advance(TimeSpan.FromDays(1));

        AssertStops(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void WithConnections_KeepsRunning(int tabs)
    {
        for (var i = 0; i < tabs; i++)
            _handler.Connect($"tab{i}");

        _time.Advance(TimeSpan.FromDays(1));

        AssertStops(0);
    }

    [Fact]
    public void ClosingOneOfTheTabs_KeepsRunning()
    {
        _handler.Connect("a");
        _handler.Connect("b");

        _handler.Disconnect("a");
        _time.Advance(TimeSpan.FromDays(1));

        AssertStops(0);
    }

    [Fact]
    public void ClosingTheLastTab_StopsOnlyAfterTheGracePeriod()
    {
        _handler.Connect("a");
        _handler.Connect("b");
        _handler.Disconnect("a");
        _handler.Disconnect("b");

        _time.Advance(AlmostAll);
        AssertStops(0);

        _time.Advance(Rest);
        AssertStops(1);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("new")]
    public void ConnectingDuringTheGracePeriod_CancelsAndTheNextCountStartsOver(string circuit)
    {
        _handler.Connect("a");
        _handler.Disconnect("a");
        _time.Advance(AlmostAll);

        _handler.Connect(circuit);
        _time.Advance(TimeSpan.FromDays(1));
        AssertStops(0);

        _handler.Disconnect(circuit);
        _time.Advance(AlmostAll);
        AssertStops(0);
        _time.Advance(Rest);
        AssertStops(1);
    }

    [Fact]
    public void RepeatedEvents_CountOnce()
    {
        _handler.Connect("a");
        _handler.Connect("a");
        _handler.Connect("b");
        _handler.Disconnect("b");
        _handler.Disconnect("b");
        _time.ActiveTimers.Should().Be(0);

        _handler.Disconnect("a");
        _time.Advance(AlmostAll);
        _handler.Disconnect("a");
        _time.Advance(Rest);

        AssertStops(1);
    }

    [Fact]
    public void ConcurrentEvents_KeepTheStateConsistent()
    {
        _handler.Connect("open");
        Parallel.For(0, 2000, i =>
        {
            _handler.Connect($"tab{i}");
            _handler.Disconnect($"tab{i}");
        });
        _time.Advance(TimeSpan.FromDays(1));
        AssertStops(0);

        _handler.Disconnect("open");
        Parallel.For(0, 2000, i =>
        {
            _handler.Connect($"tab{i % 7}-{i}");
            _handler.Disconnect($"tab{i % 7}-{i}");
        });

        _time.ActiveTimers.Should().Be(1);
        _time.Advance(DesktopCircuitHandler.GracePeriod);
        AssertStops(1);
    }

    [Fact]
    public void Dispose_ReleasesTheTimer()
    {
        _handler.Connect("a");
        _handler.Disconnect("a");

        _handler.Dispose();
        _handler.Connect("b");
        _handler.Disconnect("b");

        _time.ActiveTimers.Should().Be(0);
        _time.Advance(TimeSpan.FromDays(1));
        AssertStops(0);
    }

    public void Dispose() => _handler.Dispose();

    private void AssertStops(int times) => _lifetime.Received(times).StopApplication();
}
