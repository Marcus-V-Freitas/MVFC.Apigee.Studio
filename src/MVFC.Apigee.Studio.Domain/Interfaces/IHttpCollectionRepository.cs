namespace MVFC.Apigee.Studio.Domain.Interfaces;

/// <summary>
/// Stores the HTTP requests saved by the user. Every change returns the collections after it.
/// </summary>
public interface IHttpCollectionRepository
{
    /// <summary>
    /// Gets all the saved collections.
    /// </summary>
    Task<IReadOnlyList<RequestGroup>> GetAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Applies a change to what is currently stored, so tabs open at the same time do not overwrite each other.
    /// </summary>
    Task<IReadOnlyList<RequestGroup>> UpdateAsync(
        Func<IReadOnlyList<RequestGroup>, IReadOnlyList<RequestGroup>> change,
        CancellationToken ct = default);

    /// <summary>
    /// Adds a new collection, in a file of its own when a folder is given.
    /// </summary>
    Task<IReadOnlyList<RequestGroup>> AddAsync(RequestGroup collection, string? folder, CancellationToken ct = default);

    /// <summary>
    /// Moves a collection to a file in the given folder, or back to the default file when it is null.
    /// </summary>
    Task<IReadOnlyList<RequestGroup>> MoveAsync(string collectionId, string? folder, CancellationToken ct = default);

    /// <summary>
    /// Adds to the list a collection file that already exists, which stays where it is.
    /// </summary>
    Task<IReadOnlyList<RequestGroup>> OpenAsync(string filePath, CancellationToken ct = default);
}
