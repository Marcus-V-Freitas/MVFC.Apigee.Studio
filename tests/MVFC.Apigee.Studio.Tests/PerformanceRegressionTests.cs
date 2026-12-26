namespace MVFC.Apigee.Studio.Tests;

public sealed class PerformanceRegressionTests : IDisposable
{
    private const string Empty = """{"Messages":[]}""";
    private const string OneMessage = """{"Messages":[{"messageId":"m1","point":[]}]}""";

    private readonly TempWorkspace _temp = new();

    [Fact]
    public async Task LoadTree_ListsFoldersFirstAndHidesInternalFolders()
    {
        _temp.Write("z.xml", "");
        _temp.Write("B.xml", "");
        _temp.Write("apiproxies/p/apiproxy/a.xml", "");
        _temp.Write("node_modules/x.js", "");
        _temp.Write(".git/HEAD", "");
        _temp.Write("test/apps.json", "");

        var tree = await _temp.Repository.LoadTreeAsync(_temp.Workspace, TestContext.Current.CancellationToken);

        tree.RelativePath.Should().Be(".");
        tree.FullPath.Should().Be(_temp.Workspace.RootPath);
        tree.Children.Select(c => c.Name).Should().Equal("apiproxies", "test", "B.xml", "z.xml");
        var file = tree.Children[0].Children[0].Children[0].Children[0];
        file.FullPath.Should().Be(_temp.PathOf("apiproxies/p/apiproxy/a.xml"));
        file.RelativePath.Should().Be(Path.Combine("apiproxies", "p", "apiproxy", "a.xml"));
    }

    [Fact]
    public async Task Diff_AfterASnapshot_ReportsAddedModifiedAndRemoved()
    {
        var ct = TestContext.Current.CancellationToken;
        var snapshots = new BundleSnapshotRepository();
        _temp.Write("apiproxies/p/same.xml", "1");
        _temp.Write("apiproxies/p/changed.xml", "1");
        var removed = _temp.Write("apiproxies/p/removed.xml", "1");
        await snapshots.CreateSnapshotAsync(_temp.Workspace, ct);

        _temp.Write("apiproxies/p/changed.xml", "2");
        _temp.Write("apiproxies/p/added.xml", "1");
        File.Delete(removed);
        var diff = await snapshots.GetDiffAsync(_temp.Workspace, ct);

        diff.Should().BeEquivalentTo(new BundleDiff(
            [Path.Combine("apiproxies", "p", "added.xml")],
            [Path.Combine("apiproxies", "p", "changed.xml")],
            [Path.Combine("apiproxies", "p", "removed.xml")]));
    }

    [Fact]
    public void CountFiles_SkipsIgnoredFoldersAtAnyLevel()
    {
        _temp.Write("a.xml", "");
        _temp.Write(".git", "a file with an ignored name still counts");
        _temp.Write("sub/noextension", "");
        _temp.Write("sub/Node_Modules/deep/x.js", "");
        _temp.Write(".vs/state", "");

        DeploymentPanel.CountFiles(_temp.Workspace.RootPath).Should().Be(3);
    }

    [Fact]
    public async Task TracePolling_ReusesTheListOnlyWhileTheAnswerIsTheSame()
    {
        using var http = new HttpClient(new QueueHandler(Empty, OneMessage, OneMessage, OneMessage)) { BaseAddress = new Uri("http://emulator") };
        var client = new ApigeeEmulatorClient(http, new ConfigurationBuilder().Build(), NullLogger<ApigeeEmulatorClient>.Instance);
        var ct = TestContext.Current.CancellationToken;

        var first = await client.GetTraceTransactionsAsync("s1", ct);
        var second = await client.GetTraceTransactionsAsync("s1", ct);
        var third = await client.GetTraceTransactionsAsync("s1", ct);
        var otherSession = await client.GetTraceTransactionsAsync("s2", ct);

        first.Should().BeEmpty();
        second.Should().ContainSingle().Which.MessageId.Should().Be("m1");
        third.Should().BeSameAs(second);
        otherSession.Should().NotBeSameAs(second);
    }

    [Fact]
    public async Task TracePolling_WhenATransactionArrives_KeepsTheOnesThatDidNotChange()
    {
        const string twoMessages = """{"Messages":[{"messageId":"m1","point":[]},{"messageId":"m2","point":[]}]}""";
        const string changedMessage = """{"Messages":[{"messageId":"m1","application":"a","point":[]},{"messageId":"m2","point":[]}]}""";
        using var http = new HttpClient(new QueueHandler(OneMessage, twoMessages, changedMessage)) { BaseAddress = new Uri("http://emulator") };
        var client = new ApigeeEmulatorClient(http, new ConfigurationBuilder().Build(), NullLogger<ApigeeEmulatorClient>.Instance);
        var ct = TestContext.Current.CancellationToken;

        var first = await client.GetTraceTransactionsAsync("s1", ct);
        var second = await client.GetTraceTransactionsAsync("s1", ct);
        var third = await client.GetTraceTransactionsAsync("s1", ct);

        second.Select(t => t.MessageId).Should().Equal("m1", "m2");
        second[0].Should().BeSameAs(first[0]);
        third[0].Application.Should().Be("a");
        third[1].Should().BeSameAs(second[1]);
    }

    [Fact]
    public async Task Lint_WhenAlreadyCancelled_ThrowsInsteadOfReportingAnIssue()
    {
        _temp.Write("apiproxies/p/apiproxy/p.xml", "<APIProxy/>");

        var act = () => new ApigeeLintRunner().RunLintAsync(_temp.Workspace, ct: new CancellationToken(canceled: true));

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void LatestRun_StartingANewRun_CancelsOnlyThePreviousOne()
    {
        var runs = new LatestRun();

        var first = runs.Next();
        var second = runs.Next();

        first.IsCancellationRequested.Should().BeTrue();
        second.IsCancellationRequested.Should().BeFalse();
        runs.Dispose();
        second.IsCancellationRequested.Should().BeTrue();
        // A save may finish after the page was closed.
        runs.Next().IsCancellationRequested.Should().BeTrue();
    }

    public void Dispose() => _temp.Dispose();
}
