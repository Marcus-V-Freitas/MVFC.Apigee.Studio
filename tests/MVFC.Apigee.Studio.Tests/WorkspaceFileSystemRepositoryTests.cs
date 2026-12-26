namespace MVFC.Apigee.Studio.Tests;

public sealed class WorkspaceFileSystemRepositoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Create_OverExistingFolder_KeepsUserFiles()
    {
        using var temp = new TempWorkspace();
        temp.Write("environments/local/targetservers.json", "mine");
        temp.Write("environments/local/caches.json", "mine");
        temp.Write("environments/local/flowhooks.json", "mine");
        temp.Write("apiproxies/orders/apiproxy/proxies/default.xml", "<mine/>");
        temp.Write("apiproxies/orders/apiproxy/targets/default.xml", "<mine/>");

        temp.Repository.Create("ws", customPath: null, ["orders"]);

        temp.Read("environments/local/targetservers.json").Should().Be("mine");
        temp.Read("environments/local/caches.json").Should().Be("mine");
        temp.Read("environments/local/flowhooks.json").Should().Be("mine");
        temp.Read("apiproxies/orders/apiproxy/proxies/default.xml").Should().Be("<mine/>");
        temp.Read("apiproxies/orders/apiproxy/targets/default.xml").Should().Be("<mine/>");
    }

    [Fact]
    public void Create_NewWorkspace_ScaffoldsStructure()
    {
        using var temp = new TempWorkspace();

        var created = temp.Repository.Create("novo", customPath: null, ["orders"]);

        File.Exists(Path.Combine(created.RootPath, "environments", "local", "targetservers.json")).Should().BeTrue();
        File.Exists(Path.Combine(created.RootPath, "apiproxies", "orders", "apiproxy", "proxies", "default.xml")).Should().BeTrue();
        temp.Repository.ListAll().Select(w => w.Name).Should().BeEquivalentTo("novo", "ws");
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("../fora")]
    public void Create_WithNameThatIsNotAFolderName_Throws(string name)
    {
        using var temp = new TempWorkspace();

        var act = () => temp.Repository.Create(name, customPath: null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_AtCustomPathUnderRoot_ReturnsTheNameThatIsListed()
    {
        using var temp = new TempWorkspace();

        var created = temp.Repository.Create("apelido", Path.Combine(temp.Root, "pasta"));

        temp.Repository.ListAll().Should().Contain(created);
    }

    [Fact]
    public void Create_AtCustomPathWithNameInUse_ThrowsInsteadOfHidingTheOther()
    {
        using var temp = new TempWorkspace();

        var act = () => temp.Repository.Create("ws", Path.Combine(temp.Root, "nivel", "outro"));

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task BuildWorkspaceZip_UnderFolderNamedBin_IncludesFiles()
    {
        using var temp = new TempWorkspace("bin/ws");
        temp.Write("apiproxies/orders/apiproxy/orders.xml", "<APIProxy/>");
        temp.Write("apiproxies/orders/apiproxy/node_modules/x.js", "x");

        var entries = await ZipEntriesAsync(temp);

        entries.Should().Equal("src/main/apigee/apiproxies/orders/apiproxy/orders.xml");
    }

    [Fact]
    public async Task BuildWorkspaceZip_FlatSharedFlow_IsIncluded()
    {
        using var temp = new TempWorkspace();
        temp.Write("sharedflowbundle/ws.xml", "<SharedFlowBundle/>");

        var entries = await ZipEntriesAsync(temp);

        entries.Should().Equal("src/main/apigee/sharedflows/ws/sharedflowbundle/ws.xml");
    }

    [Fact]
    public async Task SaveTestResources_WithMalformedFile_DoesNotOverwriteAnything()
    {
        using var temp = new TempWorkspace();
        temp.Write("test/products.json", "[]");
        temp.Write("test/developers.json", "[ { broken");

        var act = () => temp.Repository.SaveTestResourcesAsync(temp.Workspace, new TestResources([new ApiProduct { Name = "p" }], [], []), Ct);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*developers.json*");
        temp.Read("test/products.json").Should().Be("[]");
        temp.Read("test/developers.json").Should().Be("[ { broken");
    }

    [Fact]
    public void ListAll_WithForwardSlashesInTheConfiguredRoot_ReturnsNormalizedPaths()
    {
        using var temp = new TempWorkspace();
        var repository = new WorkspaceFileSystemRepository(
            new ConfigurationBuilder().AddInMemoryCollection([new("WorkspacesRoot", temp.Root.Replace('\\', '/') + "/")]).Build(),
            NullLogger<WorkspaceFileSystemRepository>.Instance);

        repository.ListAll().Should().ContainSingle().Which.RootPath.Should().Be(temp.Workspace.RootPath);
    }

    [Fact]
    public async Task LoadTree_HidesGitAndNodeModulesButKeepsOtherDotFiles()
    {
        using var temp = new TempWorkspace();
        temp.Write(".git/HEAD", "");
        temp.Write("apiproxies/orders/node_modules/pkg/index.js", "");
        temp.Write("apiproxies/orders/package.json", "{}");
        temp.Write(".gitignore", "");
        temp.Write(".github/ci.yml", "");

        var tree = await temp.Repository.LoadTreeAsync(temp.Workspace, Ct);

        Flatten(tree).Should().BeEquivalentTo("ws", "apiproxies", "orders", "package.json", ".github", "ci.yml", ".gitignore");
    }

    private static IEnumerable<string> Flatten(WorkspaceItem item) => [item.Name, .. item.Children.SelectMany(Flatten)];

    private static async Task<List<string>> ZipEntriesAsync(TempWorkspace temp)
    {
        var zipPath = await temp.Repository.BuildWorkspaceZipAsync(temp.Workspace, Ct);
        try
        {
            await using var zip = await ZipFile.OpenReadAsync(zipPath, Ct);
            return [.. zip.Entries.Select(e => e.FullName)];
        }
        finally
        {
            File.Delete(zipPath);
        }
    }
}
