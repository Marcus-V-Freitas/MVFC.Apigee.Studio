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
            return Convert(stored, Decrypt);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"O arquivo de variáveis está inválido e não foi alterado: {file}", ex);
        }
    }

    private Task SaveAsync(string file, HttpVariableSettings settings, CancellationToken ct) =>
        HttpCollectionFileRepository.WriteAsync(file, JsonSerializer.Serialize(Convert(settings, Encrypt), JsonOptions), ct);

    private HttpVariable Decrypt(HttpVariable variable)
    {
        if (string.IsNullOrEmpty(variable.Value))
            return variable with { Value = string.Empty };

        return protector.Unprotect(variable.Value) is { } value
            ? variable with { Value = value }
            : variable with { Value = string.Empty, UnreadableValue = variable.Value };
    }

    private HttpVariable Encrypt(HttpVariable variable)
    {
        if (variable.IsUnreadable)
            return variable with { Value = variable.UnreadableValue! };

        return variable.Value.Length == 0 ? variable : variable with { Value = protector.Protect(variable.Value) };
    }

    private static HttpVariableSettings Convert(HttpVariableSettings settings, Func<HttpVariable, HttpVariable> convert)
    {
        return new HttpVariableSettings(
            ConvertAll(settings.Globals),
            [.. (settings.Environments ?? []).Select(e => e with { Variables = ConvertAll(e.Variables) })],
            settings.ActiveId);

        IReadOnlyList<HttpVariable> ConvertAll(IReadOnlyList<HttpVariable>? variables) =>
            [.. (variables ?? []).Select(convert)];
    }
}
