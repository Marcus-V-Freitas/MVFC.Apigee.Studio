namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Tree with the saved HTTP requests, by collection and folder.
/// </summary>
public partial class CollectionsPanel : ComponentBase
{
    private sealed record Prompt(
        string Title,
        string? Message,
        string? Label,
        string Value,
        string ConfirmText,
        Func<string, Task> Confirm,
        IReadOnlyList<(string Value, string Text)>? Options = null);

    private sealed record PathPrompt(string Title, bool PickFile, string? InitialFolder, Func<string, Task> Confirm);

    private sealed record MenuItem(string Text, Func<Task> Run, bool Danger = false);

    private sealed record Menu(string Style, IReadOnlyList<MenuItem> Items);

    private readonly HashSet<string> _openCollections = new(StringComparer.Ordinal);
    private readonly HashSet<(string CollectionId, string Folder)> _closedFolders = [];
    private string _search = string.Empty;
    private string? _shownId;
    private Prompt? _prompt;
    private PathPrompt? _path;
    private bool _creating;
    private Menu? _menu;

    /// <summary>
    /// Saved collections.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<RequestGroup> Collections { get; set; } = [];

    /// <summary>
    /// Collection in use, suggested when a request is saved.
    /// </summary>
    [Parameter]
    public string? SelectedId { get; set; }

    /// <summary>
    /// Raised when another collection is opened.
    /// </summary>
    [Parameter]
    public EventCallback<string?> SelectedIdChanged { get; set; }

    /// <summary>
    /// Request open in the form.
    /// </summary>
    [Parameter]
    public string? ActiveRequestId { get; set; }

    /// <summary>
    /// Raised when a request is clicked.
    /// </summary>
    [Parameter]
    public EventCallback<SavedHttpRequest> OnOpen { get; set; }

    /// <summary>
    /// Raised to rename or move a request.
    /// </summary>
    [Parameter]
    public EventCallback<SavedHttpRequest> OnEdit { get; set; }

    /// <summary>
    /// Raised with a change to be saved.
    /// </summary>
    [Parameter]
    public EventCallback<Func<IHttpCollectionRepository, Task<IReadOnlyList<RequestGroup>>>> OnChange { get; set; }

    /// <summary>
    /// Raised to hide the panel.
    /// </summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    private bool IsSearching => !string.IsNullOrWhiteSpace(_search);

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // Only when the collection in use changes, so the user can collapse it afterwards.
        var id = SelectedId ?? (Collections.Count > 0 ? Collections[0].Id : null);
        if (id is null || string.Equals(id, _shownId, StringComparison.Ordinal))
            return;

        _shownId = id;
        _openCollections.Add(id);
    }

    private bool Matches(RequestGroup collection, SavedHttpRequest request)
    {
        if (!IsSearching)
            return true;

        var text = _search.Trim();
        return new[] { request.Name, request.Url, request.Method, request.Folder, collection.Name }
            .Any(value => value.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    private async Task ToggleCollection(string id)
    {
        if (_openCollections.Remove(id))
            return;

        _openCollections.Add(id);
        await SelectedIdChanged.InvokeAsync(id);
    }

    private void ToggleFolder(string collectionId, string folder)
    {
        if (!_closedFolders.Remove((collectionId, folder)))
            _closedFolders.Add((collectionId, folder));
    }

    private List<MenuItem> CollectionMenu(RequestGroup collection)
    {
        // The file chosen by the user is never deleted, only taken out of the list.
        var remove = collection.Location is null
            ? new MenuItem("Excluir", () => AskRemoval(
                "Excluir coleção?",
                $"\"{collection.Name}\" será excluída{WithRequests(collection.Requests.Count)}.",
                () => RemoveAsync(collection)), Danger: true)
            : new MenuItem("Remover da lista", () => RemoveAsync(collection), Danger: true);
        if (collection.Error is not null)
            return [remove];

        List<MenuItem> items =
        [
            NewFolderItem(collection, string.Empty, "Nova pasta"),
            new("Renomear", () => Ask("Renomear coleção", collection.Name, "Renomear", name => ChangeAsync(collection, c => c with { Name = name }))),
            new("Mudar local...", () => AskMove(collection)),
        ];
        if (collection.Location is not null)
            items.Add(new("Voltar ao local padrão", () => OnChange.InvokeAsync(repository => repository.MoveAsync(collection.Id, folder: null))));

        items.Add(remove);
        return items;
    }

    private IReadOnlyList<MenuItem> FolderMenu(RequestGroup collection, string folder) =>
    [
        NewFolderItem(collection, folder, "Nova subpasta"),
        new("Renomear", () => Ask("Renomear pasta", FolderPath.NameOf(folder), "Renomear", name => ChangeAsync(collection, c => c.RenameFolder(folder, name)))),
        new("Mover...", () => AskMoveFolder(collection, folder)),
        new("Excluir", () => AskRemoval(
            "Excluir pasta?",
            $"\"{FolderPath.NameOf(folder)}\" será excluída{WithRequests(collection.Requests.Count(r => FolderPath.IsInside(r.Folder, folder)))}.",
            () => ChangeAsync(collection, c => c.RemoveFolder(folder))), Danger: true),
    ];

    private MenuItem NewFolderItem(RequestGroup collection, string parent, string text) =>
        new(text, () => Ask(text, string.Empty, "Criar", async name =>
        {
            _openCollections.Add(collection.Id);
            _closedFolders.Remove((collection.Id, parent));
            await ChangeAsync(collection, c => c.AddFolder(parent, name));
        }));

    private Task AskMoveFolder(RequestGroup collection, string folder)
    {
        List<(string, string)> targets = [(string.Empty, "(raiz da coleção)")];
        targets.AddRange(collection.Folders
            .Where(f => !FolderPath.IsInside(f, folder))
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .Select(f => (f, FolderPath.Display(f))));
        _prompt = new($"Mover \"{FolderPath.NameOf(folder)}\"", null, "Para dentro de", FolderPath.ParentOf(folder), "Mover",
            parent => ChangeAsync(collection, c => c.MoveFolder(folder, parent)), targets);
        return Task.CompletedTask;
    }

    private Task AskMove(RequestGroup collection)
    {
        _path = new("Para onde mover a coleção?", PickFile: false, Path.GetDirectoryName(collection.Location),
            folder => OnChange.InvokeAsync(repository => repository.MoveAsync(collection.Id, folder)));
        return Task.CompletedTask;
    }

    private void AskOpen() =>
        _path = new("Abrir coleção existente", PickFile: true, null, file => OnChange.InvokeAsync(repository => repository.OpenAsync(file)));

    private async Task ConfirmPath(string path)
    {
        var confirm = _path?.Confirm;
        _path = null;
        if (confirm is not null)
            await confirm(path);
    }

    private async Task CreateCollection((string Name, string? Folder) choice)
    {
        _creating = false;
        var collection = RequestGroup.Create(choice.Name);
        await OnChange.InvokeAsync(repository => repository.AddAsync(collection, choice.Folder));
        await SelectedIdChanged.InvokeAsync(collection.Id);
    }

    private IReadOnlyList<MenuItem> RequestMenu(RequestGroup collection, SavedHttpRequest request) =>
    [
        new("Abrir", () => OnOpen.InvokeAsync(request)),
        new("Renomear ou mover", () => OnEdit.InvokeAsync(request)),
        new("Excluir", () => AskRemoval(
            "Excluir requisição?",
            $"\"{request.Name}\" será excluída da coleção.",
            () => ChangeAsync(collection, c => c.RemoveRequest(request.Id))), Danger: true),
    ];

    private static string WithRequests(int count) => count switch
    {
        0 => string.Empty,
        1 => " com a requisição que está nela",
        _ => $" com as {count.ToString(CultureInfo.InvariantCulture)} requisições que estão nela",
    };

    private Task Ask(string title, string value, string confirmText, Func<string, Task> confirm)
    {
        _prompt = new(title, null, "Nome", value, confirmText, confirm);
        return Task.CompletedTask;
    }

    private Task AskRemoval(string title, string message, Func<Task> confirm)
    {
        _prompt = new(title, message, null, string.Empty, "Excluir", _ => confirm());
        return Task.CompletedTask;
    }

    private Task ChangeAsync(RequestGroup collection, Func<RequestGroup, RequestGroup> change) =>
        OnChange.InvokeAsync(repository => repository.UpdateAsync(all => HttpCollectionEditor.Change(all, collection.Id, change)));

    private Task RemoveAsync(RequestGroup collection) =>
        OnChange.InvokeAsync(repository => repository.UpdateAsync(all => HttpCollectionEditor.Remove(all, collection.Id)));

    private async Task ConfirmPrompt(string value)
    {
        var confirm = _prompt?.Confirm;
        _prompt = null;
        if (confirm is not null)
            await confirm(value);
    }

    /// <summary>
    /// Opens the menu to the left of the pointer, kept inside the window, because the panel is on the right edge.
    /// </summary>
    private void OpenMenu(MouseEventArgs e, IReadOnlyList<MenuItem> items)
    {
        var height = (items.Count * 40) + 16;
        _menu = new(
            string.Create(CultureInfo.InvariantCulture, $"right: max(8px, calc(100vw - {e.ClientX}px)); top: min({e.ClientY}px, calc(100vh - {height}px));"),
            items);
    }

    private void CloseMenu() => _menu = null;

    private async Task RunMenu(MenuItem item)
    {
        CloseMenu();
        await item.Run();
    }
}
