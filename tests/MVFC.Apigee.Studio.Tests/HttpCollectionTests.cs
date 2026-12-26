namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Tests for the HTTP requests saved in collections.
/// </summary>
public sealed class HttpCollectionTests
{
    private static SavedHttpRequest Request(string id, string folder = "", string url = "http://localhost:8998/a") =>
        new(id, "Requisição " + id, folder, "POST", url, [new("Accept", "application/json")], "{ \"a\": 1 }");

    private static HttpCollectionFileRepository CreateRepository(TempWorkspace temp)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection([new("WorkspacesRoot", temp.Root)]).Build();
        return new(config, new FolderBrowser(config));
    }

    private static string FileIn(string folder, string name) => Path.Combine(folder, name + HttpCollectionFileRepository.CollectionExtension);

    [Fact]
    public async Task SavedRequests_AreReadBackByAnotherInstance()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var collection = RequestGroup.Create("Pedidos").SaveRequest(Request("1", "Clientes"));

        await CreateRepository(temp).UpdateAsync(all => [.. all, collection], ct);

        (await CreateRepository(temp).GetAllAsync(ct)).Should().BeEquivalentTo([collection]);
        temp.Repository.ListAll().Should().ContainSingle();
    }

    [Fact]
    public async Task SimultaneousSaves_KeepEveryRequest()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var collection = RequestGroup.Create("Pedidos");
        await CreateRepository(temp).UpdateAsync(_ => [collection], ct);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => CreateRepository(temp).UpdateAsync(
            all => HttpCollectionEditor.SaveRequest(all, collection.Id, Request($"r{i}")), ct)));

        (await CreateRepository(temp).GetAllAsync(ct))[0].Requests.Should().HaveCount(20);
    }

    [Fact]
    public async Task InvalidFile_IsReportedAndNeverOverwritten()
    {
        using var temp = new TempWorkspace();
        var path = Path.Combine(temp.Root, HttpCollectionFileRepository.FileName);
        await File.WriteAllTextAsync(path, "{ broken", TestContext.Current.CancellationToken);

        var act = () => CreateRepository(temp).UpdateAsync(_ => [], TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be("{ broken");
    }

    [Fact]
    public async Task FileEditedByHand_MissingFieldsAreFilledIn()
    {
        using var temp = new TempWorkspace();
        await File.WriteAllTextAsync(
            Path.Combine(temp.Root, HttpCollectionFileRepository.FileName),
            """[{ "id": "c", "name": "Minha", "requests": [{ "id": "r", "url": "http://x" }] }]""",
            TestContext.Current.CancellationToken);

        var collection = (await CreateRepository(temp).GetAllAsync(TestContext.Current.CancellationToken))[0];

        collection.Folders.Should().BeEmpty();
        collection.Requests[0].Should().BeEquivalentTo(new SavedHttpRequest("r", "", "", "GET", "http://x", [], ""));
    }

    [Fact]
    public void SaveRequest_WithAKnownId_UpdatesInPlaceAndCreatesTheFolder()
    {
        var collection = RequestGroup.Create("c").SaveRequest(Request("1")).SaveRequest(Request("2"));

        var updated = collection.SaveRequest(Request("1", "Nova", "http://outro"));

        updated.Requests.Select(r => r.Id).Should().Equal("1", "2");
        updated.Requests[0].Url.Should().Be("http://outro");
        updated.Folders.Should().Equal("Nova");
    }

    [Fact]
    public void SaveRequest_InAnotherCollection_MovesIt()
    {
        var first = RequestGroup.Create("a").SaveRequest(Request("1"));
        var second = RequestGroup.Create("b");

        var updated = HttpCollectionEditor.SaveRequest([first, second], second.Id, Request("1"));

        updated[0].Requests.Should().BeEmpty();
        updated[1].Requests.Should().ContainSingle();
    }

    [Fact]
    public void Folders_RenameKeepsTheRequestsAndRemoveDeletesThem()
    {
        var collection = RequestGroup.Create("c").SaveRequest(Request("1", "A")).SaveRequest(Request("2"));

        var renamed = collection.RenameFolder("A", "B");
        renamed.Folders.Should().Equal("B");
        renamed.Requests[0].Folder.Should().Be("B");

        renamed.RemoveFolder("B").Requests.Select(r => r.Id).Should().Equal("2");
    }

    [Fact]
    public void AddFolder_WithARepeatedName_IsRejected()
    {
        var act = () => RequestGroup.Create("c").AddFolder("", "A").AddFolder("", " A ");

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Folders_CanBeNestedAtAnyDepth()
    {
        var collection = RequestGroup.Create("c");
        var path = string.Empty;
        for (var i = 0; i < 30; i++)
        {
            collection = collection.AddFolder(path, "n" + i);
            path = FolderPath.Combine(path, "n" + i);
        }

        collection = collection.SaveRequest(Request("1", path));

        collection.Folders.Should().HaveCount(30);
        collection.RemoveFolder("n0").Should().Match<RequestGroup>(c => c.Folders.Count == 0 && c.Requests.Count == 0);
    }

    [Fact]
    public void RenameFolder_TakesTheSubfoldersButNotTheOnesWithASimilarName()
    {
        var collection = RequestGroup.Create("c").SaveRequest(Request("1", "A/B/C")).SaveRequest(Request("2", "AB"));

        var renamed = collection.RenameFolder("A", "X").RenameFolder("X/B", "Y");

        renamed.Folders.Should().Equal("X", "X/Y", "X/Y/C", "AB");
        renamed.Requests.Select(r => r.Folder).Should().Equal("X/Y/C", "AB");
    }

    [Fact]
    public void MoveFolder_TakesEverythingAndRefusesItsOwnSubfolder()
    {
        var collection = RequestGroup.Create("c").SaveRequest(Request("1", "A/B")).SaveRequest(Request("2", "Z"));

        collection.MoveFolder("A/B", "Z").Requests[0].Folder.Should().Be("Z/B");
        collection.MoveFolder("A/B", "").Requests[0].Folder.Should().Be("B");

        var act = () => collection.MoveFolder("A", "A/B");
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Collection_WithAFolderOfItsOwn_IsSavedThereAndLinkedFromTheMainFile()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var folder = Path.Combine(temp.Root, "ws", "minhas coleções");
        var collection = RequestGroup.Create("Pedidos: v1/2");

        await CreateRepository(temp).AddAsync(collection, folder, ct);
        await CreateRepository(temp).UpdateAsync(all => HttpCollectionEditor.SaveRequest(all, collection.Id, Request("1", "A/B")), ct);

        var file = FileIn(folder, "Pedidos- v1-2");
        var saved = (await CreateRepository(temp).GetAllAsync(ct)).Should().ContainSingle().Subject;
        saved.Location.Should().Be(file);
        saved.Requests.Should().ContainSingle();
        (await File.ReadAllTextAsync(file, ct)).Should().Contain("Requisição 1").And.NotContain("\r");
        var main = await File.ReadAllTextAsync(Path.Combine(temp.Root, HttpCollectionFileRepository.FileName), ct);
        main.Should().Contain("ws/minhas coleções/Pedidos- v1-2").And.NotContain("Requisição 1");
    }

    [Fact]
    public async Task MoveAsync_TakesTheFileToTheNewFolderAndBackToTheDefault()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var collection = RequestGroup.Create("c").SaveRequest(Request("1"));
        var (first, second) = (Path.Combine(temp.Root, "a"), Path.Combine(temp.Root, "b"));
        var repository = CreateRepository(temp);
        await repository.AddAsync(collection, folder: null, ct);

        await repository.MoveAsync(collection.Id, first, ct);
        await repository.MoveAsync(collection.Id, second, ct);

        File.Exists(FileIn(first, "c")).Should().BeFalse();
        File.Exists(FileIn(second, "c")).Should().BeTrue();

        await repository.MoveAsync(collection.Id, folder: null, ct);

        File.Exists(FileIn(second, "c")).Should().BeFalse();
        (await repository.GetAllAsync(ct))[0].Should().BeEquivalentTo(collection);
    }

    [Fact]
    public async Task NewFile_NeverReplacesAnExistingOne()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var file = FileIn(temp.Root, "c");
        await File.WriteAllTextAsync(file, "do usuário", ct);

        var act = () => CreateRepository(temp).AddAsync(RequestGroup.Create("c"), temp.Root, ct);

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await File.ReadAllTextAsync(file, ct)).Should().Be("do usuário");
    }

    [Fact]
    public async Task MissingFile_KeepsTheOtherCollectionsAndIsNeverRewritten()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var repository = CreateRepository(temp);
        var (lost, kept) = (RequestGroup.Create("lost"), RequestGroup.Create("kept"));
        await repository.AddAsync(lost, Path.Combine(temp.Root, "a"), ct);
        await repository.AddAsync(kept, folder: null, ct);
        File.Delete(FileIn(Path.Combine(temp.Root, "a"), "lost"));

        var all = await repository.UpdateAsync(c => HttpCollectionEditor.SaveRequest(c, kept.Id, Request("1")), ct);

        all[0].Error.Should().NotBeNull();
        all[1].Requests.Should().ContainSingle();
        var act = () => repository.UpdateAsync(c => HttpCollectionEditor.SaveRequest(c, lost.Id, Request("2")), ct);
        await act.Should().ThrowAsync<InvalidOperationException>();
        File.Exists(FileIn(Path.Combine(temp.Root, "a"), "lost")).Should().BeFalse();
    }

    [Fact]
    public async Task OpenAsync_AddsAFileFromSomeoneElseButNotACopyNorAnotherFormat()
    {
        using var mine = new TempWorkspace();
        using var theirs = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        await CreateRepository(theirs).AddAsync(RequestGroup.Create("time").SaveRequest(Request("1")), theirs.Root, ct);
        var file = FileIn(theirs.Root, "time");
        var copy = FileIn(theirs.Root, "copia");
        File.Copy(file, copy);
        var postman = Path.Combine(theirs.Root, "postman.json");
        await File.WriteAllTextAsync(postman, """{ "info": { "name": "x" }, "item": [] }""", ct);
        var repository = CreateRepository(mine);

        (await repository.OpenAsync(file, ct))[0].Requests.Should().ContainSingle();

        foreach (var refused in new[] { file, copy, postman })
        {
            var act = () => repository.OpenAsync(refused, ct);
            await act.Should().ThrowAsync<InvalidOperationException>();
        }

        (await repository.UpdateAsync(all => HttpCollectionEditor.Remove(all, all[0].Id), ct)).Should().BeEmpty();
        File.Exists(file).Should().BeTrue();
    }

    [Fact]
    public void FolderBrowser_ListsVisibleFoldersAndExpandsTheHomeFolder()
    {
        using var temp = new TempWorkspace();
        Directory.CreateDirectory(Path.Combine(temp.Root, "b"));
        Directory.CreateDirectory(Path.Combine(temp.Root, ".oculta"));
        temp.Write("../dados.json", "{}");
        var browser = new FolderBrowser(new ConfigurationBuilder().Build());

        var listing = browser.List(temp.Root + Path.DirectorySeparatorChar);

        listing.Path.Should().Be(temp.Root);
        listing.Parent.Should().Be(Path.GetDirectoryName(temp.Root));
        listing.Folders.Select(Path.GetFileName).Should().Equal("b", "ws");
        listing.Files.Select(Path.GetFileName).Should().Equal("dados.json");
        browser.Resolve("~/x").Should().Be(Path.Combine(browser.HomeFolder, "x"));
        browser.List(string.Empty).Folders.Should().NotBeEmpty();

        var act = () => browser.Resolve("relativo/x");
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void HasSameContent_IgnoresNameAndFolderButNotHeaders()
    {
        var request = Request("1");

        request.HasSameContent(request with { Name = "x", Folder = "y", Headers = [new("Accept", "application/json")] }).Should().BeTrue();
        request.HasSameContent(request with { Headers = [new("Accept", "text/plain")] }).Should().BeFalse();
    }

    [Fact]
    public async Task FailedWrite_LeavesNoTemporaryFile()
    {
        using var temp = new TempWorkspace();
        // A folder in the place of the file makes the last step of the write fail.
        Directory.CreateDirectory(Path.Combine(temp.Root, HttpCollectionFileRepository.FileName));

        var act = () => CreateRepository(temp).AddAsync(RequestGroup.Create("c"), folder: null, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<Exception>();
        Directory.EnumerateFiles(temp.Root, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public async Task Collection_InFolderStartingWithDoubleDotsInsideRoot_UsesRelativePath()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var folder = Path.Combine(temp.Root, "..backup");
        var collection = RequestGroup.Create("Pedidos");

        await CreateRepository(temp).AddAsync(collection, folder, ct);

        var main = await File.ReadAllTextAsync(Path.Combine(temp.Root, HttpCollectionFileRepository.FileName), ct);
        main.Should().Contain("\"file\": \"..backup/Pedidos.http-collection.json\"");
    }
}
