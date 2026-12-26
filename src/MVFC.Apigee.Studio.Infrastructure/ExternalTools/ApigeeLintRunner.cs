namespace MVFC.Apigee.Studio.Infrastructure.ExternalTools;

/// <summary>
/// Implementation of <see cref="IApigeeLintRunner"/> that executes the apigeelint CLI.
/// </summary>
public sealed class ApigeeLintRunner : IApigeeLintRunner
{
    /// <summary>
    /// ERROR_FILE_NOT_FOUND on Windows and ENOENT on the other systems.
    /// </summary>
    private const int FileNotFoundCode = 2;

    /// <summary>
    /// Uses at most a quarter of the processors, so the application stays responsive during the analysis.
    /// </summary>
    private static readonly int MaxParallelRuns = Math.Clamp(Environment.ProcessorCount / 4, 1, 4);

    /// <summary>
    /// Runs the apigeelint tool on the specified workspace.
    /// </summary>
    /// <param name="workspace">The Apigee workspace.</param>
    /// <param name="filterFilePath">Optional path to filter results for a specific file.</param>
    /// <returns>A list of linting results.</returns>
    public async Task<IList<ApigeeLintResult>> RunLintAsync(ApigeeWorkspace workspace, string? filterFilePath = null, CancellationToken ct = default)
    {
        IReadOnlyList<ApigeeLintResult>[] perBundle = [];
        ApigeeLintResult? failure = null;
        try
        {
            var targetDirs = new List<string>();
            if (!string.IsNullOrEmpty(filterFilePath))
            {
                var fullPath = Path.IsPathRooted(filterFilePath) ? filterFilePath : Path.Combine(workspace.RootPath, filterFilePath);
                if (Directory.Exists(fullPath))
                    targetDirs.Add(fullPath);
                else if (FindOwningBundle(fullPath) is { } bundleDir)
                    targetDirs.Add(bundleDir);
            }

            if (targetDirs.Count == 0)
            {
                targetDirs.AddRange(ResolveProxyDirectories(workspace.RootPath).Distinct(StringComparer.OrdinalIgnoreCase));
            }

            // Each bundle is an independent Node.js process of about one second.
            perBundle = new IReadOnlyList<ApigeeLintResult>[targetDirs.Count];
            await Parallel.ForAsync(0, targetDirs.Count, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelRuns, CancellationToken = ct },
                async (index, token) => perBundle[index] = await LintBundleAsync(workspace.RootPath, targetDirs[index], token));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            failure = ToFailure(ex);
        }

        // Same order as the bundles on disk, whichever finished first.
        var results = perBundle.Where(r => r is not null).SelectMany(r => r).ToList();
        if (failure is not null)
            results.Add(failure);

        return FilterResults(results, filterFilePath);
    }

    /// <summary>
    /// Runs apigeelint for a single bundle.
    /// </summary>
    private static async Task<IReadOnlyList<ApigeeLintResult>> LintBundleAsync(string rootPath, string bundleDir, CancellationToken ct)
    {
        var currentDir = bundleDir;

        // apigeelint works best when pointed at the directory CONTAINING apiproxy or sharedflowbundle
        if (Path.GetFileName(currentDir).Equals("apiproxy", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(currentDir).Equals("sharedflowbundle", StringComparison.OrdinalIgnoreCase))
        {
            currentDir = Path.GetDirectoryName(currentDir);
        }

        if (currentDir == null || !Directory.Exists(currentDir))
            return [];

        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(CreateProcessStartInfo(rootPath, currentDir));
        if (process == null)
            return [];

        var (output, error, timedOut) = await ReadProcessOutputAsync(process, ct);
        if (HandleProcessExit(output, error, timedOut) is { } runError)
            return [runError];

        return TryParseLintResults(output)
            ?? [new ApigeeLintResult("CLI", [new ApigeeLintMessage(1, 1, "apigeelint retornou uma saída inválida.", 2)], ApigeeLintStatus.ExecutionFailed)];
    }

    /// <summary>
    /// Resolves all proxy and shared flow directories by searching for standard Apigee bundle structures.
    /// </summary>
    private static IEnumerable<string> ResolveProxyDirectories(string rootPath)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5 };
        var bundles = Directory.EnumerateDirectories(rootPath, "apiproxy", options)
            .Concat(Directory.EnumerateDirectories(rootPath, "sharedflowbundle", options));

        foreach (var bundle in bundles)
        {
            var parent = Path.GetDirectoryName(bundle);
            if (parent != null)
                yield return parent;
        }
    }

    /// <summary>
    /// Walks up from a file to the 'apiproxy' or 'sharedflowbundle' folder that contains it.
    /// </summary>
    internal static string? FindOwningBundle(string filePath)
    {
        for (var dir = Path.GetDirectoryName(filePath); !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals("apiproxy", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("sharedflowbundle", StringComparison.OrdinalIgnoreCase))
                return dir;
        }

        return null;
    }

    /// <summary>
    /// Without a shell in between, as on Linux and macOS, a missing tool fails when the process starts.
    /// </summary>
    internal static ApigeeLintResult ToFailure(Exception ex) =>
        ex is System.ComponentModel.Win32Exception { NativeErrorCode: FileNotFoundCode }
            ? NotInstalled()
            : new ApigeeLintResult("CLI", [new ApigeeLintMessage(1, 1, $"Unexpected error running apigeelint: {ex.Message}", 2)], ApigeeLintStatus.ExecutionFailed);

    private static ApigeeLintResult NotInstalled() =>
        new("CLI", [new ApigeeLintMessage(1, 1, "apigeelint não está instalado. Instale usando 'npm install -g apigeelint'.", 2)], ApigeeLintStatus.ToolUnavailable);

    /// <summary>
    /// Handles the process exit state and checks for common errors.
    /// </summary>
    private static ApigeeLintResult? HandleProcessExit(string output, string error, bool timedOut)
    {
        if (timedOut)
            return new ApigeeLintResult("CLI", [new ApigeeLintMessage(1, 1, "apigeelint timed out.", 2)], ApigeeLintStatus.ExecutionFailed);

        if (string.IsNullOrWhiteSpace(output) && !string.IsNullOrWhiteSpace(error))
        {
            var cleanError = CleanOutput(error);
            if (string.IsNullOrWhiteSpace(cleanError))
                return null;

            if (cleanError.Contains("apigeelint", StringComparison.OrdinalIgnoreCase) &&
                (cleanError.Contains("not recognized", StringComparison.OrdinalIgnoreCase) ||
                 cleanError.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                 cleanError.Contains("reconhecido como um comando", StringComparison.OrdinalIgnoreCase)))
                return NotInstalled();

            return new ApigeeLintResult("CLI", [new ApigeeLintMessage(1, 1, $"apigeelint error: {cleanError}", 2)], ApigeeLintStatus.ExecutionFailed);
        }
        return null;
    }

    /// <summary>
    /// Filters the results based on the target file path.
    /// </summary>
    internal static IList<ApigeeLintResult> FilterResults(IList<ApigeeLintResult> results, string? filterFilePath)
    {
        if (string.IsNullOrEmpty(filterFilePath))
            return results;

        // Compare the path inside the bundle: "proxies/default.xml" and "targets/default.xml" share the same file name.
        var target = PathInsideBundle(filterFilePath);
        return [.. results
            .Where(r => string.Equals(PathInsideBundle(r.FilePath), target, StringComparison.OrdinalIgnoreCase)),];
    }

    private static string PathInsideBundle(string path)
    {
        var bundle = FindOwningBundle(path);
        return bundle is null
            ? Path.GetFileName(path)
            : Path.GetRelativePath(bundle, path).Replace('\\', '/');
    }

    /// <summary>
    /// Creates the process start information for executing apigeelint.
    /// </summary>
    private static ProcessStartInfo CreateProcessStartInfo(string rootPath, string proxyDir)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "apigeelint",
            Arguments = OperatingSystem.IsWindows()
                ? $"/c chcp 65001 > nul && apigeelint -s \"{proxyDir}\" -f json"
                : $"-s \"{proxyDir}\" -f json",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = rootPath,
        };

        if (OperatingSystem.IsWindows())
        {
            startInfo.Environment["PATH"] = ToolInstallerService.RefreshWindowsPath();
        }

        return startInfo;
    }

    /// <summary>
    /// Reads the output and error streams from the process asynchronously with a timeout.
    /// </summary>
    private static async Task<(string output, string error, bool timedOut)> ReadProcessOutputAsync(Process process, CancellationToken ct)
    {
        // A cancelled token ends the wait below, which is the path that kills the process.
        var outputTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var timeoutTask = Task.Delay(TimeSpan.FromSeconds(10), ct);
        var completedTask = await Task.WhenAny(Task.WhenAll(outputTask, errorTask), timeoutTask);

        if (completedTask == timeoutTask)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* Ignore errors during process termination */ }
            ct.ThrowIfCancellationRequested();
            return (string.Empty, string.Empty, true);
        }

        return (await outputTask, await errorTask, false);
    }

    /// <summary>
    /// Attempts to parse the JSON output from apigeelint into structured results.
    /// </summary>
    private static List<ApigeeLintResult>? TryParseLintResults(string output)
    {
        var results = new List<ApigeeLintResult>();
        try
        {
            var parsedResults = JsonSerializer.Deserialize<JsonElement>(output);
            if (parsedResults.ValueKind != JsonValueKind.Array)
                return results;

            foreach (var fileResult in parsedResults.EnumerateArray())
            {
                var filePath = fileResult.GetProperty("filePath").GetString() ?? "";
                var messagesElement = fileResult.GetProperty("messages");

                var messages = new List<ApigeeLintMessage>();
                if (messagesElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var msg in messagesElement.EnumerateArray())
                    {
                        messages.Add(new ApigeeLintMessage(
                            ExtractLine(msg),
                            ExtractColumn(msg),
                            ExtractMessage(msg),
                            ExtractSeverity(msg)
                        ));
                    }
                }

                results.Add(new ApigeeLintResult(filePath, messages));
            }
            return results;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Extracts the line number from a JSON message element.
    /// </summary>
    private static int ExtractLine(JsonElement msg)
    {
        if (msg.TryGetProperty("line", out var l))
        {
            if (l.ValueKind == JsonValueKind.Number)
                return l.GetInt32();

            if (int.TryParse(l.GetString(), CultureInfo.InvariantCulture, out var li))
                return li;
        }
        return 1;
    }

    /// <summary>
    /// Extracts the column number from a JSON message element.
    /// </summary>
    private static int ExtractColumn(JsonElement msg)
    {
        if (msg.TryGetProperty("column", out var c))
        {
            if (c.ValueKind == JsonValueKind.Number)
                return c.GetInt32();

            if (int.TryParse(c.GetString(), CultureInfo.InvariantCulture, out var ci))
                return ci;
        }
        return 1;
    }

    /// <summary>
    /// Extracts the message text from a JSON message element.
    /// </summary>
    private static string ExtractMessage(JsonElement msg) =>
        msg.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";

    /// <summary>
    /// Extracts the severity level from a JSON message element.
    /// </summary>
    private static int ExtractSeverity(JsonElement msg)
    {
        if (msg.TryGetProperty("severity", out var s) && s.ValueKind == JsonValueKind.Number)
        {
            return s.GetInt32();
        }
        return 2;
    }

    /// <summary>
    /// Cleans the terminal output by removing noise and trimming whitespace.
    /// </summary>
    private static string CleanOutput(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        // Remove noise from chcp and trim
        return input.Replace("Página de código ativa: 65001", "", StringComparison.OrdinalIgnoreCase)
                    .Replace("Active code page: 65001", "", StringComparison.OrdinalIgnoreCase)
                    .Trim();
    }
}
