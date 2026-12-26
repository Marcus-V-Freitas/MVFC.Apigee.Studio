namespace MVFC.Apigee.Studio.Infrastructure.Repositories;

/// <summary>
/// Implementation of <see cref="IBundleSnapshotRepository"/> using a local metadata file.
/// </summary>
public sealed class BundleSnapshotRepository : IBundleSnapshotRepository
{
    private sealed record SnapshotMetadata(IReadOnlyDictionary<string, string> FileHashes);

    /// <inheritdoc/>
    public async Task CreateSnapshotAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var hashes = await CalculateHashesAsync(workspace, ct);
        var metadata = new SnapshotMetadata(hashes);

        var snapshotPath = GetSnapshotPath(workspace);
        var dir = Path.GetDirectoryName(snapshotPath)!;
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(metadata);
        await File.WriteAllTextAsync(snapshotPath, json, ct);
    }

    /// <inheritdoc/>
    public async Task<BundleDiff> GetDiffAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var snapshotPath = GetSnapshotPath(workspace);
        if (!File.Exists(snapshotPath))
        {
            // First deploy: everything is new
            var allFiles = await CalculateHashesAsync(workspace, ct);
            return new BundleDiff([.. allFiles.Keys], [], []);
        }

        var currentHashes = await CalculateHashesAsync(workspace, ct);
        var previousHashes = await LoadSnapshotHashesAsync(snapshotPath, ct);

        var added = currentHashes.Keys.Except(previousHashes.Keys, StringComparer.OrdinalIgnoreCase).ToList();
        var removed = previousHashes.Keys.Except(currentHashes.Keys, StringComparer.OrdinalIgnoreCase).ToList();
        var modified = currentHashes.Keys
            .Intersect(previousHashes.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(file => !string.Equals(currentHashes[file], previousHashes[file], StringComparison.Ordinal))
            .ToList();

        return new BundleDiff(added, modified, removed);
    }

    /// <summary>
    /// Loads the hashes of the last deployment with case-insensitive keys, matching the current hashes.
    /// An unreadable snapshot is treated as "never deployed" so it cannot block new deployments.
    /// </summary>
    private static async Task<Dictionary<string, string>> LoadSnapshotHashesAsync(string snapshotPath, CancellationToken ct)
    {
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var json = await File.ReadAllTextAsync(snapshotPath, ct);
            foreach (var (file, hash) in JsonSerializer.Deserialize<SnapshotMetadata>(json)?.FileHashes ?? new Dictionary<string, string>(StringComparer.Ordinal))
                hashes[file] = hash;
        }
        catch (JsonException)
        {
            hashes.Clear();
        }

        return hashes;
    }

    /// <summary>
    /// Gets the path to the snapshot metadata file for a workspace.
    /// </summary>
    private static string GetSnapshotPath(ApigeeWorkspace workspace)
        => Path.Combine(workspace.RootPath, ".studio", "last_deploy_snapshot.json");

    /// <summary>
    /// Calculates SHA256 hashes for all relevant files in the workspace bundle.
    /// </summary>
    private static Task<IReadOnlyDictionary<string, string>> CalculateHashesAsync(ApigeeWorkspace workspace, CancellationToken ct) =>
        Task.Run<IReadOnlyDictionary<string, string>>(() => CalculateHashes(workspace, ct), ct);

    private static Dictionary<string, string> CalculateHashes(ApigeeWorkspace workspace, CancellationToken ct)
    {
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        const string searchPattern = "*.*";

        // 1. Check for standard structure: apiproxies/, sharedflows/, environments/
        var standardFolders = new[] { "apiproxies", "sharedflows", "environments" };
        foreach (var dirName in standardFolders)
        {
            var dirPath = Path.Combine(workspace.RootPath, dirName);
            if (!Directory.Exists(dirPath))
                continue;

            foreach (var file in Directory.EnumerateFiles(dirPath, searchPattern, SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(workspace.RootPath, file);
                hashes[relative] = ComputeHash(file);
            }
        }

        // 2. Check for flat structure: apiproxy/ or sharedflowbundle/ (at root)
        foreach (var flatName in new[] { "apiproxy", "sharedflowbundle" })
        {
            var flatDir = Path.Combine(workspace.RootPath, flatName);
            if (!Directory.Exists(flatDir))
                continue;

            foreach (var file in Directory.EnumerateFiles(flatDir, searchPattern, SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(workspace.RootPath, file);
                hashes[relative] = ComputeHash(file);
            }
        }

        return hashes;
    }

    /// <summary>
    /// Computes the SHA256 hash of a file.
    /// </summary>
    private static string ComputeHash(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
