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

        // On another machine the names remain, to be filled in again.
        var elsewhere = await Create(file, new EphemeralDataProtectionProvider()).GetAsync(ct);
        elsewhere.Globals.Should().Equal(new HttpVariable("A", "", IsHidden: true));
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
