namespace MVFC.Apigee.Studio.Domain.Services;

/// <summary>
/// Paths of the folders inside a collection, such as <c>Orders/Queries</c>. An empty path is the collection itself.
/// They are not paths on disk, so the separator is the same on every operating system.
/// </summary>
public static class FolderPath
{
    private const char Separator = '/';

    /// <summary>
    /// Gets the folder that contains the given one.
    /// </summary>
    public static string ParentOf(string path) =>
        path.LastIndexOf(Separator) is var index and >= 0 ? path[..index] : string.Empty;

    /// <summary>
    /// Gets the name of the folder, without the ones that contain it.
    /// </summary>
    public static string NameOf(string path) => path[(path.LastIndexOf(Separator) + 1)..];

    /// <summary>
    /// Joins a folder and the name of a folder inside it.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if the name is empty or has a separator.</exception>
    public static string Combine(string parent, string name)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new InvalidOperationException("Informe o nome da pasta.");
        if (name.Contains(Separator, StringComparison.Ordinal))
            throw new InvalidOperationException("O nome da pasta não pode conter '/'.");

        return parent.Length == 0 ? name : parent + Separator + name;
    }

    /// <summary>
    /// Checks if a folder is the given one or is anywhere inside it.
    /// </summary>
    public static bool IsInside(string path, string ancestor) =>
        ancestor.Length == 0 ||
        string.Equals(path, ancestor, StringComparison.Ordinal) ||
        path.StartsWith(ancestor + Separator, StringComparison.Ordinal);

    /// <summary>
    /// Gets the folder preceded by all the ones that contain it. Nothing for an empty path.
    /// </summary>
    public static IEnumerable<string> WithAncestors(string path)
    {
        for (var end = path.IndexOf(Separator, StringComparison.Ordinal); end >= 0; end = path.IndexOf(Separator, end + 1))
            yield return path[..end];

        if (path.Length > 0)
            yield return path;
    }

    /// <summary>
    /// Removes blanks and empty names from a path written by hand.
    /// </summary>
    public static string Normalize(string? path) =>
        string.Join(Separator, (path ?? string.Empty).Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// Formats a path for reading.
    /// </summary>
    public static string Display(string path) => path.Replace("/", " / ", StringComparison.Ordinal);
}
