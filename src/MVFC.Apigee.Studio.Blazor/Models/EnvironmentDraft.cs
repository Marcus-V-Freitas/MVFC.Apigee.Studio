namespace MVFC.Apigee.Studio.Blazor.Models;

/// <summary>
/// Environment being edited in the variables dialog.
/// </summary>
internal sealed class EnvironmentDraft
{
    /// <summary>
    /// Environment identifier, or null for the global variables.
    /// </summary>
    public string? Id { get; init; }

    /// <summary>
    /// Environment name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Variables of the environment.
    /// </summary>
    public List<VariableDraft> Variables { get; init; } = [];
}
