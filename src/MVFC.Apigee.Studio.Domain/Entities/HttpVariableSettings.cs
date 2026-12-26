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
    /// <returns>The value, or null when it is not defined.</returns>
    public string? Find(string name) =>
        ValueIn(Active?.Variables, name) ?? ValueIn(Globals, name);

    private static string? ValueIn(IReadOnlyList<HttpVariable>? variables, string name) =>
        variables?.FirstOrDefault(v => v.Value.Length > 0 && string.Equals(v.Name, name, StringComparison.Ordinal))?.Value;
}
