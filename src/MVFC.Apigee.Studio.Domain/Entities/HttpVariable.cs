namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents a variable referenced as <c>{{NAME}}</c> in the HTTP Client.
/// </summary>
/// <param name="Name">Name, without the braces.</param>
/// <param name="Value">Value. Empty means not defined.</param>
/// <param name="IsHidden">The screen does not show the value.</param>
public sealed record HttpVariable(string Name, string Value, bool IsHidden = false)
{
    /// <summary>
    /// Encrypted text that could not be decrypted, kept until the user types another value.
    /// </summary>
    [JsonIgnore]
    public string? UnreadableValue { get; init; }

    /// <summary>
    /// There is a stored value, but it could not be decrypted.
    /// </summary>
    [JsonIgnore]
    public bool IsUnreadable => Value.Length == 0 && UnreadableValue is not null;
}
