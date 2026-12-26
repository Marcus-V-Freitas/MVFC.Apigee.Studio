namespace MVFC.Apigee.Studio.Blazor.Models;

/// <summary>
/// Variable being edited in the variables dialog.
/// </summary>
internal sealed class VariableDraft
{
    /// <summary>
    /// Variable name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Variable value.
    /// </summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// The value is not shown on the screen.
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// Encrypted text that could not be decrypted, used while no other value is typed.
    /// </summary>
    public string? UnreadableValue { get; init; }
}
