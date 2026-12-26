namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Blazor component wrapper for the Monaco code editor, providing integration with JavaScript interop for editing, formatting, and diagnostics.
/// Supports setting and retrieving content, tracking dirty state, formatting, and setting markers.
/// </summary>
public partial class MonacoEditor : ComponentBase, IAsyncDisposable
{
    /// <summary>
    /// Indicates whether the editor has been created in the DOM.
    /// </summary>
    private bool _editorCreated;
    private DotNetObjectReference<MonacoEditor>? _dotNetRef;

    /// <summary>
    /// The HTML element ID for the Monaco editor instance.
    /// </summary>
    [Parameter]
    public string Id { get; set; } = "monaco-editor";

    /// <summary>
    /// The CSS class applied to the editor container.
    /// </summary>
    [Parameter]
    public string CssClass { get; set; } = "monaco-container";

    /// <summary>
    /// The initial content to load into the editor.
    /// </summary>
    [Parameter]
    public string InitialContent { get; set; } = string.Empty;

    /// <summary>
    /// The file path associated with the editor content (used for language detection, etc).
    /// </summary>
    [Parameter]
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// Event callback triggered when the user requests to save the file (e.g., via keyboard shortcut).
    /// </summary>
    [Parameter]
    public EventCallback OnSave { get; set; }

    /// <summary>
    /// Event callback triggered (debounced) when the editor content changes, with the file being edited and its new text.
    /// </summary>
    [Parameter]
    public EventCallback<(string FilePath, string Content)> OnContentChanged { get; set; }

    /// <summary>
    /// JavaScript runtime for invoking Monaco editor interop methods.
    /// </summary>
    [Inject]
    public required IJSRuntime JS { get; set; }

    /// <summary>
    /// Initializes the Monaco editor instance after the component is rendered.
    /// </summary>
    /// <param name="firstRender">Indicates if this is the first render.</param>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender || !_editorCreated)
        {
            _editorCreated = true;
            _dotNetRef ??= DotNetObjectReference.Create(this);
            try
            {
                await JS.InvokeVoidAsync("monacoInterop.create", Id, InitialContent, FilePath, _dotNetRef);
            }
            catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
            {
                // Ignore JS interop failures when circuit is disconnected or cancelled.
            }
        }
    }

    /// <summary>
    /// Invoked from JavaScript (debounced) when the editor content changes.
    /// </summary>
    [JSInvokable]
    public async Task HandleContentChanged(string content)
    {
        if (OnContentChanged.HasDelegate)
        {
            await OnContentChanged.InvokeAsync((FilePath, content));
        }
    }

    /// <summary>
    /// Invoked from JavaScript when the user presses Ctrl+S inside the editor.
    /// </summary>
    [JSInvokable]
    public Task HandleSaveRequested() => OnSave.InvokeAsync();

    /// <summary>
    /// Sets the editor content and file path, and clears the dirty state.
    /// </summary>
    /// <param name="content">The content to set in the editor.</param>
    /// <param name="filePath">The file path associated with the content.</param>
    public async Task SetValue(string content, string filePath)
    {
        try
        {
            await JS.InvokeVoidAsync("monacoInterop.setValue", Id, content, filePath);
            await JS.InvokeVoidAsync("monacoInterop.clearDirty", Id);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    /// <summary>
    /// Gets the current content from the editor.
    /// </summary>
    /// <returns>The editor content, or null when the editor is not available (e.g., still loading).</returns>
    public async Task<string?> GetValue()
    {
        try
        {
            return await JS.InvokeAsync<string?>("monacoInterop.getValue", Id);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Determines if the editor content has unsaved changes.
    /// </summary>
    /// <returns>True if the editor is dirty; otherwise, false.</returns>
    public async Task<bool> IsDirty()
    {
        try
        {
            return await JS.InvokeAsync<bool>("monacoInterop.isDirty", Id);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Clears the dirty state of the editor (marks as not having unsaved changes).
    /// </summary>
    public async Task ClearDirty()
    {
        try
        {
            await JS.InvokeVoidAsync("monacoInterop.clearDirty", Id);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    /// <summary>
    /// Formats the current document in the editor.
    /// </summary>
    public async Task FormatDocument()
    {
        try
        {
            await JS.InvokeVoidAsync("monacoInterop.formatDocument", Id);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    /// <summary>
    /// Sets diagnostic markers (e.g., lint errors) in the editor.
    /// </summary>
    /// <param name="markers">A collection of marker objects to display.</param>
    public async Task SetMarkers(IEnumerable<object> markers)
    {
        try
        {
            await JS.InvokeVoidAsync("monacoInterop.setMarkers", Id, markers);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    /// <summary>
    /// Clears all diagnostic markers from the editor.
    /// </summary>
    public async Task ClearMarkers()
    {
        try
        {
            await JS.InvokeVoidAsync("monacoInterop.clearMarkers", Id);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    /// <summary>
    /// Disposes the Monaco editor instance and releases resources.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        try
        {
            await JS.InvokeVoidAsync("monacoInterop.dispose", Id);
        }
        catch
        {
            // Ignore errors during disposal (e.g., if JS runtime is already gone)
        }
        finally
        {
            _dotNetRef?.Dispose();
            _dotNetRef = null;
        }
    }
}
