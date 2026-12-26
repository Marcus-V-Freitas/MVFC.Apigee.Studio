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

    [Fact]
    public async Task Sync_WhenTwoDevelopersShareAppName_MatchesByDeveloperIdentity()
    {
        _temp.Write(AppsFile, """
            [
              {"name":"mobile","developerEmail":"dev1@example.com"},
              {"name":"mobile","developerEmail":"dev2@example.com"}
            ]
            """);
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new("mobile", "mobile", "dev1-id", "dev1@example.com", [], "id-1", Credentials: [new("key-1", "secret-1", [])]),
            new("mobile", "mobile", "dev2-id", "dev2@example.com", [], "id-2", Credentials: [new("key-2", "secret-2", [])]),
        ]);

        (await SyncAsync()).Should().Be(2);

        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        json.RootElement[0].GetProperty("appId").GetString().Should().Be("id-1");
        json.RootElement[0].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("key-1");
        json.RootElement[1].GetProperty("appId").GetString().Should().Be("id-2");
        json.RootElement[1].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("key-2");
    }

    [Fact]
    public async Task Sync_WhenAppIdIsPresent_PrefersAppIdMatch()
    {
        _temp.Write(AppsFile, """[{"name":"renamed-local","appId":"id-exact","developerEmail":"dev@example.com"}]""");
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new("renamed-local", "renamed-local", "dev", "dev@example.com", [], "id-other", Credentials: [new("wrong-key", "wrong-secret", [])]),
            new("server-name", "server-name", "dev", "dev@example.com", [], "id-exact", Credentials: [new("exact-key", "exact-secret", [])]),
        ]);

        (await SyncAsync()).Should().Be(1);

        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        json.RootElement[0].GetProperty("appId").GetString().Should().Be("id-exact");
        json.RootElement[0].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("exact-key");
    }

    [Fact]
    public async Task Sync_WhenCancelledDuringRetry_Throws()
    {
        _temp.Write(AppsFile, """[{"name":"a"}]""");
        using var cts = new CancellationTokenSource();
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cts.Cancel();
            return [Live("a")];
        });

        var act = () => new SyncTestAppsUseCase(_emulator, _temp.Repository).SyncAsync(_temp.Workspace, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Sync_WhenNameOnlyMatchIsAmbiguous_PreservesLocalDataAndReportsError()
    {
        const string original = """
            [
              {"name":"mobile","appId":"keep-me","credentials":[{"consumerKey":"old-key","consumerSecret":"old-secret","apiProducts":[]}]},
              {"name":"unique","developerEmail":"u@example.com"}
            ]
            """;
        _temp.Write(AppsFile, original);
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new("mobile", "mobile", "dev1", "dev1@example.com", [], "id-1", Credentials: [new("key-1", "secret-1", [])]),
            new("mobile", "mobile", "dev2", "dev2@example.com", [], "id-2", Credentials: [new("key-2", "secret-2", [])]),
            new("unique", "unique", "u", "u@example.com", [], "id-u", Credentials: [new("key-u", "secret-u", [])]),
        ]);

        var act = () => SyncAsync();

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*mobile*");
        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        json.RootElement[0].GetProperty("appId").GetString().Should().Be("keep-me");
        json.RootElement[0].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("old-key");
        json.RootElement[1].GetProperty("appId").GetString().Should().Be("id-u");
        json.RootElement[1].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("key-u");
    }

    [Fact]
    public async Task Sync_WhenRecreatedAppHasNewAppId_MatchesByNameAndDeveloper()
    {
        _temp.Write(AppsFile, """[{"name":"mobile","appId":"stale-id","developerEmail":"dev1@example.com"}]""");
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new("mobile", "mobile", "dev1", "dev1@example.com", [], "new-id", Credentials: [new("new-key", "new-secret", [])]),
            new("mobile", "mobile", "dev2", "dev2@example.com", [], "other-id", Credentials: [new("other-key", "other-secret", [])]),
        ]);

        (await SyncAsync()).Should().Be(1);

        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        json.RootElement[0].GetProperty("appId").GetString().Should().Be("new-id");
        json.RootElement[0].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("new-key");
    }

    [Fact]
    public async Task Sync_WhenDeveloperMatchesById_ResolvesApp()
    {
        _temp.Write(AppsFile, """[{"name":"mobile","developerId":"dev1-id"}]""");
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new("mobile", "mobile", "dev1-id", "dev1@example.com", [], "id-1", Credentials: [new("key-1", "secret-1", [])]),
        ]);

        (await SyncAsync()).Should().Be(1);

        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        json.RootElement[0].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("key-1");
    }

    /// <summary>
    /// The emulator does not tell the developer of an app, but the Studio always writes it to the file.
    /// </summary>
    [Theory]
    [InlineData("\"appId\":\"id-a\",")]
    [InlineData("\"appId\":\"id-before-the-emulator-was-recreated\",")]
    [InlineData("")]
    public async Task Sync_WhenTheEmulatorDoesNotTellTheDeveloper_StillFindsTheApp(string appId)
    {
        _temp.Write(AppsFile, "[{" + appId + """ "name":"a","developerId":"dev@example.com","developerEmail":"dev@example.com"}]""");
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(RealFormat("a", "id-a"));

        (await SyncAsync()).Should().Be(1);

        using var json = JsonDocument.Parse(_temp.Read(AppsFile));
        json.RootElement[0].GetProperty("appId").GetString().Should().Be("id-a");
        json.RootElement[0].GetProperty("credentials")[0].GetProperty("consumerKey").GetString().Should().Be("key-id-a");
        json.RootElement[0].GetProperty("developerEmail").GetString().Should().Be("dev@example.com");
    }

    [Fact]
    public async Task Sync_WhenTwoLocalAppsShareTheNameOfAnUnknownDeveloper_DoesNotGuess()
    {
        const string content = """[{"name":"a","developerEmail":"dev1@example.com"},{"name":"a","developerEmail":"dev2@example.com"}]""";
        _temp.Write(AppsFile, content);
        _emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>()).Returns(RealFormat("a", "id-a"));

        var act = () => SyncAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
        _temp.Read(AppsFile).Should().Be(content);
    }

    [Fact]
    public void Match_WhenTheAppBelongsToAnotherDeveloper_DoesNotFindIt()
    {
        DeveloperApp[] live = [new("a", "a", "other", "other@example.com", [], "id-a")];

        DeveloperApp.Match(live, "id-a", "a", "dev@example.com", "dev@example.com", out _).Should().Be(AppMatchStatus.NotFound);
    }

    private static List<DeveloperApp> RealFormat(string name, string appId) =>
        JsonSerializer.Deserialize<List<DeveloperApp>>($$"""
            [{"name":"{{name}}","appId":"{{appId}}","callbackUrl":"","status":"approved","attributes":[],"apiProducts":[],"scopes":[],"appType":"",
              "credentials":[{"consumerKey":"key-{{appId}}","consumerSecret":"s","apiProducts":[{"apiproduct":"p","status":"approved"}],"status":"approved"}]}]
            """)!;

    [Fact]
    public void Match_WhenDuplicateAppIdExists_ReturnsAmbiguous()
    {
        var live = new[]
        {
            new DeveloperApp("a", "a", "dev1", "dev1@example.com", [], "dup-id"),
            new DeveloperApp("b", "b", "dev2", "dev2@example.com", [], "dup-id"),
        };

        var status = DeveloperApp.Match(live, "dup-id", "a", "dev1@example.com", "dev1", out var match);

        status.Should().Be(AppMatchStatus.Ambiguous);
        match.Should().BeNull();
    }

    public void Dispose() => _temp.Dispose();

    private Task<int> SyncAsync() =>
        new SyncTestAppsUseCase(_emulator, _temp.Repository).SyncAsync(_temp.Workspace, TestContext.Current.CancellationToken);

    private static DeveloperApp Live(string name, params string[] keys) =>
        new(name, name, "dev", "dev", [], $"id-{name}", Credentials: [.. keys.Select(k => new AppCredential(k, $"secret-{k}", []))]);
}
