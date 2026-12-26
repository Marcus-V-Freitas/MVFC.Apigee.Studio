namespace MVFC.Apigee.Studio.Infrastructure.Repositories;

/// <summary>
/// Provides file system-based operations for managing Apigee workspaces, proxies, shared flows, and related files.
/// </summary>
public sealed class WorkspaceFileSystemRepository(IConfiguration config, ILogger<WorkspaceFileSystemRepository> logger) : IWorkspaceRepository
{
    private readonly ILogger<WorkspaceFileSystemRepository> _logger = logger;
    private static readonly string[] ProxySubFolders =
        ["apiproxy", "apiproxy/policies", "apiproxy/proxies", "apiproxy/targets", "apiproxy/resources"];

    private static readonly string[] ExcludedFolders = ["bin", "obj", ".git", ".vscode", ".idea", "node_modules", ".antigravity"];

    /// <summary>
    /// Folders hidden from the file tree: thousands of entries nobody edits here, which only slow it down.
    /// </summary>
    private static readonly string[] HiddenTreeFolders = [".git", "node_modules"];

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Indent = true,
        IndentChars = "    ",
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        OmitXmlDeclaration = false,
    };

    private readonly IConfiguration _config = config;

    /// <summary>
    /// Gets the root directory for all workspaces, normalized because item paths are compared as text.
    /// </summary>
    private string WorkspacesRoot => ResolveWorkspacesRoot(_config);

    internal static string ResolveWorkspacesRoot(IConfiguration config)
    {
        var configured = config["WorkspacesRoot"];

        // A path left by a Windows machine would become a folder called "C:\..." inside the application.
        var isFromWindows = !OperatingSystem.IsWindows() && configured?.Trim() is [_, ':', ..];
        return string.IsNullOrWhiteSpace(configured) || isFromWindows
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "apigee-workspaces")
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured.Trim()));
    }

    private string CustomWorkspacesFile =>
        Path.Combine(WorkspacesRoot, ".workspaces.json");

    private Dictionary<string, string> LoadCustomWorkspaces()
    {
        if (!File.Exists(CustomWorkspacesFile))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var json = File.ReadAllText(CustomWorkspacesFile);
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return data is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };

    private static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new() { PropertyNameCaseInsensitive = true };

    private void SaveCustomWorkspaces(Dictionary<string, string> customWorkspaces)
    {
        Directory.CreateDirectory(WorkspacesRoot);
        File.WriteAllText(CustomWorkspacesFile, JsonSerializer.Serialize(customWorkspaces, IndentedJsonOptions));
    }

    /// <summary>
    /// Gets the root path of the specified Apigee workspace.
    /// </summary>
    /// <param name="workspace">The workspace instance.</param>
    /// <returns>The root path as a string.</returns>
    private static string ApigeeRoot(ApigeeWorkspace workspace) =>
        workspace.RootPath;

    /// <inheritdoc/>
    public IReadOnlyList<ApigeeWorkspace> ListAll()
    {
        var workspaces = new Dictionary<string, ApigeeWorkspace>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(WorkspacesRoot))
        {
            foreach (var dir in Directory.GetDirectories(WorkspacesRoot))
            {
                var name = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(name) &&
                    !name.StartsWith('.') &&
                    !name.Equals("bin", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("obj", StringComparison.OrdinalIgnoreCase))
                {
                    workspaces[name] = new ApigeeWorkspace(name, Path.Combine(WorkspacesRoot, name));
                }
            }
        }

        foreach (var (name, path) in LoadCustomWorkspaces())
        {
            if (!workspaces.ContainsKey(name) && Directory.Exists(path))
            {
                workspaces[name] = new ApigeeWorkspace(name, Path.GetFullPath(path));
            }
        }

        return [.. workspaces.Values.OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListApiProxies(ApigeeWorkspace workspace)
    {
        var path = Path.Combine(ApigeeRoot(workspace), "apiproxies");
        var proxies = new List<string>();

        if (Directory.Exists(path))
        {
            proxies.AddRange(Directory.GetDirectories(path).Select(Path.GetFileName).OfType<string>());
        }

        // Check for flat structure ROOT/apiproxy
        if (Directory.Exists(Path.Combine(ApigeeRoot(workspace), "apiproxy")) &&
            !proxies.Contains(workspace.Name))
        {
            proxies.Add(workspace.Name);
        }

        return [.. proxies.Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> ListSharedFlows(ApigeeWorkspace workspace)
    {
        var path = Path.Combine(ApigeeRoot(workspace), "sharedflows");
        var flows = new List<string>();

        if (Directory.Exists(path))
        {
            flows.AddRange(Directory.GetDirectories(path).Select(Path.GetFileName).OfType<string>());
        }

        // Check for flat structure ROOT/sharedflowbundle
        if (Directory.Exists(Path.Combine(ApigeeRoot(workspace), "sharedflowbundle")) &&
            !flows.Contains(workspace.Name))
        {
            flows.Add(workspace.Name);
        }

        return [.. flows.Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public ApigeeWorkspace Create(string name, string? customPath, IReadOnlyList<string>? initialProxies = null)
    {
        name = name.Trim();
        FileNameGuard.EnsureValid(name, nameof(name));

        var proxyNames = (initialProxies ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .ToList();
        foreach (var proxyName in proxyNames)
            FileNameGuard.EnsureValid(proxyName, nameof(initialProxies));

        string fullPath;
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            var trimmedCustomPath = customPath.Trim();
            fullPath = Path.IsPathRooted(trimmedCustomPath)
                ? Path.GetFullPath(trimmedCustomPath)
                : Path.GetFullPath(Path.Combine(WorkspacesRoot, trimmedCustomPath));
        }
        else
        {
            fullPath = Path.GetFullPath(Path.Combine(WorkspacesRoot, name));
        }

        fullPath = Path.TrimEndingDirectorySeparator(fullPath);
        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(WorkspacesRoot));
        var isDirectChildOfRoot = string.Equals(Path.GetDirectoryName(fullPath), normalizedRoot, StringComparison.OrdinalIgnoreCase);

        // Folders directly under the root are always listed by their folder name.
        if (isDirectChildOfRoot)
            name = Path.GetFileName(fullPath);
        else
            EnsureNameIsAvailable(name, fullPath);

        // Create the root folders
        Directory.CreateDirectory(Path.Combine(fullPath, "apiproxies"));
        Directory.CreateDirectory(Path.Combine(fullPath, "sharedflows"));
        Directory.CreateDirectory(Path.Combine(fullPath, "environments"));
        Directory.CreateDirectory(Path.Combine(fullPath, "test"));

        // Ensure 'local' environment exists on creation
        EnsureLocalEnvironmentSync(fullPath);

        foreach (var proxyName in proxyNames)
            ScaffoldApiProxy(fullPath, proxyName);

        if (!isDirectChildOfRoot)
        {
            var customWorkspaces = LoadCustomWorkspaces();
            customWorkspaces[name] = fullPath;
            SaveCustomWorkspaces(customWorkspaces);
        }

        return new ApigeeWorkspace(name, fullPath);
    }

    /// <summary>
    /// Prevents a workspace from hiding, or being hidden by, another one registered under the same name.
    /// </summary>
    private void EnsureNameIsAvailable(string name, string fullPath)
    {
        var existing = ListAll().FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null &&
            !string.Equals(Path.TrimEndingDirectorySeparator(existing.RootPath), fullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Já existe um workspace chamado '{name}' em '{existing.RootPath}'.");
        }
    }

    /// <inheritdoc/>
    public void Delete(ApigeeWorkspace workspace)
    {
        if (Directory.Exists(workspace.RootPath))
            Directory.Delete(workspace.RootPath, recursive: true);

        var customWorkspaces = LoadCustomWorkspaces();
        if (customWorkspaces.Remove(workspace.Name))
        {
            SaveCustomWorkspaces(customWorkspaces);
        }
    }

    /// <inheritdoc/>
    public ApigeeWorkspace RegisterExisting(string existingPath)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(existingPath.Trim()));

        if (!Directory.Exists(fullPath))
            throw new DirectoryNotFoundException($"Diretório não encontrado: {fullPath}");

        var name = Path.GetFileName(fullPath);
        var linkPath = Path.Combine(WorkspacesRoot, name);

        // If already inside WorkspacesRoot, just return it
        if (string.Equals(Path.GetDirectoryName(fullPath), Path.TrimEndingDirectorySeparator(Path.GetFullPath(WorkspacesRoot)), StringComparison.OrdinalIgnoreCase))
            return new ApigeeWorkspace(name, fullPath);

        // If a junction/dir with the same name already exists, use a unique name
        if (Directory.Exists(linkPath))
        {
            var counter = 2;
            while (Directory.Exists(linkPath + "-" + counter.ToString(CultureInfo.InvariantCulture)))
                counter++;
            name += string.Create(CultureInfo.InvariantCulture, $"-{counter}");
            linkPath = Path.Combine(WorkspacesRoot, name);
        }

        Directory.CreateDirectory(WorkspacesRoot);
        Directory.CreateSymbolicLink(linkPath, fullPath);

        return new ApigeeWorkspace(name, linkPath);
    }

    /// <inheritdoc/>
    public async Task EnsureEnvironmentAsync(ApigeeWorkspace workspace, string envName, CancellationToken ct = default)
    {
        var envsRoot = Path.Combine(ApigeeRoot(workspace), "environments");
        var envPath = Path.Combine(envsRoot, envName);
        Directory.CreateDirectory(envPath);

        if (!string.Equals(envName, "local", StringComparison.OrdinalIgnoreCase))
        {
            var localPath = Path.Combine(envsRoot, "local");
            if (!Directory.Exists(localPath))
            {
                await EnsureEnvironmentAsync(workspace, "local", ct);
            }
        }

        var proxies = ListApiProxies(workspace).ToList();
        var sharedFlows = ListSharedFlows(workspace).ToList();

        var json = BuildDeploymentsJson(proxies, sharedFlows);
        await File.WriteAllTextAsync(Path.Combine(envPath, "deployments.json"), json, Encoding.UTF8, ct);

        var mapsPath = Path.Combine(envPath, "maps.json");
        if (!File.Exists(mapsPath))
            await File.WriteAllTextAsync(mapsPath, SkeletonTemplateService.GetKvmJson(), Encoding.UTF8, ct);

        var cachesPath = Path.Combine(envPath, "caches.json");
        if (!File.Exists(cachesPath))
            await File.WriteAllTextAsync(cachesPath, SkeletonTemplateService.GetCachesJson(), Encoding.UTF8, ct);

        var targetsPath = Path.Combine(envPath, "targetservers.json");
        if (!File.Exists(targetsPath))
            await File.WriteAllTextAsync(targetsPath, SkeletonTemplateService.GetTargetServersJson(), Encoding.UTF8, ct);

        var flowhooksPath = Path.Combine(envPath, "flowhooks.json");
        if (!File.Exists(flowhooksPath))
            await File.WriteAllTextAsync(flowhooksPath, SkeletonTemplateService.GetFlowhooksJson(), Encoding.UTF8, ct);
    }

    /// <summary>
    /// Synchronously ensures that the 'local' environment exists and is populated with default configuration files.
    /// </summary>
    /// <param name="workspaceRoot">The physical path to the workspace root.</param>
    private static void EnsureLocalEnvironmentSync(string workspaceRoot)
    {
        var envsRoot = Path.Combine(workspaceRoot, "environments");
        var envPath = Path.Combine(envsRoot, "local");
        Directory.CreateDirectory(envPath);

        var deployPath = Path.Combine(envPath, "deployments.json");
        if (!File.Exists(deployPath))
            File.WriteAllText(deployPath, BuildDeploymentsJson([], []), Encoding.UTF8);

        var mapsPath = Path.Combine(envPath, "maps.json");
        if (!File.Exists(mapsPath))
            File.WriteAllText(mapsPath, SkeletonTemplateService.GetKvmJson(), Encoding.UTF8);

        var cachesPath = Path.Combine(envPath, "caches.json");
        if (!File.Exists(cachesPath))
            File.WriteAllText(cachesPath, SkeletonTemplateService.GetCachesJson(), Encoding.UTF8);

        var targetsPath = Path.Combine(envPath, "targetservers.json");
        if (!File.Exists(targetsPath))
            File.WriteAllText(targetsPath, SkeletonTemplateService.GetTargetServersJson(), Encoding.UTF8);

        var flowhooksPath = Path.Combine(envPath, "flowhooks.json");
        if (!File.Exists(flowhooksPath))
            File.WriteAllText(flowhooksPath, SkeletonTemplateService.GetFlowhooksJson(), Encoding.UTF8);
    }

    /// <summary>
    /// Builds a deployments.json string from lists of proxies and shared flows.
    /// </summary>
    /// <param name="proxies">List of proxy names.</param>
    /// <param name="sharedFlows">List of shared flow names.</param>
    /// <returns>A formatted JSON string.</returns>
    private static string BuildDeploymentsJson(List<string> proxies, List<string> sharedFlows)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true });

        writer.WriteStartObject();
        writer.WriteStartArray("proxies");
        foreach (var p in proxies)
        {
            writer.WriteStartObject();
            writer.WriteString("name", p);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        if (sharedFlows.Count > 0)
        {
            writer.WriteStartArray("sharedflows");
            foreach (var sf in sharedFlows)
            {
                writer.WriteStartObject();
                writer.WriteString("name", sf);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <inheritdoc/>
    public async Task<WorkspaceItem> LoadTreeAsync(ApigeeWorkspace workspace, CancellationToken ct = default) =>
        await Task.Run(() => BuildDirectory(new DirectoryInfo(workspace.RootPath), workspace.RootPath, "."), ct);

    /// <inheritdoc/>
    public async Task<string> ReadFileAsync(string absolutePath, CancellationToken ct = default) =>
        await File.ReadAllTextAsync(absolutePath, ct);

    /// <inheritdoc/>
    public async Task SaveFileAsync(string absolutePath, string content, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(absolutePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(absolutePath, content, ct);
    }

    /// <inheritdoc/>
    public async Task CreateFileAsync(string absolutePath, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        if (!File.Exists(absolutePath))
            await File.WriteAllTextAsync(absolutePath, string.Empty, ct);
    }

    /// <inheritdoc/>
    public Task CreateDirectoryAsync(string absolutePath, CancellationToken ct = default) =>
        Task.Run(() => Directory.CreateDirectory(absolutePath), ct);

    /// <inheritdoc/>
    public Task DeleteFileAsync(string absolutePath, CancellationToken ct = default) =>
        Task.Run(() => { if (File.Exists(absolutePath)) File.Delete(absolutePath); }, ct);

    /// <inheritdoc/>
    public Task DeleteDirectoryAsync(string absolutePath, CancellationToken ct = default) =>
        Task.Run(() => { if (Directory.Exists(absolutePath)) Directory.Delete(absolutePath, recursive: true); }, ct);

    /// <inheritdoc/>
    public async Task<string> BuildWorkspaceZipAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var zipPath = Path.Combine(Path.GetTempPath(), $"{workspace.Name}_full_{timestamp}_{Guid.NewGuid():N}.zip");

        try
        {
            await using var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                // List of folders to include in the bundle
                var foldersToProcess = new[] { "apiproxies", "sharedflows", "environments", "test", "apiproxy", "sharedflowbundle" };

                foreach (var folderName in foldersToProcess)
                {
                    var sourcePath = Path.Combine(workspace.RootPath, folderName);
                    if (!Directory.Exists(sourcePath))
                        continue;

                    // Map folders to their expected location in the Apigee bundle
                    var baseInZip = folderName switch
                    {
                        "apiproxy" => $"src/main/apigee/apiproxies/{workspace.Name}/apiproxy",
                        "sharedflowbundle" => $"src/main/apigee/sharedflows/{workspace.Name}/sharedflowbundle",
                        _ => $"src/main/apigee/{folderName}",
                    };

                    AddDirectoryToArchive(archive, sourcePath, baseInZip);
                }
            }

            return zipPath;
        }
        catch (Exception ex)
        {
            _logger.LogBuildZipError(ex, workspace.Name);
            if (File.Exists(zipPath))
                File.Delete(zipPath);
            throw;
        }
    }

    /// <summary>
    /// Recursively adds files from a source directory to a ZIP archive.
    /// </summary>
    /// <param name="archive">The target ZIP archive.</param>
    /// <param name="sourceDir">The physical source directory.</param>
    /// <param name="entryPathInZip">The base path within the ZIP archive.</param>
    private static void AddDirectoryToArchive(ZipArchive archive, string sourceDir, string entryPathInZip)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            // Only the path inside the bundle matters: the workspace itself may live under a folder such as "bin".
            var relativePath = Path.GetRelativePath(sourceDir, file);
            if (IsExcluded(relativePath))
                continue;

            var entryName = Path.Combine(entryPathInZip, relativePath).Replace('\\', '/');

            archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
        }
    }

    private static readonly char[] PathSeparators = ['/', '\\'];

    /// <summary>
    /// Checks if a path should be excluded based on the predefined excluded folders list.
    /// </summary>
    /// <param name="path">The file or directory path, relative to the bundle folder.</param>
    /// <returns>True if it should be excluded; otherwise, false.</returns>
    private static bool IsExcluded(string path)
    {
        var parts = path.ToLowerInvariant().Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        return parts.Any(p => ExcludedFolders.Contains(p));
    }

    /// <inheritdoc/>
    public async Task<TestResources> GetTestResourcesAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var testDir = Path.Combine(workspace.RootPath, "test");
        if (!Directory.Exists(testDir))
            return new TestResources([], [], []);

        var productsPath = Path.Combine(testDir, "products.json");
        var developersPath = Path.Combine(testDir, "developers.json");
        var appsPath = Path.Combine(testDir, "developerapps.json");

        var options = CaseInsensitiveJsonOptions;

        var products = await SafeLoadAsync<List<ApiProduct>>(productsPath, options, ct);
        var developers = await SafeLoadAsync<List<Developer>>(developersPath, options, ct);
        var apps = await SafeLoadAsync<List<DeveloperApp>>(appsPath, options, ct);

        return new TestResources(products, developers, apps);
    }

    /// <summary>
    /// Safely loads and deserializes a JSON file into a specified type.
    /// Returns a new instance if the file is missing or invalid.
    /// </summary>
    /// <typeparam name="T">The type to deserialize into.</typeparam>
    /// <param name="path">The file path.</param>
    /// <param name="options">Serializer options.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The deserialized object or a new instance.</returns>
    private async Task<T> SafeLoadAsync<T>(string path, JsonSerializerOptions options, CancellationToken ct) where T : new()
    {
        if (!File.Exists(path)) return new T();

        try
        {
            var content = await File.ReadAllTextAsync(path, ct);
            if (string.IsNullOrWhiteSpace(content)) return new T();
            return JsonSerializer.Deserialize<T>(content, options) ?? new T();
        }
        catch (Exception ex)
        {
            _logger.LogLoadTestFileError(ex, path);
            return new T();
        }
    }

    /// <inheritdoc/>
    public async Task SaveTestResourcesAsync(ApigeeWorkspace workspace, TestResources resources, CancellationToken ct = default)
    {
        var testDir = Path.Combine(workspace.RootPath, "test");
        Directory.CreateDirectory(testDir);

        // Malformed files are loaded as empty lists; overwriting them would silently destroy the user's data.
        await EnsureJsonIsReadableAsync<List<ApiProduct>>(Path.Combine(testDir, "products.json"), ct);
        await EnsureJsonIsReadableAsync<List<Developer>>(Path.Combine(testDir, "developers.json"), ct);
        await EnsureJsonIsReadableAsync<List<DeveloperApp>>(Path.Combine(testDir, "developerapps.json"), ct);

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        await File.WriteAllTextAsync(Path.Combine(testDir, "products.json"), JsonSerializer.Serialize(resources.Products, options), ct);
        await File.WriteAllTextAsync(Path.Combine(testDir, "developers.json"), JsonSerializer.Serialize(resources.Developers, options), ct);
        await File.WriteAllTextAsync(Path.Combine(testDir, "developerapps.json"), JsonSerializer.Serialize(resources.Apps, options), ct);
    }

    /// <inheritdoc/>
    public async Task<int> SaveAppCredentialsAsync(ApigeeWorkspace workspace, IReadOnlyList<DeveloperApp> liveApps, CancellationToken ct = default)
    {
        var path = Path.Combine(workspace.RootPath, "test", "developerapps.json");
        if (!File.Exists(path)) return 0;

        var content = await File.ReadAllTextAsync(path, ct);
        if (string.IsNullOrWhiteSpace(content) ||
            JsonNode.Parse(content, new JsonNodeOptions { PropertyNameCaseInsensitive = true }) is not JsonArray apps)
        {
            return 0;
        }

        var original = apps.DeepClone();
        var synced = 0;
        var names = apps.OfType<JsonObject>().Select(a => a["name"]?.ToString()).ToList();
        foreach (var app in apps.OfType<JsonObject>())
        {
            var name = app["name"]?.ToString();
            var status = DeveloperApp.Match(
                liveApps,
                app["appId"]?.ToString(),
                name,
                app["developerEmail"]?.ToString(),
                app["developerId"]?.ToString(),
                out var live,
                isNameShared: names.Count(n => string.Equals(n, name, StringComparison.Ordinal)) > 1);

            if (status == AppMatchStatus.Ambiguous)
            {
                _logger.LogAmbiguousAppMatch(name ?? string.Empty);
                continue;
            }

            if (status != AppMatchStatus.Matched || live?.Credentials is not [.., var latest]) continue;

            app["credentials"] = JsonSerializer.SerializeToNode(new[] { latest });
            if (live.AppId is not null)
                app["appId"] = live.AppId;
            synced++;
        }

        if (!JsonNode.DeepEquals(original, apps))
            await File.WriteAllTextAsync(path, apps.ToJsonString(IndentedJsonOptions), ct);

        return synced;
    }

    private static async Task EnsureJsonIsReadableAsync<T>(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return;

        var content = await File.ReadAllTextAsync(path, ct);
        if (string.IsNullOrWhiteSpace(content)) return;

        try
        {
            JsonSerializer.Deserialize<T>(content, CaseInsensitiveJsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"O arquivo '{Path.GetFileName(path)}' contém JSON inválido. Corrija-o antes de salvar os recursos de teste.", ex);
        }
    }

    /// <inheritdoc/>
    public async Task<string> BuildTestBundleZipAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var testDir = Path.Combine(workspace.RootPath, "test");
        EnsureTestDirectoryExists(testDir);

        var resources = await GetTestResourcesAsync(workspace, ct);
        var zipPath = GetTempZipPath(workspace.Name);

        await using var zipStream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await using var archive = new ZipArchive(zipStream, ZipArchiveMode.Create);
        var options = CreateJsonOptions();

        AddJsonEntry(archive, "products.json", resources.Products, options);
        AddJsonEntry(archive, "developers.json", resources.Developers, options);

        var cleanedApps = resources.Apps.Select(a => new
        {
            a.Name,
            a.DisplayName,
            a.DeveloperEmail,
            a.DeveloperId,
            a.ApiProducts,
            a.CallbackUrl,
            a.ExpiryType,
            a.Status,
        }).ToList();
        AddJsonEntry(archive, "developerapps.json", cleanedApps, options);

        return zipPath;
    }

    private static void EnsureTestDirectoryExists(string testDir)
    {
        if (Directory.Exists(testDir)) return;
        Directory.CreateDirectory(testDir);
        File.WriteAllText(Path.Combine(testDir, "products.json"), "[]");
        File.WriteAllText(Path.Combine(testDir, "developers.json"), "[]");
        File.WriteAllText(Path.Combine(testDir, "developerapps.json"), "[]");
    }

    private static string GetTempZipPath(string workspaceName)
    {
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        return Path.Combine(Path.GetTempPath(), $"{workspaceName}_testdata_{timestamp}_{Guid.NewGuid():N}.zip");
    }

    private static JsonSerializerOptions CreateJsonOptions() => new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static void AddJsonEntry<T>(ZipArchive archive, string entryName, T data, JsonSerializerOptions options)
    {
        var entry = archive.CreateEntry(entryName);
        using var stream = entry.Open();
        JsonSerializer.Serialize(stream, data, options);
        stream.Flush();
    }

    private void ScaffoldApiProxy(string apigeeRoot, string proxyName)
    {
        var baseDir = Path.Combine(apigeeRoot, "apiproxies", proxyName);
        foreach (var sub in ProxySubFolders)
            Directory.CreateDirectory(Path.Combine(baseDir, sub));

        var proxyEndpoint = new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement("ProxyEndpoint",
                new XAttribute("name", "default"),
                new XElement("Description", $"{proxyName} proxy endpoint"),
                new XElement("HTTPProxyConnection",
                    new XElement("BasePath", $"/{proxyName}"),
                    new XElement("VirtualHost", "default")),
                new XElement("RouteRule",
                    new XAttribute("name", "default"),
                    new XElement("TargetEndpoint", "default"))));

        SaveXmlIfMissing(proxyEndpoint, Path.Combine(baseDir, "apiproxy", "proxies", "default.xml"));

        var targetEndpoint = new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement("TargetEndpoint",
                new XAttribute("name", "default"),
                new XElement("Description", "Default target endpoint"),
                new XElement("HTTPTargetConnection",
                    new XElement("URL", _config["ApigeeTemplates:DefaultTargetUrl"] ?? "https://httpbin.org/anything"))));

        SaveXmlIfMissing(targetEndpoint, Path.Combine(baseDir, "apiproxy", "targets", "default.xml"));
    }

    private static void SaveXmlIfMissing(XDocument doc, string path)
    {
        if (File.Exists(path))
            return;

        using var writer = XmlWriter.Create(path, XmlSettings);
        doc.Save(writer);
    }

    private static WorkspaceItem BuildDirectory(DirectoryInfo directory, string path, string relativePath)
    {
        var name = Path.GetFileName(path);
        var itemType = name.ToLowerInvariant() switch
        {
            "apiproxies" => WorkspaceItemType.ApiProxy,
            "sharedflows" => WorkspaceItemType.SharedFlow,
            "environments" => WorkspaceItemType.Environment,
            _ => WorkspaceItemType.Directory,
        };

        // The listing already tells files from folders: no extra disk access per entry.
        var children = directory.EnumerateFileSystemInfos()
            .Where(entry => entry is FileInfo || !HiddenTreeFolders.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
            .OrderBy(entry => entry is FileInfo).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry =>
            {
                var childPath = Path.Combine(path, entry.Name);
                var childRelative = string.Equals(relativePath, ".", StringComparison.Ordinal) ? entry.Name : Path.Combine(relativePath, entry.Name);
                return entry is DirectoryInfo child
                    ? BuildDirectory(child, childPath, childRelative)
                    : new WorkspaceItem(entry.Name, childPath, childRelative, WorkspaceItemType.File, []);
            })
            .ToList();

        return new WorkspaceItem(name, path, relativePath, itemType, children);
    }
}
