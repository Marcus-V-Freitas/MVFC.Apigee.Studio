namespace MVFC.Apigee.Studio.Infrastructure.Repositories;

/// <summary>
/// Validates user-supplied names that become a single file or folder name on disk.
/// </summary>
internal static class FileNameGuard
{
    /// <summary>
    /// Throws when <paramref name="name"/> is empty, navigates to another folder or has characters not allowed in file names.
    /// </summary>
    /// <param name="name">The name to validate.</param>
    /// <param name="paramName">The parameter name reported in the exception.</param>
    /// <exception cref="ArgumentException">Thrown if the name cannot be used as a file or folder name.</exception>
    public static void EnsureValid(string name, string paramName)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException($"Nome inválido: '{name}'.", paramName);
    }
}
