namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Dialog that chooses the name, collection and folder of an HTTP request.
/// </summary>
public partial class SaveRequestDialog : ComponentBase
{
    /// <summary>
    /// Option that creates a collection instead of choosing one.
    /// </summary>
    private const string NewOption = "::new::";

    private string _name = string.Empty;
    private string _collectionId = NewOption;
    private string _newCollection = string.Empty;
    private string _folder = string.Empty;
    private string? _newFolder;
    private ElementReference _focus;

    /// <summary>
    /// Existing collections.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<RequestGroup> Collections { get; set; } = [];

    /// <summary>
    /// Collection suggested to the user.
    /// </summary>
    [Parameter]
    public string? CollectionId { get; set; }

    /// <summary>
    /// Suggested name.
    /// </summary>
    [Parameter]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Suggested folder.
    /// </summary>
    [Parameter]
    public string Folder { get; set; } = string.Empty;

    /// <summary>
    /// Raised with the user's choice.
    /// </summary>
    [Parameter]
    public EventCallback<SaveRequestTarget> OnSave { get; set; }

    /// <summary>
    /// Raised when the user gives up.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private bool IsNewCollection => string.Equals(_collectionId, NewOption, StringComparison.Ordinal);

    private IReadOnlyList<string> GetFolders() =>
        [.. (Collections.FirstOrDefault(c => string.Equals(c.Id, _collectionId, StringComparison.Ordinal))?.Folders ?? []).Order(StringComparer.CurrentCultureIgnoreCase)];

    private bool CanSave =>
        !string.IsNullOrWhiteSpace(_name) &&
        (!IsNewCollection || !string.IsNullOrWhiteSpace(_newCollection)) &&
        _newFolder?.Contains('/', StringComparison.Ordinal) != true;

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        _name = Name;
        _collectionId = CollectionId ?? (Collections.Count > 0 ? Collections[0].Id : NewOption);
        _newCollection = Collections.Count == 0 ? "Minha coleção" : string.Empty;
        _folder = GetFolders().Contains(Folder, StringComparer.Ordinal) ? Folder : string.Empty;
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _focus.FocusAsync();
    }

    private void ChangeCollection(ChangeEventArgs e)
    {
        _collectionId = e.Value?.ToString() ?? NewOption;
        _folder = string.Empty;
    }

    private async Task Save()
    {
        if (CanSave)
            await OnSave.InvokeAsync(new SaveRequestTarget(
                _name.Trim(),
                IsNewCollection ? null : _collectionId,
                _newCollection.Trim(),
                string.IsNullOrWhiteSpace(_newFolder) ? _folder : FolderPath.Combine(_folder, _newFolder)));
    }

    private async Task HandleKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Escape", StringComparison.Ordinal))
            await OnCancel.InvokeAsync();
    }
}
