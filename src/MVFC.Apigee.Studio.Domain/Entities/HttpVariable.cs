namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents a variable referenced as <c>{{NAME}}</c> in the HTTP Client.
/// </summary>
/// <param name="Name">Name, without the braces.</param>
/// <param name="Value">Value. Empty means not defined.</param>
/// <param name="IsHidden">The screen does not show the value.</param>
public sealed record HttpVariable(string Name, string Value, bool IsHidden = false);
