namespace MVFC.Apigee.Studio.Infrastructure.Services;

/// <summary>
/// Service responsible for checking and installing external tools like apigeelint.
/// </summary>
public sealed class ToolInstallerService : IToolInstallerService
{
    /// <summary>
    /// Checks if a tool is installed and available in the system's PATH.
    /// </summary>
    /// <param name="toolCommand">The command to check (e.g., 'apigeelint').</param>
    /// <returns>True if the tool is found, false otherwise.</returns>
    public async Task<bool> IsToolInstalledAsync(string toolCommand)
    {
        try
        {
            var refreshedPath = OperatingSystem.IsWindows() ? RefreshWindowsPath() : null;
            var fileName = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
            var arguments = OperatingSystem.IsWindows() ? $"/c where {toolCommand}" : $"-c \"command -v {toolCommand}\"";

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            if (refreshedPath is not null)
            {
                startInfo.Environment["PATH"] = refreshedPath;
            }

            using var process = Process.Start(startInfo);

            if (process == null)
                return false;

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to install a tool using npm.
    /// </summary>
    /// <param name="toolName">The name of the tool to install.</param>
    /// <param name="onOutput">Action to handle output lines from the installation process.</param>
    /// <returns>True if the installation was successful, false otherwise.</returns>
    public async Task<bool> InstallToolAsync(string toolName, Action<string>? onOutput = null)
    {
        var fileName = OperatingSystem.IsWindows() ? "cmd.exe" : "npm";
        var arguments = OperatingSystem.IsWindows() ? $"/c chcp 65001 > nul && npm install -g {toolName}" : $"install -g {toolName}";

        return await RunProcessAsync(
            fileName,
            arguments,
            $"Iniciando instalação de {toolName} via npm...",
            onOutput);
    }

    /// <inheritdoc/>
    public async Task<bool> InstallNodeAsync(Action<string>? onOutput = null)
    {
        if (OperatingSystem.IsWindows())
        {
            var hasWinget = await IsToolInstalledAsync("winget");
            if (!hasWinget)
            {
                onOutput?.Invoke("winget não encontrado. Baixe e instale o Node.js LTS em https://nodejs.org/");
                return false;
            }

            return await RunProcessAsync(
                "cmd.exe",
                "/c chcp 65001 > nul && winget install --id OpenJS.NodeJS.LTS -e --accept-package-agreements --accept-source-agreements",
                "Iniciando instalação do Node.js LTS (inclui npm) via winget...",
                onOutput);
        }

        if (OperatingSystem.IsMacOS())
        {
            return await RunProcessAsync(
                "brew",
                "install node",
                "Iniciando instalação do Node.js (inclui npm) via Homebrew...",
                onOutput);
        }

        onOutput?.Invoke("Instalação automática não suportada neste sistema. Execute: sudo apt install -y nodejs npm");
        return false;
    }

    private static async Task<bool> RunProcessAsync(string fileName, string arguments, string startMessage, Action<string>? onOutput)
    {
        try
        {
            onOutput?.Invoke(startMessage);

            var refreshedPath = OperatingSystem.IsWindows() ? RefreshWindowsPath() : null;
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            if (refreshedPath is not null)
            {
                startInfo.Environment["PATH"] = refreshedPath;
            }

            using var process = Process.Start(startInfo);

            if (process == null)
                return false;

            process.OutputDataReceived += (_, e) => { if (e.Data != null) onOutput?.Invoke(CleanOutput(e.Data)); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) onOutput?.Invoke(CleanOutput(e.Data)); };

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            onOutput?.Invoke($"Erro fatal na instalação: {ex.Message}");
            return false;
        }
    }

    internal static string RefreshWindowsPath()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<string>();

        void AddRange(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return;

            entries.AddRange(rawPath
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(seen.Add));
        }

        AddRange(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
        AddRange(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
        AddRange(Environment.GetEnvironmentVariable("PATH"));

        var nodeDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs");
        if (Directory.Exists(nodeDir) && seen.Add(nodeDir))
            entries.Add(nodeDir);

        var npmGlobalDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm");
        if (Directory.Exists(npmGlobalDir) && seen.Add(npmGlobalDir))
            entries.Add(npmGlobalDir);

        var merged = string.Join(Path.PathSeparator, entries);
        Environment.SetEnvironmentVariable("PATH", merged);
        return merged;
    }

    /// <summary>
    /// Cleans the terminal output by removing noise and trimming whitespace.
    /// </summary>
    private static string CleanOutput(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        // Remove noise like active code page message if it leaks
        if (input.Contains("65001", StringComparison.Ordinal) || input.Contains("Página de código", StringComparison.Ordinal))
            return string.Empty;

        return input.Trim();
    }
}
