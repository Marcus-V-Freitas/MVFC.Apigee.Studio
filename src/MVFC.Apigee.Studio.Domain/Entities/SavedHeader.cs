namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents a header of a saved HTTP request.
/// </summary>
public sealed record SavedHeader(string Key, string Value);
