namespace MVFC.Apigee.Studio.Infrastructure.Repositories;

/// <summary>
/// Stores the variables in the data folder of the user, with encrypted values.
/// They are not in the workspaces because those may be shared through Git.
/// </summary>
public sealed class HttpVariableFileRepository(IConfiguration config, ISecretProtector protector) : IHttpVariableRepository
{
    internal const string PathKey = "HttpClient:VariablesFile";

    private static readonly SemaphoreSlim FileLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private string FilePath => config[PathKey] is { Length: > 0 } configured
        ? Path.GetFullPath(configured)
        : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
            "MVFC.Apigee.Studio",
            "http-variables.json");

    /// <inheritdoc/>
    public Task<HttpVariableSettings> GetAsync(CancellationToken ct = default) => RunAsync(change: null, ct);

    /// <inheritdoc/>
    public Task<HttpVariableSettings> UpdateAsync(Func<HttpVariableSettings, HttpVariableSettings> change, CancellationToken ct = default) =>
        RunAsync(change, ct);

    private async Task<HttpVariableSettings> RunAsync(Func<HttpVariableSettings, HttpVariableSettings>? change, CancellationToken ct)
    {
        await FileLock.WaitAsync(ct);
        try
        {
            var file = FilePath;
            var settings = await LoadAsync(file, ct);
            if (change is null)
                return settings;

            settings = change(settings);
            await SaveAsync(file, settings, ct);
            return settings;
        }
        finally
        {
            FileLock.Release();
        }
    }

    private async Task<HttpVariableSettings> LoadAsync(string file, CancellationToken ct)
    {
        if (!File.Exists(file))
            return HttpVariableSettings.Empty;

        try
        {
            var stored = JsonSerializer.Deserialize<HttpVariableSettings>(await File.ReadAllTextAsync(file, ct), JsonOptions) ?? HttpVariableSettings.Empty;
            return Convert(stored, value => protector.Unprotect(value) ?? string.Empty);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"O arquivo de variáveis está inválido e não foi alterado: {file}", ex);
        }
    }

    private async Task SaveAsync(string file, HttpVariableSettings settings, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporaryFile = file + ".tmp";
        await File.WriteAllTextAsync(temporaryFile, JsonSerializer.Serialize(Convert(settings, protector.Protect), JsonOptions), ct);
        File.Move(temporaryFile, file, overwrite: true);
    }

    private static HttpVariableSettings Convert(HttpVariableSettings settings, Func<string, string> convert)
    {
        return new HttpVariableSettings(
            ConvertAll(settings.Globals),
            [.. (settings.Environments ?? []).Select(e => e with { Variables = ConvertAll(e.Variables) })],
            settings.ActiveId);

        IReadOnlyList<HttpVariable> ConvertAll(IReadOnlyList<HttpVariable>? variables) =>
            [.. (variables ?? []).Select(v => v with { Value = string.IsNullOrEmpty(v.Value) ? string.Empty : convert(v.Value) })];
    }
}
