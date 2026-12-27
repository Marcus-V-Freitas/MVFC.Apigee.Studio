using Microsoft.Extensions.Configuration.Json;

namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Choices of the current user, kept away from the application so that they survive updates and are not published with it.
/// </summary>
public sealed class UserSettings
{
    private readonly IConfigurationRoot _configuration;
    private readonly string _file;

    /// <summary>
    /// Adds the choices to the configuration: they replace <c>appsettings.json</c>, but not environment variables or arguments.
    /// </summary>
    public UserSettings(ConfigurationManager configuration, string folder)
    {
        _configuration = configuration;
        _file = Path.Combine(folder, "settings.json");

        var source = new JsonConfigurationSource { Path = _file, Optional = true };
        source.ResolveFileProvider();
        IList<IConfigurationSource> sources = configuration.Sources;
        sources.Insert(sources.Count - sources.Reverse().TakeWhile(s => s is not JsonConfigurationSource).Count(), source);
    }

    /// <summary>
    /// Folder of the user for the data of the Studio.
    /// </summary>
    public static string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "MVFC.Apigee.Studio");

    /// <summary>
    /// Changes the folder of the workspaces, creating it when needed.
    /// </summary>
    public async Task SaveWorkspacesRootAsync(string workspacesRoot)
    {
        Directory.CreateDirectory(workspacesRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);

        var settings = File.Exists(_file) ? JsonNode.Parse(await File.ReadAllTextAsync(_file)) as JsonObject ?? [] : [];
        settings["WorkspacesRoot"] = workspacesRoot;
        await File.WriteAllTextAsync(_file, settings.ToString());
        _configuration.Reload();
    }
}
