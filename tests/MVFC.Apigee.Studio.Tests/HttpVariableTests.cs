using Microsoft.AspNetCore.DataProtection;

namespace MVFC.Apigee.Studio.Tests;

public sealed class HttpVariableTests
{
    [Fact]
    public void Find_UsesTheActiveEnvironmentAndThenTheGlobals()
    {
        var settings = new HttpVariableSettings(
            [new("HOST", "global"), new("ONLY_GLOBAL", "g"), new("EMPTY", "")],
            [new("dev", "Dev", [new("HOST", "dev"), new("ONLY_GLOBAL", "")]), new("prd", "Prd", [new("HOST", "prd")])],
            "dev");

        settings.Find("HOST").Should().Be("dev");
        settings.Find("ONLY_GLOBAL").Should().Be("g");
        settings.Find("EMPTY").Should().BeNull();
        (settings with { ActiveId = "prd" }).Find("HOST").Should().Be("prd");
        (settings with { ActiveId = null }).Find("HOST").Should().Be("global");
    }

    [Fact]
    public async Task Repository_KeepsTheVariablesAndEncryptsTheValues()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Root, "nova", "vars.json");
        var settings = new HttpVariableSettings(
            [new("A", "valor-secreto", IsHidden: true)], [new("e", "Dev", [new("B", "outro-secreto"), new("C", "")])], "e");
        var provider = new EphemeralDataProtectionProvider();

        await Create(file, provider).UpdateAsync(_ => settings, ct);

        (await Create(file, provider).GetAsync(ct)).Should().BeEquivalentTo(settings);
        (await File.ReadAllTextAsync(file, ct)).Should().NotContain("secreto").And.NotContain("\"active\"");

    }

    [Fact]
    public async Task UnreadableValues_AreToldApartFromEmptyOnesAndSurviveOtherChanges()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Root, "vars.json");
        var lostKey = new EphemeralDataProtectionProvider();
        var currentKey = new EphemeralDataProtectionProvider();
        await Create(file, lostKey).UpdateAsync(_ => new([new("LOST", "old-value"), new("EMPTY", "")], [new("e", "Dev", [new("LOST_TOO", "old-too")])], null), ct);

        var changed = await Create(file, currentKey).UpdateAsync(v => v with { Globals = [.. v.Globals, new("NEW", "new-value")], ActiveId = "e" }, ct);

        changed.UnreadableNames.Should().Equal("LOST", "LOST_TOO");
        var current = await Create(file, currentKey).GetAsync(ct);
        current.UnreadableNames.Should().Equal("LOST", "LOST_TOO");
        current.Find("NEW").Should().Be("new-value");
        current.Find("LOST").Should().BeNull();

        // With the right key again, nothing was lost.
        var recovered = await Create(file, lostKey).GetAsync(ct);
        recovered.Globals[0].Value.Should().Be("old-value");
        recovered.Find("LOST_TOO").Should().Be("old-too");
        recovered.UnreadableNames.Should().Equal("NEW");
    }

    [Fact]
    public void Find_WhenTheValueOfTheEnvironmentIsUnreadable_DoesNotUseTheGlobalOne()
    {
        var settings = new HttpVariableSettings([new("KEY", "global")], [new("e", "Dev", [new("KEY", "") { UnreadableValue = "x" }])], "e");

        settings.Find("KEY").Should().BeNull();
        settings.IsUnreadable("KEY").Should().BeTrue();
        (settings with { ActiveId = null }).IsUnreadable("KEY").Should().BeFalse();
    }

    [Fact]
    public async Task Dialog_KeepsUnreadableValuesUntilTheUserReplacesThem()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Root, "vars.json");
        await Create(file, new EphemeralDataProtectionProvider()).UpdateAsync(_ => new([new("KEPT", "a"), new("REPLACED", "b")], [], null), ct);
        var repository = Create(file, new EphemeralDataProtectionProvider());
        var before = await File.ReadAllTextAsync(file, ct);

        // The page also suggests the names without a value that the request uses.
        await SaveInDialogAsync(repository, ["KEPT", "REPLACED"], _ => { });
        (await File.ReadAllTextAsync(file, ct)).Should().Be(before);

        await SaveInDialogAsync(repository, ["KEPT", "REPLACED"], drafts => drafts[0].Variables[1].Value = "new");

        var settings = await repository.GetAsync(ct);
        settings.UnreadableNames.Should().Equal("KEPT");
        settings.Find("REPLACED").Should().Be("new");
    }

    [Fact]
    public async Task FailedWrite_LeavesNoTemporaryFile()
    {
        using var temp = new TempWorkspace();
        // A folder in the place of the file makes the last step of the write fail.
        var file = Path.Combine(temp.Root, "vars.json");
        Directory.CreateDirectory(file);

        var act = () => Create(file, new EphemeralDataProtectionProvider()).UpdateAsync(_ => new([new("A", "1")], [], null), TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<Exception>();
        File.Exists(file + ".tmp").Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedWrite_KeepsTheOriginalFile(bool cancelled)
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Root, "vars.json");
        var repository = Create(file, new EphemeralDataProtectionProvider());
        await repository.UpdateAsync(_ => new([new("A", "1")], [], null), ct);
        var before = await File.ReadAllTextAsync(file, ct);
        using var cts = new CancellationTokenSource();
        if (cancelled)
            await File.WriteAllTextAsync(file + ".tmp", "partial", ct);
        else
            Directory.CreateDirectory(file + ".tmp");

        var act = () => repository.UpdateAsync(v =>
        {
            if (cancelled)
                cts.Cancel();

            return v with { Globals = [new("A", "2")] };
        }, cts.Token);

        await act.Should().ThrowAsync<Exception>();
        (await File.ReadAllTextAsync(file, ct)).Should().Be(before);
        File.Exists(file + ".tmp").Should().BeFalse();
    }

    private static async Task SaveInDialogAsync(HttpVariableFileRepository repository, IReadOnlyCollection<string> missingNames, Action<List<EnvironmentDraft>> edit)
    {
        var ct = TestContext.Current.CancellationToken;
        HttpVariableSettings? saved = null;
        var dialog = new VariablesDialogHarness();
        dialog.Open(await repository.GetAsync(ct), missingNames, settings => saved = settings);
        edit(dialog.Drafts);
        await dialog.Save();
        await repository.UpdateAsync(_ => saved!, ct);
    }

    [Fact]
    public async Task Repository_WhenTheFileIsInvalid_DoesNotReplaceIt()
    {
        using var temp = new TempWorkspace();
        var ct = TestContext.Current.CancellationToken;
        var file = Path.Combine(temp.Root, "vars.json");
        await File.WriteAllTextAsync(file, "{ invalid", ct);

        var act = () => Create(file, new EphemeralDataProtectionProvider()).UpdateAsync(_ => HttpVariableSettings.Empty, ct);

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await File.ReadAllTextAsync(file, ct)).Should().Be("{ invalid");
    }

    [Theory]
    [InlineData("api-key", true)]
    [InlineData("API.KEY_1", true)]
    [InlineData("", false)]
    [InlineData("com espaço", false)]
    [InlineData("A\n", false)]
    public void IsValidName_AcceptsOnlyWhatCanBeReferenced(string name, bool expected) =>
        EnvironmentVariableResolver.IsValidName(name).Should().Be(expected);

    [Fact]
    public void NamesIn_ListsEachNameOnce() =>
        EnvironmentVariableResolver.NamesIn(["{{A}}/{{ B }}", null, "{{A}}", "{{x y}}"]).Should().Equal("A", "B");

    private static HttpVariableFileRepository Create(string file, IDataProtectionProvider provider) =>
        new(new ConfigurationBuilder().AddInMemoryCollection([new(HttpVariableFileRepository.PathKey, file)]).Build(), new DataProtectionSecretProtector(provider));
}
