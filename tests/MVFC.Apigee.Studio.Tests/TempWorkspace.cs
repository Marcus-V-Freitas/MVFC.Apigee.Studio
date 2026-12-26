namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Isolated workspaces root on disk, removed at the end of each test.
/// </summary>
public sealed class TempWorkspace : IDisposable
{
    public TempWorkspace(string workspaceFolder = "ws")
    {
        Root = Path.Combine(Path.GetTempPath(), "apigee-studio-tests", Guid.NewGuid().ToString("N"));
        Workspace = new ApigeeWorkspace("ws", Path.Combine(Root, workspaceFolder));
        Directory.CreateDirectory(Workspace.RootPath);
        Repository = new WorkspaceFileSystemRepository(
            new ConfigurationBuilder().AddInMemoryCollection([new("WorkspacesRoot", Root)]).Build(),
            NullLogger<WorkspaceFileSystemRepository>.Instance);
    }

    public string Root { get; }

    public ApigeeWorkspace Workspace { get; }

    public WorkspaceFileSystemRepository Repository { get; }

    public string Write(string relativePath, string content)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public string Read(string relativePath) => File.ReadAllText(PathOf(relativePath));

    public string PathOf(string relativePath) => Path.GetFullPath(Path.Combine(Workspace.RootPath, relativePath));

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
