namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents an HTTP request saved in a collection.
/// </summary>
/// <param name="Id">Stable identifier, kept when the request is renamed or moved.</param>
/// <param name="Name">Name shown in the collection.</param>
/// <param name="Folder">Folder of the collection, or empty when the request is outside any folder.</param>
/// <param name="Method">HTTP method.</param>
/// <param name="Url">Request address.</param>
/// <param name="Headers">Request headers.</param>
/// <param name="Body">Request body.</param>
public sealed record SavedHttpRequest(
    string Id,
    string Name,
    string Folder,
    string Method,
    string Url,
    IReadOnlyList<SavedHeader> Headers,
    string Body)
{
    /// <summary>
    /// Checks if both requests send the same thing, whatever their name and folder.
    /// </summary>
    public bool HasSameContent(SavedHttpRequest other) =>
        string.Equals(Method, other.Method, StringComparison.Ordinal) &&
        string.Equals(Url, other.Url, StringComparison.Ordinal) &&
        string.Equals(Body, other.Body, StringComparison.Ordinal) &&
        Headers.SequenceEqual(other.Headers);
}
