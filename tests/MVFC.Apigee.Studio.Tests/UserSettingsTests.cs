namespace MVFC.Apigee.Studio.Tests;

public sealed class UserSettingsTests : IDisposable
{
    private readonly TempWorkspace _temp = new();

    private string Folder => Path.Combine(_temp.Root, "data");

    private string AppSettings => Path.Combine(_temp.Root, "appsettings.json");

    [Fact]
    public void WithoutAChoice_UsesTheDefaultFolderOfTheUser()
    {
        var (_, configuration) = Open();

        new FolderBrowser(configuration).WorkspacesFolder.Should().Be(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "apigee-workspaces"));
    }

    [Fact]
    public async Task Choice_IsUsedAtOnceAndInTheNextExecutions()
    {
        var chosen = Path.Combine(_temp.Root, "my workspaces");
        await File.WriteAllTextAsync(AppSettings, """{ "WorkspacesRoot": "old" }""", TestContext.Current.CancellationToken);
        var (settings, configuration) = Open();

        await settings.SaveWorkspacesRootAsync(chosen);

        new FolderBrowser(configuration).WorkspacesFolder.Should().Be(chosen);
        new FolderBrowser(Open().Configuration).WorkspacesFolder.Should().Be(chosen);
        Directory.Exists(chosen).Should().BeTrue();
        (await File.ReadAllTextAsync(AppSettings, TestContext.Current.CancellationToken)).Should().Contain("old").And.NotContain("my workspaces");
    }

    [Fact]
    public async Task Choice_DoesNotReplaceArgumentsNorOtherSettingsOfTheFile()
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, "settings.json"), """{ "Desktop": { "Enabled": false } }""", TestContext.Current.CancellationToken);
        var argument = Path.Combine(_temp.Root, "argument");
        var (settings, configuration) = Open("--WorkspacesRoot=" + argument);

        await settings.SaveWorkspacesRootAsync(Path.Combine(_temp.Root, "chosen"));

        new FolderBrowser(configuration).WorkspacesFolder.Should().Be(argument);
        Open().Configuration["Desktop:Enabled"].Should().Be("False");
    }

    public void Dispose() => _temp.Dispose();

    private (UserSettings Settings, ConfigurationManager Configuration) Open(params string[] args)
    {
        var configuration = new ConfigurationManager();
        configuration.AddJsonFile(AppSettings, optional: true).AddCommandLine(args);
        return (new UserSettings(configuration, Folder), configuration);
    }
}
