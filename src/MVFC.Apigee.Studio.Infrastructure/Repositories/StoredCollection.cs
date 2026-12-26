namespace MVFC.Apigee.Studio.Infrastructure.Repositories;

/// <summary>
/// Collection as written to disk. Anything may be missing in a file edited by hand.
/// </summary>
/// <param name="Id">Collection identifier.</param>
/// <param name="Name">Collection name.</param>
/// <param name="File">Where the content is, when the collection has a file of its own.</param>
/// <param name="Folders">Folder paths.</param>
/// <param name="Requests">Saved requests.</param>
internal sealed record StoredCollection(
    string? Id,
    string? Name,
    string? File,
    IReadOnlyList<string>? Folders,
    IReadOnlyList<SavedHttpRequest>? Requests);
