namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents the content of a folder of the machine where the Studio runs.
/// </summary>
/// <param name="Path">Full path, or empty for the list of drives on Windows.</param>
/// <param name="Parent">Folder above, or null when there is none.</param>
/// <param name="Folders">Full paths of the folders.</param>
/// <param name="Files">Full paths of the JSON files.</param>
public sealed record FolderListing(string Path, string? Parent, IReadOnlyList<string> Folders, IReadOnlyList<string> Files);
