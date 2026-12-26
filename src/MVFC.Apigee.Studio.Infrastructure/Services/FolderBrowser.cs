namespace MVFC.Apigee.Studio.Infrastructure.Services;

/// <summary>
/// Browses the local file system on Windows, Linux and macOS.
/// </summary>
public sealed class FolderBrowser(IConfiguration config) : IFolderBrowser
{
    // The defaults already skip hidden and system entries.
    private static readonly EnumerationOptions Visible = new() { IgnoreInaccessible = true };

    /// <inheritdoc/>
    public string WorkspacesFolder => WorkspaceFileSystemRepository.ResolveWorkspacesRoot(config);

    /// <inheritdoc/>
    public string HomeFolder => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <inheritdoc/>
    public string Resolve(string path)
    {
        path = path.Trim();
        if (path is "~")
            return HomeFolder;
        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
            path = Path.Combine(HomeFolder, path[2..]);

        if (!Path.IsPathFullyQualified(path) || path.Contains('\0', StringComparison.Ordinal))
        {
            var example = OperatingSystem.IsWindows() ? @"C:\Projetos\colecoes" : "/home/voce/colecoes";
            throw new InvalidOperationException($"Informe o caminho completo, como {example}.");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    /// <inheritdoc/>
    public FolderListing List(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            if (OperatingSystem.IsWindows())
                return new FolderListing(string.Empty, null, [.. DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name)], []);

            path = "/";
        }

        var folder = Resolve(path);
        try
        {
            var parent = Path.GetDirectoryName(folder);
            return new FolderListing(
                folder,
                parent ?? (OperatingSystem.IsWindows() ? string.Empty : null),
                ToList(Directory.EnumerateDirectories(folder, "*", Visible)),
                ToList(Directory.EnumerateFiles(folder, "*.json", Visible)));
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new InvalidOperationException("Esta pasta não existe.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Não foi possível abrir a pasta: " + ex.Message, ex);
        }
    }

    /// <summary>
    /// Names starting with a dot are hidden on Linux and macOS, but not on Windows.
    /// </summary>
    private static List<string> ToList(IEnumerable<string> paths) =>
        [.. paths.Where(p => !Path.GetFileName(p.AsSpan()).StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase)];
}
