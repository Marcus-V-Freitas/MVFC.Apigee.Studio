namespace MVFC.Apigee.Studio.Blazor.Components.Pages;

/// <summary>
/// Saved requests of the API client page: opening, saving and organizing them in collections.
/// </summary>
public partial class ApiClient
{
    private static readonly SavedHeader[] DefaultHeaders = [new("Accept", "application/json")];

    private IReadOnlyList<RequestGroup> _collections = [];
    private string? _collectionId;

    /// <summary>
    /// Saved request open in the form, or null when it was never saved.
    /// </summary>
    private SavedHttpRequest? _loaded;

    /// <summary>
    /// Form content when it was opened, to detect unsaved changes.
    /// </summary>
    private SavedHttpRequest _baseline = new(string.Empty, string.Empty, string.Empty, "GET", string.Empty, DefaultHeaders, string.Empty);

    /// <summary>
    /// Request waiting for a name and folder, and whether its content came from the form.
    /// </summary>
    private SavedHttpRequest? _saving;
    private string? _savingCollectionId;
    private bool _savingForm;

    /// <summary>
    /// What to do once the user agrees to lose the unsaved changes.
    /// </summary>
    private Action? _afterDiscard;

    /// <summary>
    /// The panel is a column on wide screens, shown by default, and a drawer on the others, closed by default.
    /// </summary>
    private bool _panelHidden;
    private bool _drawerOpen;

    /// <summary>
    /// Tabs open in the request and in the response.
    /// </summary>
    private bool _showBody;
    private bool _showResponseHeaders;

    /// <summary>
    /// Changes when another request is sent or opened, so a late response is not shown for the wrong one.
    /// </summary>
    private int _requestVersion;

    private string DefaultUrl =>
        Config["EmulatorRuntime:BaseUrl"] ?? new UriBuilder(Uri.UriSchemeHttp, "localhost", 8998, "/").ToString();

    private bool IsDirty => !Current().HasSameContent(_baseline);

    private SavedHttpRequest Current() =>
        new(_loaded?.Id ?? string.Empty,
            _loaded?.Name ?? string.Empty,
            _loaded?.Folder ?? string.Empty,
            _method,
            _url,
            [.. _headers.Where(h => !string.IsNullOrWhiteSpace(h.Key)).Select(h => new SavedHeader(h.Key, h.Value))],
            _body);

    /// <summary>
    /// Collection and folder of the open request.
    /// </summary>
    private string? LoadedPath
    {
        get
        {
            var collection = _loaded is null ? null : _collections.FirstOrDefault(c => c.Requests.Any(r => string.Equals(r.Id, _loaded.Id, StringComparison.Ordinal)));
            return collection is null || _loaded!.Folder.Length == 0 ? collection?.Name : $"{collection.Name} / {FolderPath.Display(_loaded.Folder)}";
        }
    }

    private void ShowPanel()
    {
        _panelHidden = false;
        _drawerOpen = true;
    }

    private void HidePanel()
    {
        _panelHidden = true;
        _drawerOpen = false;
    }

    private void OpenRequest(SavedHttpRequest request)
    {
        _drawerOpen = false;
        if (!string.Equals(request.Id, _loaded?.Id, StringComparison.Ordinal))
            DiscardAndRun(() => ShowRequest(request, request));
    }

    private void NewRequest() =>
        DiscardAndRun(() => ShowRequest(BlankRequest(), loaded: null));

    private SavedHttpRequest BlankRequest() =>
        new(string.Empty, string.Empty, string.Empty, "GET", DefaultUrl, DefaultHeaders, string.Empty);

    private void DiscardAndRun(Action action)
    {
        if (IsDirty)
            _afterDiscard = action;
        else
            action();
    }

    private void ConfirmDiscard()
    {
        _afterDiscard?.Invoke();
        _afterDiscard = null;
    }

    private void ShowRequest(SavedHttpRequest request, SavedHttpRequest? loaded)
    {
        _requestVersion++;
        _isLoading = false;
        _responseState = null;
        _responseBody = string.Empty;

        _loaded = loaded;
        _method = request.Method;
        _url = request.Url;
        _body = request.Body;
        _headers.Clear();
        _headers.AddRange(request.Headers.Select(h => new HeaderEntry { Key = h.Key, Value = h.Value }));
        _baseline = Current();
        _showBody = IsBodyMethod(_method) && !string.IsNullOrWhiteSpace(_body);
        _showResponseHeaders = false;
    }

    private async Task SaveRequest()
    {
        if (_loaded is null || CollectionOf(_loaded.Id) is not { } collectionId)
        {
            SaveAs();
            return;
        }

        await SaveAsync(collectionId, newCollection: null, Current(), fromForm: true);
    }

    private void SaveAs() =>
        AskWhereToSave(
            Current() with { Id = Guid.NewGuid().ToString("N"), Name = _loaded is null ? SuggestName() : _loaded.Name + " (cópia)" },
            (_loaded is null ? null : CollectionOf(_loaded.Id)) ?? _collectionId,
            fromForm: true);

    private void EditRequest(SavedHttpRequest request) =>
        AskWhereToSave(request, CollectionOf(request.Id), fromForm: false);

    private void AskWhereToSave(SavedHttpRequest request, string? collectionId, bool fromForm)
    {
        _saving = request;
        _savingCollectionId = _collections.Any(c => c.Error is null && string.Equals(c.Id, collectionId, StringComparison.Ordinal)) ? collectionId : null;
        _savingForm = fromForm;
    }

    private async Task ConfirmSave(SaveRequestTarget target)
    {
        if (_saving is not { } request)
            return;

        _saving = null;
        var newCollection = target.CollectionId is null ? RequestGroup.Create(target.NewCollection) : null;
        await SaveAsync(
            target.CollectionId ?? newCollection!.Id,
            newCollection,
            request with { Name = target.Name, Folder = target.Folder },
            _savingForm);
    }

    private async Task SaveAsync(string collectionId, RequestGroup? newCollection, SavedHttpRequest request, bool fromForm)
    {
        var saved = await UpdateCollectionsAsync(repository => repository.UpdateAsync(all =>
            HttpCollectionEditor.SaveRequest(newCollection is null ? all : [.. all, newCollection], collectionId, request)));
        if (!saved)
            return;

        _collectionId = collectionId;
        if (fromForm)
        {
            _loaded = request;
            _baseline = request;
        }

        Toast.ShowSuccess($"Requisição '{request.Name}' salva.");
    }

    private async Task<bool> UpdateCollectionsAsync(Func<IHttpCollectionRepository, Task<IReadOnlyList<RequestGroup>>> change)
    {
        try
        {
            ShowCollections(await change(CollectionRepository));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Toast.ShowError("Não foi possível concluir: " + ex.Message);
            return false;
        }
    }

    private void ShowCollections(IReadOnlyList<RequestGroup> collections)
    {
        _collections = collections;
        if (_loaded is null)
            return;

        // Follows a rename or move. A request that was deleted stays in the form as a new one, not saved.
        _loaded = collections.SelectMany(c => c.Requests).FirstOrDefault(r => string.Equals(r.Id, _loaded.Id, StringComparison.Ordinal));
        if (_loaded is null)
            _baseline = BlankRequest();
    }

    private string? CollectionOf(string requestId) =>
        _collections.FirstOrDefault(c => c.Requests.Any(r => string.Equals(r.Id, requestId, StringComparison.Ordinal)))?.Id;

    private string SuggestName() =>
        Uri.TryCreate(_url, UriKind.Absolute, out var uri) ? $"{_method} {uri.AbsolutePath}" : _method;
}
