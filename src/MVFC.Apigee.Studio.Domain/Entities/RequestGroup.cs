using MVFC.Apigee.Studio.Domain.Services;

namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents a collection of saved HTTP requests, organized in folders of any depth.
/// </summary>
/// <param name="Id">Stable identifier.</param>
/// <param name="Name">Collection name.</param>
/// <param name="Folders">Path of every folder, as described in <see cref="FolderPath"/>.</param>
/// <param name="Requests">Requests of all the folders.</param>
public sealed record RequestGroup(
    string Id,
    string Name,
    IReadOnlyList<string> Folders,
    IReadOnlyList<SavedHttpRequest> Requests)
{
    /// <summary>
    /// File chosen by the user for this collection, or null when it is in the default one.
    /// </summary>
    public string? Location { get; init; }

    /// <summary>
    /// Why the file of the collection could not be read. The collection cannot be changed meanwhile.
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// Creates an empty collection.
    /// </summary>
    public static RequestGroup Create(string name) =>
        new(Guid.NewGuid().ToString("N"), name.Trim(), [], []);

    /// <summary>
    /// Adds the request, or replaces the one with the same ID. Its folder is created when missing.
    /// </summary>
    public RequestGroup SaveRequest(SavedHttpRequest request)
    {
        var exists = HasRequest(request.Id);
        return this with
        {
            Folders = [.. Folders.Union(FolderPath.WithAncestors(request.Folder), StringComparer.Ordinal)],
            Requests = exists ? [.. Requests.Select(r => IsSame(r.Id, request.Id) ? request : r)] : [.. Requests, request],
        };
    }

    /// <summary>
    /// Removes a request.
    /// </summary>
    public RequestGroup RemoveRequest(string requestId) =>
        HasRequest(requestId) ? this with { Requests = [.. Requests.Where(r => !IsSame(r.Id, requestId))] } : this;

    /// <summary>
    /// Adds an empty folder inside another one, or at the root when <paramref name="parent"/> is empty.
    /// </summary>
    public RequestGroup AddFolder(string parent, string name)
    {
        var path = FolderPath.Combine(parent, name);
        EnsureNew(path);
        return this with { Folders = [.. Folders.Union(FolderPath.WithAncestors(path), StringComparer.Ordinal)] };
    }

    /// <summary>
    /// Renames a folder, keeping everything in it.
    /// </summary>
    public RequestGroup RenameFolder(string path, string newName) =>
        ChangePath(path, FolderPath.Combine(FolderPath.ParentOf(path), newName));

    /// <summary>
    /// Moves a folder, with everything in it, to another one or to the root.
    /// </summary>
    public RequestGroup MoveFolder(string path, string newParent)
    {
        if (FolderPath.IsInside(newParent, path))
            throw new InvalidOperationException("Uma pasta não pode ser movida para dentro dela mesma.");

        return ChangePath(path, FolderPath.Combine(newParent, FolderPath.NameOf(path)));
    }

    /// <summary>
    /// Removes a folder with its subfolders and requests.
    /// </summary>
    public RequestGroup RemoveFolder(string path) =>
        this with
        {
            Folders = [.. Folders.Where(f => !FolderPath.IsInside(f, path))],
            Requests = [.. Requests.Where(r => !FolderPath.IsInside(r.Folder, path))],
        };

    private RequestGroup ChangePath(string oldPath, string newPath)
    {
        if (IsSame(oldPath, newPath))
            return this;

        EnsureNew(newPath);
        return this with
        {
            Folders = [.. Folders.Select(Change)],
            Requests = [.. Requests.Select(r => r with { Folder = Change(r.Folder) })],
        };

        string Change(string path) => FolderPath.IsInside(path, oldPath) ? newPath + path[oldPath.Length..] : path;
    }

    private void EnsureNew(string path)
    {
        if (Folders.Contains(path, StringComparer.Ordinal))
            throw new InvalidOperationException($"Já existe uma pasta chamada '{FolderPath.NameOf(path)}' neste local.");
    }

    private bool HasRequest(string id) => Requests.Any(r => IsSame(r.Id, id));

    private static bool IsSame(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);
}
