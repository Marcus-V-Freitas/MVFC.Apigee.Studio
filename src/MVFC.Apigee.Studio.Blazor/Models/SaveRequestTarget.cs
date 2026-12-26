namespace MVFC.Apigee.Studio.Blazor.Models;

/// <summary>
/// Where the user chose to save an HTTP request.
/// </summary>
/// <param name="Name">Request name.</param>
/// <param name="CollectionId">Existing collection, or null to create <paramref name="NewCollection"/>.</param>
/// <param name="NewCollection">Name of the collection to create.</param>
/// <param name="Folder">Folder, or empty for none.</param>
public sealed record SaveRequestTarget(string Name, string? CollectionId, string NewCollection, string Folder);
