using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MVFC.Apigee.Studio.Blazor.Desktop;

namespace MVFC.Apigee.Studio.Tests;

public sealed class DesktopModeTests : IDisposable
{
    private readonly TempWorkspace _temp = new();
    private readonly ManualTimeProvider _time = new();
    private readonly List<string> _opened = [];

    private string AddressFile => Path.Combine(_temp.Root, "desktop.url");

    [Fact]
    public async Task Browser_OpensOnceAndOnlyAfterTheServerStarts()
    {
        var ct = TestContext.Current.CancellationToken;
        using var instance = await AcquireAsync();
        await using var app = Create(instance, _opened.Add);
        _opened.Should().BeEmpty();

        await app.StartAsync(ct);

        var address = _opened.Should().ContainSingle().Subject;
        new Uri(address).IsLoopback.Should().BeTrue();
        new Uri(address).Port.Should().BePositive();
        (await File.ReadAllTextAsync(AddressFile, ct)).Should().Be(address);
        using var client = new HttpClient();
        (await client.GetStringAsync(new Uri(address + DesktopInstance.HealthPath), ct)).Should().Be(DesktopInstance.HealthResponse);
    }

    [Fact]
    public async Task BrowserFailure_IsWrittenDownAndTheServerKeepsRunning()
    {
        var ct = TestContext.Current.CancellationToken;
        using var instance = await AcquireAsync();
        await using var app = Create(instance, _ => throw new InvalidOperationException("no browser"));

        await app.StartAsync(ct);

        app.Lifetime.ApplicationStopping.IsCancellationRequested.Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(_temp.Root, DesktopStartupLog.FileName), ct))
            .Should().Contain("no browser").And.Contain(DesktopMode.BrowserAddress(app.Urls));
    }

    [Fact]
    public async Task ClosingTheLastTab_EndsTheApplicationAndReleasesTheInstance()
    {
        var ct = TestContext.Current.CancellationToken;
        var instance = await AcquireAsync();
        await using (var app = Create(instance, _opened.Add))
        {
            await app.StartAsync(ct);
            var tabs = app.Services.GetServices<CircuitHandler>().OfType<DesktopCircuitHandler>().Single();
            tabs.Connect("a");
            tabs.Disconnect("a");

            _time.Advance(DesktopCircuitHandler.GracePeriod);

            await app.WaitForShutdownAsync(ct);
        }

        instance.Dispose();
        File.Exists(AddressFile).Should().BeFalse();
        using var next = await AcquireAsync();
        next.Should().NotBeNull();
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData("false", true, false)]
    [InlineData("true", false, true)]
    public void IsEnabled_FollowsThePublishUnlessConfigured(string? configured, bool isDesktopBuild, bool expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(DesktopMode.EnabledKey, configured)]).Build();

        DesktopMode.IsEnabled(configuration, isDesktopBuild).Should().Be(expected);
    }

    [Fact]
    public void ConventionalBuild_IsNotDesktop() => DesktopMode.IsDesktopBuild.Should().BeFalse();

    [Theory]
    [InlineData("urls", "http://localhost:5123", false)]
    [InlineData("http_ports", "5123", false)]
    [InlineData("Kestrel:Endpoints:Http:Url", "http://localhost:5123", false)]
    [InlineData("Other", "x", true)]
    public void AddDesktop_ChoosesTheAddressOnlyWhenNoneIsConfigured(string key, string value, bool expected)
    {
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.Configuration.AddInMemoryCollection([new(key, value)]);

        builder.AddDesktop();

        (builder.WebHost.GetSetting("urls") == "http://127.0.0.1:0/").Should().Be(expected);
    }

    [Theory]
    [InlineData("http://127.0.0.1:5000", "http://127.0.0.1:5000")]
    [InlineData("http://[::]:5000", "http://localhost:5000")]
    [InlineData("http://0.0.0.0:5000", "http://localhost:5000")]
    [InlineData("https://localhost:5001;http://localhost:5000", "http://localhost:5000")]
    [InlineData("https://localhost:5001", "https://localhost:5001")]
    public void BrowserAddress_IsOneTheBrowserCanOpen(string urls, string expected) =>
        DesktopMode.BrowserAddress(urls.Split(';')).Should().Be(expected);

    public void Dispose() => _temp.Dispose();

    private async Task<DesktopInstance> AcquireAsync()
    {
        using var client = new HttpClient(new FixedResponseHandler(null));
        return (await DesktopInstance.AcquireAsync(_temp.Root, client, _opened.Add, _time))!;
    }

    private WebApplication Create(DesktopInstance instance, Action<string> openBrowser)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton<TimeProvider>(_time);
        builder.AddDesktop();
        var app = builder.Build();
        app.UseDesktop(instance, _temp.Root, openBrowser);
        return app;
    }
}
