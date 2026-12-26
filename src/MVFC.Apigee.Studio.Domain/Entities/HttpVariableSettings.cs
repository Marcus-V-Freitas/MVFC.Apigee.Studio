namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents the variables of the HTTP Client.
/// </summary>
/// <param name="Globals">Variables available in any environment.</param>
/// <param name="Environments">Environments created by the user.</param>
/// <param name="ActiveId">Environment in use, or null for none.</param>
public sealed record HttpVariableSettings(
    IReadOnlyList<HttpVariable> Globals,
    IReadOnlyList<HttpEnvironment> Environments,
    string? ActiveId)
{
    /// <summary>
    /// Settings of who has not defined any variable.
    /// </summary>
    public static HttpVariableSettings Empty { get; } = new([], [], null);

    /// <summary>
    /// Environment in use, or null for none.
    /// </summary>
    [JsonIgnore]
    public HttpEnvironment? Active => Environments.FirstOrDefault(e => string.Equals(e.Id, ActiveId, StringComparison.Ordinal));

    /// <summary>
    /// Gets a value from the environment in use or, when it is not there, from the global variables.
    /// </summary>
    /// <returns>The value, or null when it is not defined or could not be decrypted.</returns>
    public string? Find(string name) =>
        FindVariable(name) is { IsUnreadable: false } variable ? variable.Value : null;

    /// <summary>
    /// Checks if the value to be used could not be decrypted. Another value must not take its place unnoticed.
    /// </summary>
    public bool IsUnreadable(string name) => FindVariable(name) is { IsUnreadable: true };

    /// <summary>
    /// Names of the variables whose values could not be decrypted, in any environment.
    /// </summary>
    [JsonIgnore]
    public IEnumerable<string> UnreadableNames =>
        Globals.Concat(Environments.SelectMany(e => e.Variables)).Where(v => v.IsUnreadable).Select(v => v.Name).Distinct(StringComparer.Ordinal);

    private HttpVariable? FindVariable(string name) =>
        (Active?.Variables ?? []).Concat(Globals).FirstOrDefault(v => (v.Value.Length > 0 || v.IsUnreadable) && string.Equals(v.Name, name, StringComparison.Ordinal));
}
