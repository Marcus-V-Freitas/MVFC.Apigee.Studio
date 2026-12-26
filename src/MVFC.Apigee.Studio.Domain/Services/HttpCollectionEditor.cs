namespace MVFC.Apigee.Studio.Domain.Services;

/// <summary>
/// Changes applied to the list of HTTP collections.
/// </summary>
public static class HttpCollectionEditor
{
    /// <summary>
    /// Applies a change to a single collection.
    /// </summary>
    public static IReadOnlyList<RequestGroup> Change(
        IReadOnlyList<RequestGroup> collections,
        string collectionId,
        Func<RequestGroup, RequestGroup> change)
    {
        EnsureExists(collections, collectionId);
        return [.. collections.Select(c => IsSame(c.Id, collectionId) ? change(c) : c)];
    }

    /// <summary>
    /// Removes a collection and everything in it.
    /// </summary>
    public static IReadOnlyList<RequestGroup> Remove(IReadOnlyList<RequestGroup> collections, string collectionId) =>
        [.. collections.Where(c => !IsSame(c.Id, collectionId))];

    /// <summary>
    /// Saves the request in the collection, taking it out of the one it was in before.
    /// </summary>
    public static IReadOnlyList<RequestGroup> SaveRequest(
        IReadOnlyList<RequestGroup> collections,
        string collectionId,
        SavedHttpRequest request)
    {
        EnsureExists(collections, collectionId);
        return [.. collections.Select(c => IsSame(c.Id, collectionId) ? c.SaveRequest(request) : c.RemoveRequest(request.Id))];
    }

    private static void EnsureExists(IReadOnlyList<RequestGroup> collections, string collectionId)
    {
        if (!collections.Any(c => IsSame(c.Id, collectionId)))
            throw new InvalidOperationException("A coleção não existe mais.");
    }

    private static bool IsSame(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);
}
