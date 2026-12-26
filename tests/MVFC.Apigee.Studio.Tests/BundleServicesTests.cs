namespace MVFC.Apigee.Studio.Tests;

public sealed class BundleServicesTests
{
    private const string Bundle = "apiproxies/orders/apiproxy/";
    private const string Endpoint = "<ProxyEndpoint name=\"default\"><PreFlow><Request><Step><Name>Old</Name></Step></Request></PreFlow></ProxyEndpoint>";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rename_UpdatesPolicyAndReferences()
    {
        using var temp = new TempWorkspace();
        temp.Write(Bundle + "policies/Old.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Quota name=\"Old\"/>");
        temp.Write(Bundle + "proxies/default.xml", Endpoint);

        var modified = await RenameAsync(temp, "New");

        modified.Should().HaveCount(2);
        temp.Read(Bundle + "policies/New.xml").Should().StartWith("<?xml").And.Contain("name=\"New\"");
        temp.Read(Bundle + "proxies/default.xml").Should().Contain("<Name>New</Name>");
        File.Exists(temp.PathOf(Bundle + "policies/Old.xml")).Should().BeFalse();
    }

    [Fact]
    public async Task Rename_WithMalformedEndpoint_ChangesNothing()
    {
        using var temp = new TempWorkspace();
        temp.Write(Bundle + "policies/Old.xml", "<Quota name=\"Old\"/>");
        temp.Write(Bundle + "proxies/default.xml", "<ProxyEndpoint>");

        var act = () => RenameAsync(temp, "New");

        await act.Should().ThrowAsync<System.Xml.XmlException>();
        temp.Read(Bundle + "policies/Old.xml").Should().Be("<Quota name=\"Old\"/>");
    }

    [Fact]
    public async Task Rename_ChangingOnlyTheCase_IsApplied()
    {
        using var temp = new TempWorkspace();
        temp.Write(Bundle + "policies/Old.xml", "<Quota name=\"Old\"/>");
        temp.Write(Bundle + "proxies/default.xml", Endpoint);

        await RenameAsync(temp, "OLD");

        Directory.GetFiles(temp.PathOf(Bundle + "policies")).Select(Path.GetFileName).Should().Equal("OLD.xml");
        temp.Read(Bundle + "proxies/default.xml").Should().Contain("<Name>OLD</Name>");
    }

    [Fact]
    public async Task Rename_ToPathOutsidePolicies_Throws()
    {
        using var temp = new TempWorkspace();
        temp.Write(Bundle + "policies/Old.xml", "<Quota name=\"Old\"/>");

        var act = () => RenameAsync(temp, "../fora");

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task GeneratePolicy_WhenFileExists_DoesNotOverwrite()
    {
        using var temp = new TempWorkspace();
        var existing = temp.Write(Bundle + "policies/SA.xml", "mine");
        var useCase = new GeneratePolicyUseCase(new PolicyTemplateRepository(), temp.Repository);
        var parameters = new Dictionary<string, string> { ["PolicyName"] = "SA", ["Rate"] = "10ps" };

        var act = () => useCase.ExecuteAtPathAsync(Path.GetDirectoryName(existing)!, "SpikeArrest", parameters, ct: Ct);

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await File.ReadAllTextAsync(existing, Ct)).Should().Be("mine");
    }

    [Fact]
    public async Task Diff_AfterCaseOnlyRename_DoesNotThrow()
    {
        using var temp = new TempWorkspace();
        var path = temp.Write(Bundle + "proxies/default.xml", "<a/>");
        var snapshots = new BundleSnapshotRepository();
        await snapshots.CreateSnapshotAsync(temp.Workspace, Ct);
        File.Move(path, temp.PathOf(Bundle + "proxies/Default.xml"));

        var diff = await snapshots.GetDiffAsync(temp.Workspace, Ct);

        diff.HasChanges.Should().BeFalse();
    }

    [Fact]
    public async Task Diff_WithCorruptedSnapshot_ReportsEverythingAsAdded()
    {
        using var temp = new TempWorkspace();
        temp.Write(Bundle + "proxies/default.xml", "<a/>");
        temp.Write(".studio/last_deploy_snapshot.json", "{ broken");

        var diff = await new BundleSnapshotRepository().GetDiffAsync(temp.Workspace, Ct);

        diff.AddedFiles.Should().ContainSingle();
    }

    [Fact]
    public void Lint_ReportsMalformedEndpoint()
    {
        using var temp = new TempWorkspace();
        temp.Write(Bundle + "proxies/default.xml", "<ProxyEndpoint>");

        var result = new BundleLinter().Lint(temp.Workspace.RootPath, "orders");

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void FilterResults_DistinguishesFilesWithTheSameName()
    {
        const string root = "C:/ws/apiproxies/orders/apiproxy/";
        var proxy = new ApigeeLintResult((root + "proxies/default.xml").Replace('/', Path.DirectorySeparatorChar), []);
        var target = new ApigeeLintResult((root + "targets/default.xml").Replace('/', Path.DirectorySeparatorChar), []);

        var filtered = ApigeeLintRunner.FilterResults([proxy, target], root + "targets/default.xml");

        filtered.Should().Equal(target);
    }

    private static Task<IReadOnlyList<string>> RenameAsync(TempWorkspace temp, string newName) =>
        new RenamePolicyUseCase(new XmlRenameRefactoringService())
            .ExecuteAsync(temp.Workspace.RootPath, "orders", "Old", newName, Ct);
}
