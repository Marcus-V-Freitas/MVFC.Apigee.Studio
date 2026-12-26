namespace MVFC.Apigee.Studio.Domain.Interfaces;

/// <summary>
/// Browses the folders of the machine where the Studio runs.
/// </summary>
public interface IFolderBrowser
{
    /// <summary>
    /// Folder that holds the workspaces.
    /// </summary>
    string WorkspacesFolder { get; }

    /// <summary>
    /// Folder of the current user.
    /// </summary>
    string HomeFolder { get; }

    /// <summary>
    /// Turns what the user typed into a full path. <c>~</c> is the folder of the user.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if it is not a full path on this operating system.</exception>
    string Resolve(string path);

    /// <summary>
    /// Lists the content of a folder. An empty path lists the drives on Windows and the root on the other systems.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if the folder does not exist or cannot be opened.</exception>
    FolderListing List(string path);
}
