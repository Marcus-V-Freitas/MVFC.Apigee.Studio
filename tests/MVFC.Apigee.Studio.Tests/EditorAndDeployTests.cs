namespace MVFC.Apigee.Studio.Tests;

public sealed class EditorAndDeployTests
{
    [Fact]
    public void Capture_AfterReturningToAnEditedTab_KeepsItDirty()
    {
        var tab = new EditorTab { FullPath = "a.xml", Content = "v1" };

        EditorStateService.CaptureTabContent(tab, "v2", isDirty: true);
        // The recreated editor reports "not dirty" until the user types again.
        EditorStateService.CaptureTabContent(tab, "v2", isDirty: false);

        tab.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void Capture_WhenEditorIsUnavailable_KeepsContent()
    {
        var tab = new EditorTab { FullPath = "a.xml", Content = "v1" };

        EditorStateService.CaptureTabContent(tab, content: null, isDirty: false);

        tab.Content.Should().Be("v1");
    }

    [Fact]
    public void CloseTabsUnder_ClosesOnlyFilesInsideTheFolder()
    {
        var state = new EditorStateService();
        var folder = Path.Combine("ws", "orders");
        state.OpenTab(Path.Combine(folder, "a.xml"), "");
        state.OpenTab(Path.Combine("ws", "orders-v2", "a.xml"), "");

        state.CloseTabsUnder(folder);

        state.OpenTabs.Should().ContainSingle().Which.FullPath.Should().Contain("orders-v2");
    }

    [Fact]
    public async Task Deploy_WhenTestDataFails_StillSucceedsWithWarning()
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        emulator.DeployTestDataAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("boom")));
        var useCase = CreateUseCase(emulator, temp);

        var messages = await useCase.ExecuteFullAsync(temp.Workspace, "local", TestContext.Current.CancellationToken);

        messages.Should().Contain(m => m.StartsWith("[WARNING]") && m.Contains("boom"));
        messages.Should().Contain(m => m.StartsWith("[SUCCESS]"));
        await emulator.Received(1).DeployBundleAsync("local", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deploy_WhenCancelledDuringTestData_IsNotReportedAsSuccess()
    {
        using var temp = new TempWorkspace();
        using var cts = new CancellationTokenSource();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        emulator.DeployTestDataAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                cts.Cancel();
                return Task.FromCanceled(cts.Token);
            });
        var useCase = CreateUseCase(emulator, temp);

        var act = () => useCase.ExecuteFullAsync(temp.Workspace, "local", cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Deploy_WithAnalysisResults_ReusesThemInsteadOfLintingAgain()
    {
        using var temp = new TempWorkspace();
        var lint = CreateLint();
        var useCase = CreateUseCase(Substitute.For<IApigeeEmulatorClient>(), temp, lint);
        IList<ApigeeLintResult> analysis = [new("a.xml", [new(1, 1, "error", 2), new(1, 1, "warning", 1)])];

        var messages = await useCase.ExecuteFullAsync(temp.Workspace, "local", analysis, TestContext.Current.CancellationToken);

        messages.Should().Contain(m => m.Contains("1 erro(s) de linting"));
        await lint.DidNotReceiveWithAnyArgs().RunLintAsync(default!, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deploy_WithoutAnalysisResults_StillLintsOnce()
    {
        using var temp = new TempWorkspace();
        var lint = CreateLint();
        var useCase = CreateUseCase(Substitute.For<IApigeeEmulatorClient>(), temp, lint);

        await useCase.ExecuteFullAsync(temp.Workspace, "local", TestContext.Current.CancellationToken);

        await lint.ReceivedWithAnyArgs(1).RunLintAsync(default!, default, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deploy_WhenTheBundleFails_ReportsTheErrorAndCancelsTheLint()
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        emulator.DeployBundleAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("boom")));
        var lint = Substitute.For<IApigeeLintRunner>();
        var lintToken = CancellationToken.None;
        lint.RunLintAsync(Arg.Any<ApigeeWorkspace>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            lintToken = call.Arg<CancellationToken>();
            await Task.Delay(Timeout.Infinite, lintToken);
            return (IList<ApigeeLintResult>)[];
        });

        var act = () => CreateUseCase(emulator, temp, lint).ExecuteFullAsync(temp.Workspace, "local", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<HttpRequestException>().WithMessage("boom");
        lintToken.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task Deploy_ListsTheLintWarningBeforeTheOtherMessages()
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        emulator.DeployTestDataAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("boom")));
        IList<ApigeeLintResult> analysis = [new("a.xml", [new(1, 1, "error", 2)])];

        var messages = await CreateUseCase(emulator, temp).ExecuteFullAsync(temp.Workspace, "local", analysis, TestContext.Current.CancellationToken);

        messages.Should().HaveCount(3);
        messages[0].Should().Contain("linting");
        messages[1].Should().Contain("boom");
        messages[2].Should().StartWith("[SUCCESS]");
    }

    [Fact]
    public async Task Deploy_WithStructuralError_BlocksBeforeCallingEmulator()
    {
        using var temp = new TempWorkspace();
        temp.Write("apiproxies/orders/apiproxy/proxies/default.xml", "<ProxyEndpoint>");
        var emulator = Substitute.For<IApigeeEmulatorClient>();

        var act = () => CreateUseCase(emulator, temp).ExecuteFullAsync(temp.Workspace, "local", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*estrutural*");
        await emulator.DidNotReceiveWithAnyArgs().DeployBundleAsync(default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deploy_WithUnavailableApigeeLint_WarnsWithoutReportingBundleError()
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        IList<ApigeeLintResult> analysis = [new("CLI", [new(1, 1, "apigeelint não está instalado.", 2)], ApigeeLintStatus.ToolUnavailable)];

        var messages = await CreateUseCase(emulator, temp).ExecuteFullAsync(temp.Workspace, "local", analysis, TestContext.Current.CancellationToken);

        messages.Should().Contain(m => m.StartsWith("[WARNING]") && m.Contains("não está disponível"));
        messages.Should().NotContain(m => m.Contains("erro(s) de linting"));
        messages.Should().Contain(m => m.StartsWith("[SUCCESS]"));
    }

    [Fact]
    public async Task Deploy_WithApigeeLintExecutionFailure_WarnsThatValidationDidNotFinish()
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        IList<ApigeeLintResult> analysis = [new("CLI", [new(1, 1, "apigeelint timed out.", 2)], ApigeeLintStatus.ExecutionFailed)];

        var messages = await CreateUseCase(emulator, temp).ExecuteFullAsync(temp.Workspace, "local", analysis, TestContext.Current.CancellationToken);

        messages.Should().Contain(m => m.StartsWith("[WARNING]") && m.Contains("Falha técnica"));
        messages.Should().NotContain(m => m.Contains("erro(s) de linting"));
    }

    [Fact]
    public async Task Deploy_WhenLintRunnerThrowsUnexpectedly_WarnsInsteadOfIgnoring()
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        var lint = Substitute.For<IApigeeLintRunner>();
        lint.RunLintAsync(Arg.Any<ApigeeWorkspace>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IList<ApigeeLintResult>>(new InvalidOperationException("node crash")));

        var messages = await CreateUseCase(emulator, temp, lint).ExecuteFullAsync(temp.Workspace, "local", TestContext.Current.CancellationToken);

        messages.Should().Contain(m => m.StartsWith("[WARNING]") && m.Contains("node crash"));
    }

    [Fact]
    public async Task Deploy_WhenCredentialSyncFailsAfterTestData_WarnsAndReportsSuccess()
    {
        using var temp = new TempWorkspace();
        temp.Write("test/developerapps.json", """[{"name":"a"}]""");
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        emulator.GetLiveDeveloperAppsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<DeveloperApp>>(new HttpRequestException("sync-fail")));

        var messages = await CreateUseCase(emulator, temp).ExecuteFullAsync(temp.Workspace, "local", [], TestContext.Current.CancellationToken);

        messages.Should().Contain(m => m.StartsWith("[WARNING]") && m.Contains("sync-fail"));
        messages.Should().Contain(m => m.StartsWith("[SUCCESS]"));
        await emulator.Received(1).DeployBundleAsync("local", Arg.Any<string>(), Arg.Any<CancellationToken>());
        await emulator.Received(1).DeployTestDataAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void LintFailure_WhenTheProgramDoesNotExist_IsToolUnavailable()
    {
        ApigeeLintRunner.ToFailure(new System.ComponentModel.Win32Exception(2)).Status.Should().Be(ApigeeLintStatus.ToolUnavailable);
        ApigeeLintRunner.ToFailure(new System.ComponentModel.Win32Exception(13)).Status.Should().Be(ApigeeLintStatus.ExecutionFailed);
        ApigeeLintRunner.ToFailure(new IOException("x")).Status.Should().Be(ApigeeLintStatus.ExecutionFailed);
    }

    private static IApigeeLintRunner CreateLint()
    {
        var lint = Substitute.For<IApigeeLintRunner>();
        lint.RunLintAsync(Arg.Any<ApigeeWorkspace>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);
        return lint;
    }

    private static DeployToEmulatorUseCase CreateUseCase(IApigeeEmulatorClient emulator, TempWorkspace temp, IApigeeLintRunner? lint = null)
    {
        lint ??= CreateLint();
        return new DeployToEmulatorUseCase(
            emulator, temp.Repository, new BundleSnapshotRepository(), lint, new BundleLinter(),
            new SyncTestAppsUseCase(emulator, temp.Repository), NullLogger<DeployToEmulatorUseCase>.Instance);
    }
}
