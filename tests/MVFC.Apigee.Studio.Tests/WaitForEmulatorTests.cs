namespace MVFC.Apigee.Studio.Tests;

public sealed class WaitForEmulatorTests
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    private readonly IApigeeEmulatorClient _emulator = Substitute.For<IApigeeEmulatorClient>();

    [Fact]
    public async Task Wait_KeepsCheckingUntilTheEmulatorAnswers()
    {
        _emulator.IsAliveAsync(Arg.Any<CancellationToken>()).Returns(false, false, true);
        _emulator.GetRunningImageAsync(Arg.Any<CancellationToken>()).Returns("image");

        (await WaitAsync(Long)).Should().Be(EmulatorReadiness.Ready);
        await _emulator.Received(3).IsAliveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Wait_WhenTheContainerEnds_DoesNotWaitForTheTimeout()
    {
        _emulator.GetRunningImageAsync(Arg.Any<CancellationToken>()).Returns("image", null, "image", null, null);

        (await WaitAsync(Long)).Should().Be(EmulatorReadiness.ContainerExited);
        await _emulator.Received(5).GetRunningImageAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Wait_WhenItNeverAnswers_TimesOut()
    {
        _emulator.GetRunningImageAsync(Arg.Any<CancellationToken>()).Returns("image");

        (await WaitAsync(TimeSpan.Zero)).Should().Be(EmulatorReadiness.TimedOut);
    }

    [Fact]
    public async Task Wait_WhenCancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        _emulator.IsAliveAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cts.Cancel();
            return false;
        });

        var act = () => WaitAsync(Long, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private Task<EmulatorReadiness> WaitAsync(TimeSpan timeout, CancellationToken? ct = null) =>
        new WaitForEmulatorUseCase(_emulator).ExecuteAsync(timeout, TimeSpan.FromMilliseconds(1), ct ?? TestContext.Current.CancellationToken);
}
