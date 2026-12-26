namespace MVFC.Apigee.Studio.Tests;

public sealed class SyncTestAppsTests : IDisposable
{
    private const string AppsFile = "test/developerapps.json";

    private readonly TempWorkspace _temp = new();
    private readonly IApigeeEmulatorClient _emulator = Substitute.For<IApigeeEmulatorClient>();

    [Fact]
    public async Task Sync_SavesTheLatestCredentialAndKeepsTheRestOfTheFile()
    {
        _temp.Write(AppsFile, """[{"name":"a","attributes":[{"name":"x"}]},{"name":"b"}]""");
        // The first answer has no credentials yet.
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(
            [Live("a")],
            [Live("a", "old", "new"), Live("b", "key-b")]);

        (await SyncAsync()).Should().Be(2);

        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        var app = json.RootElement[0];
        app.GetProperty("attributes")[0].GetProperty("name").GetString().Should().Be("x");
        app.GetProperty("appId").GetString().Should().Be("id-a");
        app.GetProperty("credentials").GetArrayLength().Should().Be(1);
        app.GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("new");
        app.GetProperty("credentials")[0].GetProperty("consumerSecret").GetString().Should().Be("secret-new");
    }

    [Fact]
    public async Task Sync_WhenNothingIsLive_LeavesTheFileUntouched()
    {
        const string content = """[ {"name":"a"} ]""";
        _temp.Write(AppsFile, content);
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns([]);

        (await SyncAsync()).Should().Be(0);

        _temp.Read(AppsFile).Should().Be(content);
    }

    [Fact]
    public async Task Deploy_SyncsTheCredentials()
    {
        _temp.Write(AppsFile, """[{"name":"a"}]""");
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns([Live("a", "key-a")]);
        var lint = Substitute.For<IApigeeLintRunner>();
        var useCase = new DeployToEmulatorUseCase(
            _emulator, _temp.Repository, new BundleSnapshotRepository(), lint, new BundleLinter(),
            new SyncTestAppsUseCase(_emulator, _temp.Repository), NullLogger<DeployToEmulatorUseCase>.Instance);

        await useCase.ExecuteFullAsync(_temp.Workspace, "local", [], TestContext.Current.CancellationToken);

        _temp.Read(AppsFile).Should().Contain("key-a");
    }

    public void Dispose() => _temp.Dispose();

    private Task<int> SyncAsync() =>
        new SyncTestAppsUseCase(_emulator, _temp.Repository).SyncAsync(_temp.Workspace, TestContext.Current.CancellationToken);

    private static DeveloperApp Live(string name, params string[] keys) =>
        new(name, name, "dev", "dev", [], $"id-{name}", Credentials: [.. keys.Select(k => new AppCredential(k, $"secret-{k}", []))]);
}
