namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Dialog that asks for the name of a collection and where to keep it.
/// </summary>
public partial class NewCollectionDialog : ComponentBase
{
    private string _name = string.Empty;
    private string? _folder;
    private bool _choosing;
    private ElementReference _focus;

    /// <summary>
    /// File system browser.
    /// </summary>
    [Inject]
    public required IFolderBrowser Browser { get; set; }

    /// <summary>
    /// Raised with the name and the folder, which is null for the default place.
    /// </summary>
    [Parameter]
    public EventCallback<(string Name, string? Folder)> OnCreate { get; set; }

    /// <summary>
    /// Raised when the user gives up.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _focus.FocusAsync();
    }

    private void Choose(string folder)
    {
        _folder = folder;
        _choosing = false;
    }

    private async Task Create()
    {
        if (!string.IsNullOrWhiteSpace(_name))
            await OnCreate.InvokeAsync((_name.Trim(), _folder));
    }

    private async Task HandleKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Escape", StringComparison.Ordinal))
            await OnCancel.InvokeAsync();
    }
}
