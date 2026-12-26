namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Dialog that chooses a folder or a JSON file of the machine where the Studio runs.
/// </summary>
public partial class PathDialog : ComponentBase
{
    private FolderListing? _listing;
    private string _path = string.Empty;
    private string? _error;
    private ElementReference _focus;

    /// <summary>
    /// File system browser.
    /// </summary>
    [Inject]
    public required IFolderBrowser Browser { get; set; }

    /// <summary>
    /// Dialog title.
    /// </summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Chooses a file instead of a folder.
    /// </summary>
    [Parameter]
    public bool PickFile { get; set; }

    /// <summary>
    /// Folder shown first. The one of the workspaces when it is null.
    /// </summary>
    [Parameter]
    public string? InitialFolder { get; set; }

    /// <summary>
    /// Raised with the full path.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnConfirm { get; set; }

    /// <summary>
    /// Raised when the user gives up.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        Open(InitialFolder ?? Browser.WorkspacesFolder);
        if (_listing is null)
            Open(Browser.HomeFolder);
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _focus.FocusAsync();
    }

    private void Open(string path)
    {
        try
        {
            _listing = Browser.List(path);
            _path = _listing.Path;
            _error = null;
        }
        catch (InvalidOperationException ex)
        {
            _error = ex.Message;
        }
    }

    private async Task Go()
    {
        if (PickFile && _path.Trim().EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            await Confirm();
        else
            Open(_path);
    }

    private async Task Confirm()
    {
        try
        {
            _error = null;
            await OnConfirm.InvokeAsync(Browser.Resolve(_path));
        }
        catch (InvalidOperationException ex)
        {
            _error = ex.Message;
        }
    }

    private static string NameOf(string path) =>
        Path.GetFileName(path) is { Length: > 0 } name ? name : path;

    private async Task HandleKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Escape", StringComparison.Ordinal))
            await OnCancel.InvokeAsync();
    }
}
