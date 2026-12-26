namespace MVFC.Apigee.Studio.Blazor.Components.Pages;

using System.Text.RegularExpressions;

/// <summary>
/// Blazor page component for browsing and editing files in an Apigee workspace.
/// Provides a file tree, Monaco editor integration, context menu actions, and quick add features for files and folders.
/// </summary>
public partial class WorkspaceDetail : ComponentBase, IAsyncDisposable
{
    /// <summary>
    /// The HTML element ID for the Monaco editor container.
    /// </summary>
    private const string EditorId = "monaco-editor-container";

    /// <summary>
    /// The currently loaded workspace.
    /// </summary>
    private ApigeeWorkspace? _workspace;

    /// <summary>
    /// The root of the workspace file tree.
    /// </summary>
    private WorkspaceItem? _tree;

    /// <summary>
    /// The current search query for filtering the file tree.
    /// </summary>
    private string _searchQuery = string.Empty;

    // UI State
    /// <summary>
    /// Indicates if the context menu is visible.
    /// </summary>
    private bool _showContextMenu;

    /// <summary>
    /// X coordinate for the context menu position.
    /// </summary>
    private double _contextMenuX;

    /// <summary>
    /// Y coordinate for the context menu position.
    /// </summary>
    private double _contextMenuY;

    /// <summary>
    /// The workspace item associated with the context menu.
    /// </summary>
    private WorkspaceItem? _contextMenuItem;

    /// <summary>
    /// Indicates if a file is currently being saved.
    /// </summary>
    private bool _saving;

    /// <summary>
    /// Indicates if the new item dialog is visible.
    /// </summary>
    private bool _showNewItem;

    /// <summary>
    /// Indicates if the new item to be created is a directory.
    /// </summary>
    private bool _newItemIsDir;

    /// <summary>
    /// The name for the new file or directory.
    /// </summary>
    private string _newItemName = string.Empty;

    /// <summary>
    /// The error message for new item creation.
    /// </summary>
    private string _newItemError = string.Empty;

    /// <summary>
    /// The directory context for creating a new item.
    /// </summary>
    private WorkspaceItem? _targetDirContext;

    /// <summary>
    /// Reference to the input element for the new item dialog.
    /// </summary>
    private ElementReference _newItemInput;

    // Rename state
    private bool _showRename;
    private string _renameNewName = string.Empty;
    private ElementReference _renameInput;

    // Quick Add drawer state
    /// <summary>
    /// Indicates if the quick add drawer is open.
    /// </summary>
    private bool _quickAddOpen;

    /// <summary>
    /// The path of the directory selected in the new item modal dropdown.
    /// </summary>
    private string? _selectedNewItemPath;

    /// <summary>
    /// The path for the quick add operation.
    /// </summary>
    private string _quickAddPath = string.Empty;

    /// <summary>
    /// The category for the quick add operation.
    /// </summary>
    private string _quickAddCategory = string.Empty;

    /// <summary>
    /// Incremented whenever files change on disk through the Studio, so panels reload only when needed.
    /// </summary>
    private int _contentVersion;

    /// <summary>
    /// Cancels the external linter when a newer save replaces it or the page is closed.
    /// </summary>
    private readonly LatestRun _lintRun = new();

    /// <summary>
    /// Requests focus for the dialog input on the next render only.
    /// </summary>
    private bool _focusDialogInput;

    /// <summary>
    /// Reference to the Monaco editor instance.
    /// </summary>
    private MonacoEditor? _editor;

    /// <summary>
    /// The name of the workspace to load (from route parameter).
    /// </summary>
    [Parameter]
    public string WorkspaceName { get; set; } = string.Empty;

    /// <summary>
    /// Repository for workspace and file operations.
    /// </summary>
    [Inject]
    public required IWorkspaceRepository WorkspaceRepo { get; set; }

    /// <summary>
    /// Service for displaying toast notifications.
    /// </summary>
    [Inject]
    public required ToastService Toast { get; set; }

    /// <summary>
    /// JavaScript runtime for interop calls.
    /// </summary>
    [Inject]
    public required IJSRuntime JS { get; set; }

    /// <summary>
    /// Service for managing editor tab state.
    /// </summary>
    [Inject]
    public required EditorStateService EditorState { get; set; }

    /// <summary>
    /// Service for managing session state across navigations.
    /// </summary>
    [Inject]
    public required SessionStateService SessionState { get; set; }

    /// <summary>
    /// Validator for Apigee policy XML files.
    /// </summary>
    [Inject]
    public required IPolicyValidator PolicyValidator { get; set; }

    /// <summary>
    /// Reader for Apigee flow structures.
    /// </summary>
    [Inject]
    public required IBundleFlowReader FlowReader { get; set; }

    /// <summary>
    /// Runner for apigeelint CLI.
    /// </summary>
    [Inject]
    public required IApigeeLintRunner LintRunner { get; set; }

    /// <summary>
    /// Use case for renaming policies.
    /// </summary>
    [Inject]
    public required RenamePolicyUseCase RenamePolicyUseCase { get; set; }

    /// <summary>
    /// Navigation manager, used to leave the page when the workspace itself is removed.
    /// </summary>
    [Inject]
    public required NavigationManager Nav { get; set; }

    /// <summary>
    /// The current endpoint structure for the Flow Navigator.
    /// </summary>
    private EndpointStructure? _currentEndpointStructure;

    /// <summary>
    /// Gets the placeholder text for the new item input based on type.
    /// </summary>
    private string NewItemPlaceholder => _newItemIsDir ? "folder-name" : "file.xml";

    /// <summary>
    /// Loads the workspace and file tree on initialization and resets editor state.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        _workspace = WorkspaceRepo.ListAll().FirstOrDefault(w => string.Equals(w.Name, WorkspaceName, StringComparison.OrdinalIgnoreCase));

        if (_workspace is not null)
            _tree = await WorkspaceRepo.LoadTreeAsync(_workspace);

        var wsKey = $"workspace:{WorkspaceName}";
        SessionState.Set("global:lastWorkspace", WorkspaceName);


        if (SessionState.Has($"{wsKey}:tabs"))
        {
            var tabs = SessionState.Get<List<EditorTab>>($"{wsKey}:tabs") ?? [];
            var activeTab = SessionState.Get<string>($"{wsKey}:activeTab");
            _searchQuery = SessionState.Get<string>($"{wsKey}:search") ?? string.Empty;
            EditorState.RestoreTabs(tabs, activeTab);
            if (EditorState.ActiveTab is not null)
                RefreshFlowNavigator(EditorState.ActiveTab.FullPath);
        }
        else
        {
            EditorState.Reset();
        }

        EditorState.OnTabsChanged += HandleTabsChanged;
        EditorState.OnTabContentSynced += HandleTabContentSynced;
    }

    private async Task RefreshTree()
    {
        if (_workspace is not null)
        {
            _tree = await WorkspaceRepo.LoadTreeAsync(_workspace);
            _contentVersion++;
        }
    }

    /// <summary>
    /// Shows the credentials a deploy wrote to the workspace, keeping unsaved edits.
    /// </summary>
    private async Task HandleDeployed()
    {
        if (_workspace is null) return;

        var path = Path.Combine(_workspace.RootPath, "test", "developerapps.json");
        var isOpenAndClean = EditorState.OpenTabs.Any(t => !t.IsDirty && string.Equals(t.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (isOpenAndClean && File.Exists(path))
            EditorState.SyncTabContent(path, await WorkspaceRepo.ReadFileAsync(path));

        await RefreshTree();
    }

    // Switching tabs recreates the editor (its @key is the file path), so only a render is needed here.
    private void HandleTabsChanged() => _ = InvokeAsync(StateHasChanged);

    /// <summary>
    /// Pushes content changed outside the editor (e.g., test resources panel) into the visible editor.
    /// </summary>
    private void HandleTabContentSynced(EditorTab tab)
    {
        _ = InvokeAsync(async () =>
        {
            if (EditorState.ActiveTab == tab && _editor is not null)
                await _editor.SetValue(tab.Content, tab.FullPath);
        });
    }

    /// <summary>
    /// Copies the editor text and dirty flag into the active tab before it is switched, closed or persisted.
    /// </summary>
    private async Task CaptureActiveTabAsync()
    {
        if (EditorState.ActiveTab is not { } tab || _editor is not { } editor)
            return;

        var content = await editor.GetValue();
        var isDirty = await editor.IsDirty();
        EditorStateService.CaptureTabContent(tab, content, isDirty);
    }

    /// <summary>
    /// Keeps the active tab up to date while the user types and refreshes the validation markers.
    /// </summary>
    private async Task HandleEditorContentChanged((string FilePath, string Content) change)
    {
        // A callback sent just before a tab switch belongs to the previous file.
        if (EditorState.ActiveTab is not { } tab ||
            !string.Equals(tab.FullPath, change.FilePath, StringComparison.OrdinalIgnoreCase))
            return;

        var content = change.Content;

        // The callback is debounced: a save or sync may already have handled this exact text.
        if (!string.Equals(tab.Content, content, StringComparison.Ordinal))
            EditorStateService.CaptureTabContent(tab, content, isDirty: true);

        await ValidateXmlContentAsync(content);
    }

    /// <summary>
    /// Executes actions after the component has rendered.
    /// If the new item modal is open, automatically focuses the input field for better user experience.
    /// </summary>
    /// <param name="firstRender">Indicates whether this is the first render of the component.</param>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusDialogInput || (!_showNewItem && !_showRename))
            return;

        // Focus once per dialog: repeating it on every render would steal focus from the other fields.
        _focusDialogInput = false;
        try
        {
            await (_showNewItem ? _newItemInput : _renameInput).FocusAsync();
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException or InvalidOperationException)
        {
            // The dialog may have been closed before the focus request reached the browser.
        }
    }

    /// <summary>
    /// Detects the language for the Monaco editor based on the active tab's file extension.
    /// </summary>
    /// <returns>The language name as a string.</returns>
    private string DetectLanguage()
    {
        if (EditorState.ActiveTab is null)
            return "";

        var ext = Path.GetExtension(EditorState.ActiveTab.FullPath).TrimStart('.').ToLower(CultureInfo.InvariantCulture);
        return ext switch
        {
            "xml" => "XML",
            "json" => "JSON",
            "js" => "JavaScript",
            "yaml" or "yml" => "YAML",
            "md" => "Markdown",
            "css" => "CSS",
            "html" => "HTML",
            _ => ext.ToUpperInvariant(),
        };
    }

    /// <summary>
    /// Switches to the specified editor tab, saving the current tab's content if necessary.
    /// </summary>
    /// <param name="tab">The tab to switch to.</param>
    private async Task SwitchTab(EditorTab tab)
    {
        if (EditorState.ActiveTab == tab) return;

        await CaptureActiveTabAsync();
        EditorState.SwitchToTab(tab);
        RefreshFlowNavigator(tab.FullPath);
    }

    /// <summary>
    /// Closes the specified editor tab, prompting to discard unsaved changes if necessary.
    /// </summary>
    /// <param name="tab">The tab to close.</param>
    private async Task CloseTab(EditorTab tab)
    {
        if (EditorState.ActiveTab == tab)
            await CaptureActiveTabAsync();

        if (tab.IsDirty)
        {
            var discard = await ConfirmAsync($"A aba '{tab.FileName}' tem alterações não salvas. Descartar?");
            if (!discard) return;
        }

        EditorState.CloseTab(tab);
        RefreshNavigatorForActiveTab();
    }

    /// <summary>
    /// Closes all tabs except the specified one, prompting for unsaved changes if needed.
    /// </summary>
    private async Task CloseOtherTabs(EditorTab keep)
    {
        await CaptureActiveTabAsync();

        var toClose = EditorState.OpenTabs.Where(t => t != keep).ToList();
        var dirtyTabs = toClose.Where(t => t.IsDirty).ToList();
        if (dirtyTabs.Count != 0)
        {
            var discard = await ConfirmAsync($"Existem {dirtyTabs.Count} aba(s) com alterações não salvas. Descartar?");
            if (!discard) return;
        }

        EditorState.CloseOtherTabs(keep);
        RefreshNavigatorForActiveTab();
    }

    /// <summary>
    /// Closes all tabs, prompting for unsaved changes if needed.
    /// </summary>
    private async Task CloseAllTabs()
    {
        await CaptureActiveTabAsync();

        var dirtyTabs = EditorState.OpenTabs.Where(t => t.IsDirty).ToList();
        if (dirtyTabs.Count != 0)
        {
            var discard = await ConfirmAsync($"Existem {dirtyTabs.Count} aba(s) com alterações não salvas. Descartar?");
            if (!discard) return;
        }

        EditorState.CloseAllTabs();
        _currentEndpointStructure = null;
    }

    /// <summary>
    /// Loads a file into a new editor tab, or switches to the tab if already open.
    /// </summary>
    /// <param name="path">The file path to load.</param>
    private async Task LoadFile(string path)
    {
        var existing = EditorState.OpenTabs.FirstOrDefault(t => string.Equals(t.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            await SwitchTab(existing);
            return;
        }

        await CaptureActiveTabAsync();

        string content;
        try
        {
            content = await WorkspaceRepo.ReadFileAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast.ShowError("Erro ao abrir o arquivo: " + ex.Message);
            return;
        }

        EditorState.OpenTab(path, content);

        // Populate Flow Navigator if it's an endpoint

        RefreshFlowNavigator(path);
    }

    private void RefreshFlowNavigator(string path)
    {
        _currentEndpointStructure = null;
        if (_workspace == null || !path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            return;

        var normalizedPath = path.Replace("\\", "/");
        var isProxy = normalizedPath.Contains("/apiproxy/proxies/", StringComparison.OrdinalIgnoreCase);
        var isTarget = normalizedPath.Contains("/apiproxy/targets/", StringComparison.OrdinalIgnoreCase);
        var isSharedFlow = normalizedPath.Contains("/sharedflowbundle/sharedflows/", StringComparison.OrdinalIgnoreCase);

        if (isProxy || isTarget || isSharedFlow)
        {
            _currentEndpointStructure = FlowReader.ReadEndpointStructure(path);
        }
    }

    private void RefreshNavigatorForActiveTab()
    {
        if (EditorState.ActiveTab is not null)
            RefreshFlowNavigator(EditorState.ActiveTab.FullPath);
        else
            _currentEndpointStructure = null;
    }

    private async Task HandleStepClick(string policyName)
    {
        if (_workspace == null) return;

        // Different proxies may have policies with the same name: prefer the bundle being edited.
        var policyFile = FindPolicyInActiveBundle(policyName)
            ?? Directory.EnumerateFiles(_workspace.RootPath, $"{policyName}.xml", SearchOption.AllDirectories)
            .FirstOrDefault(p => {
                var normalized = p.Replace("\\", "/");
                return normalized.Contains("/apiproxy/policies/", StringComparison.OrdinalIgnoreCase) ||
                       normalized.Contains("/sharedflowbundle/policies/", StringComparison.OrdinalIgnoreCase);
            });

        if (policyFile != null)
        {
            await LoadFile(policyFile);
        }
        else
        {
            Toast.ShowError($"Não foi possível encontrar o arquivo da política '{policyName}'.");
        }
    }

    /// <summary>
    /// Looks for a policy next to the endpoint open in the editor (bundle/proxies/x.xml → bundle/policies).
    /// </summary>
    private string? FindPolicyInActiveBundle(string policyName)
    {
        var bundleDir = Path.GetDirectoryName(Path.GetDirectoryName(EditorState.ActiveTab?.FullPath));
        if (bundleDir is null)
            return null;

        var candidate = Path.Combine(bundleDir, "policies", $"{policyName}.xml");
        return File.Exists(candidate) ? candidate : null;
    }

    /// <summary>
    /// Saves the currently active file in the editor and runs lint checks if applicable.
    /// </summary>
    private async Task SaveFile()
    {
        if (EditorState.ActiveTab is not { } tab || _saving || _editor is not { } editor)
            return;

        _saving = true;
        string? content;

        try
        {
            content = await editor.GetValue();
            if (content is null)
            {
                Toast.ShowWarning("O editor ainda está carregando. Tente salvar novamente.");
                return;
            }

            await ValidateXmlContentAsync(content);

            // 2. Persist to disk
            await WorkspaceRepo.SaveFileAsync(tab.FullPath, content);

            // Text typed while the file was being written is still unsaved.
            var current = EditorState.ActiveTab == tab ? await editor.GetValue() : tab.Content;
            tab.Content = current ?? content;
            tab.IsDirty = !string.Equals(tab.Content, content, StringComparison.Ordinal);
            if (!tab.IsDirty && EditorState.ActiveTab == tab)
                await editor.ClearDirty();

            _contentVersion++;
            if (EditorState.ActiveTab == tab)
                RefreshFlowNavigator(tab.FullPath);
            Toast.ShowSuccess("✔ Arquivo salvo com sucesso!");
        }
        catch (Exception ex)
        {
            Toast.ShowError("Erro ao salvar: " + ex.Message);
            return;
        }
        finally
        {
            _saving = false;
        }

        // The external linter may take seconds: release the save button first.
        StateHasChanged();
        await RunExternalLintingAsync(tab, content);
    }

    private async Task ValidateXmlContentAsync(string content)
    {
        if (EditorState.ActiveTab is null || _editor is null)
            return;

        if (EditorState.ActiveTab.FullPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            var validationErrors = ValidatePolicy(content);
            if (validationErrors.Count > 0)
                await _editor.SetMarkers(validationErrors);
            else
                await _editor.ClearMarkers();
        }
    }

    /// <summary>
    /// Runs apigeelint for the saved file and shows its messages together with the schema validation errors.
    /// </summary>
    private async Task RunExternalLintingAsync(EditorTab tab, string content)
    {
        if (_workspace is null || !tab.FullPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            return;

        // Each run starts a Node.js process: end the previous one, its result would be ignored anyway.
        var ct = _lintRun.Next();
        IList<ApigeeLintResult> lintResults;
        try
        {
            lintResults = await LintRunner.RunLintAsync(_workspace, tab.FullPath, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // Ignore results that no longer describe what is on screen.
        if (ct.IsCancellationRequested || EditorState.ActiveTab != tab || _editor is null ||
            !string.Equals(tab.Content, content, StringComparison.Ordinal))
            return;

        var lintMarkers = lintResults
            .SelectMany(r => r.Messages)
            .Select(m => new PolicyValidationError(m.Line, m.Column, $"apigeelint: {m.Message}", m.Severity == 2 ? "error" : "warning"))
            .ToList();
        if (lintMarkers.Count > 0)
            await _editor.SetMarkers([.. ValidatePolicy(content), .. lintMarkers]);
    }

    /// <summary>
    /// Validates the content against the schema of its policy type, if there is one.
    /// </summary>
    private IReadOnlyList<PolicyValidationError> ValidatePolicy(string content)
    {
        var policyType = XmlPolicyTypeInferer.Infer(content);
        return string.IsNullOrEmpty(policyType) ? [] : PolicyValidator.Validate(content, policyType);
    }

    /// <summary>
    /// Formats the current document in the Monaco editor.
    /// </summary>
    private async Task FormatDocument()
    {
        if (_editor is not null)
            await _editor.FormatDocument();
    }

    /// <summary>
    /// Deletes the currently active file and closes its tab.
    /// </summary>
    private async Task DeleteSelectedFile()
    {
        if (EditorState.ActiveTab is null || _workspace is null)
            return;

        var fileName = EditorState.ActiveTab.FileName;
        var confirm = await ConfirmAsync($"Remover arquivo '{fileName}'?");
        if (!confirm) return;

        try
        {
            await WorkspaceRepo.DeleteFileAsync(EditorState.ActiveTab.FullPath);
            EditorState.CloseTab(EditorState.ActiveTab);
            RefreshNavigatorForActiveTab();
            await RefreshTree();
            Toast.ShowSuccess($"✔ Arquivo '{fileName}' removido.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast.ShowError("Erro ao remover: " + ex.Message);
        }
    }

    /// <summary>
    /// Disposes resources when the component is disposed.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        EditorState.OnTabsChanged -= HandleTabsChanged;
        EditorState.OnTabContentSynced -= HandleTabContentSynced;

        // Persist before the first await: the next page may already be using the shared editor state.
        // The tabs are stored by reference, so the text captured below is kept as well.
        var wsKey = $"workspace:{WorkspaceName}";
        var activeTab = EditorState.ActiveTab;
        SessionState.Set($"{wsKey}:tabs", EditorState.OpenTabs.ToList());
        SessionState.Set($"{wsKey}:activeTab", activeTab?.FullPath);
        SessionState.Set($"{wsKey}:search", _searchQuery);
        _lintRun.Dispose();

        if (activeTab is null || _editor is null)
            return;

        try
        {
            // Both calls are sent before the editor itself is disposed.
            var contentTask = _editor.GetValue();
            var isDirtyTask = _editor.IsDirty();
            await Task.WhenAll(contentTask, isDirtyTask).WaitAsync(TimeSpan.FromMilliseconds(500));
            EditorStateService.CaptureTabContent(activeTab, await contentTask, await isDirtyTask);
        }
        catch { /* ignore JS disconnected errors during disposal */ }
    }

    /// <summary>
    /// Handles the context menu event for a workspace item.
    /// </summary>
    /// <param name="args">Tuple containing mouse event args and the workspace item.</param>
    private void HandleContextMenu((MouseEventArgs e, WorkspaceItem item) args)
    {
        _contextMenuX = args.e.ClientX;
        _contextMenuY = args.e.ClientY;
        _contextMenuItem = args.item;
        _showContextMenu = true;
    }

    /// <summary>
    /// Closes the context menu.
    /// </summary>
    private void CloseContextMenu() => _showContextMenu = false;

    private static bool IsPolicyFile(WorkspaceItem? item)
    {
        if (item is null || item.Type != WorkspaceItemType.File)
            return false;

        if (!item.FullPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            return false;

        // Check if it's inside a 'policies' directory

        return item.FullPath.Replace("\\", "/", StringComparison.OrdinalIgnoreCase).Contains("/apiproxy/policies/", StringComparison.OrdinalIgnoreCase);
    }

    private void OpenRenameDialog()
    {
        _showContextMenu = false;
        if (_contextMenuItem is null) return;

        _renameNewName = Path.GetFileNameWithoutExtension(_contextMenuItem.Name);
        _showRename = true;
        _focusDialogInput = true;
    }

    private async Task HandleRenameKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Enter", StringComparison.OrdinalIgnoreCase)) await ConfirmRename();
        if (string.Equals(e.Key, "Escape", StringComparison.OrdinalIgnoreCase)) _showRename = false;
    }

    private async Task ConfirmRename()
    {
        if (string.IsNullOrWhiteSpace(_renameNewName) || _contextMenuItem is null || _workspace is null)
        {
            _showRename = false;
            return;
        }

        try
        {
            // Extract proxyName from path
            var match = Regex.Match(_contextMenuItem.FullPath.Replace("\\", "/", StringComparison.OrdinalIgnoreCase), @"apiproxies/(?<proxyName>[^/]+)/apiproxy", RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
            var proxyName = match.Success ? match.Groups["proxyName"].Value : _workspace.Name;


            var oldName = Path.GetFileNameWithoutExtension(_contextMenuItem.Name);
            var newName = _renameNewName.Trim();
            if (string.Equals(oldName, newName, StringComparison.Ordinal))
            {
                _showRename = false;
                return;
            }

            // The rename rewrites files of this bundle on disk; unsaved edits to them would be lost or undo it.
            var bundleDir = Path.GetDirectoryName(Path.GetDirectoryName(_contextMenuItem.FullPath))!;
            await CaptureActiveTabAsync();
            if (EditorState.OpenTabs.Any(t => t.IsDirty && t.FullPath.StartsWith(bundleDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            {
                Toast.ShowWarning("Salve as abas abertas deste proxy antes de renomear a policy.");
                return;
            }

            var modifiedFiles = await RenamePolicyUseCase.ExecuteAsync(_workspace.RootPath, proxyName, oldName, newName);

            _showRename = false;
            await RefreshTree();
            Toast.ShowSuccess($"✔ Policy renomeada. {modifiedFiles.Count} arquivo(s) atualizados.");

            await ReloadRenamedTabsAsync(_contextMenuItem.FullPath, newName, bundleDir, modifiedFiles);
        }
        catch (Exception ex)
        {
            Toast.ShowError("Erro ao renomear: " + ex.Message);
        }
    }

    /// <summary>
    /// Updates the open tabs affected by a policy rename: the policy itself and the endpoints that reference it.
    /// </summary>
    private async Task ReloadRenamedTabsAsync(string oldPath, string newName, string bundleDir, IReadOnlyList<string> modifiedFiles)
    {
        var newPath = Path.Combine(Path.GetDirectoryName(oldPath)!, $"{newName}.xml");
        var openTab = EditorState.OpenTabs.FirstOrDefault(t => string.Equals(t.FullPath, oldPath, StringComparison.OrdinalIgnoreCase));
        if (openTab is not null)
        {
            EditorState.CloseTab(openTab);
            await LoadFile(newPath);
        }

        var openEndpoints = modifiedFiles
            .Select(file => Path.Combine(bundleDir, file))
            .Where(path => EditorState.OpenTabs.Any(t => string.Equals(t.FullPath, path, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        foreach (var path in openEndpoints)
            EditorState.SyncTabContent(path, await WorkspaceRepo.ReadFileAsync(path));

        RefreshNavigatorForActiveTab();
    }

    /// <summary>
    /// Opens the new item dialog from the context menu.
    /// </summary>
    /// <param name="isDir">Whether the new item is a directory.</param>
    private void ContextAdd(bool isDir)
    {
        _showContextMenu = false;
        OpenNewItemDialogWorspace(isDir, _contextMenuItem);
    }

    /// <summary>
    /// Deletes the selected file or directory from the context menu.
    /// </summary>
    private async Task ContextDelete()
    {
        _showContextMenu = false;
        if (_contextMenuItem is null || _workspace is null) return;

        var fileName = _contextMenuItem.Name;
        var isWorkspaceRoot = string.Equals(_contextMenuItem.FullPath, _workspace.RootPath, StringComparison.OrdinalIgnoreCase);
        var confirm = await ConfirmAsync(isWorkspaceRoot
            ? $"Remover o workspace inteiro '{fileName}' e todo o seu conteúdo?"
            : $"Remover '{fileName}'?");
        if (!confirm) return;

        try
        {
            if (isWorkspaceRoot)
            {
                WorkspaceRepo.Delete(_workspace);
                EditorState.CloseAllTabs();
                SessionState.Set("global:lastWorkspace", string.Empty);
                Nav.NavigateTo("/");
                return;
            }

            await DeleteItemAsync(_contextMenuItem);
            await RefreshTree();
            Toast.ShowSuccess($"✔ '{fileName}' removido.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast.ShowError("Erro ao remover: " + ex.Message);
        }
    }

    private async Task DeleteItemAsync(WorkspaceItem item)
    {
        if (item.Type is WorkspaceItemType.File)
            await WorkspaceRepo.DeleteFileAsync(item.FullPath);
        else
            await WorkspaceRepo.DeleteDirectoryAsync(item.FullPath);

        EditorState.CloseTabsUnder(item.FullPath);
        RefreshNavigatorForActiveTab();
    }

    /// <summary>
    /// Opens the new item dialog for creating a file or directory.
    /// </summary>
    /// <param name="isDir">Whether the new item is a directory.</param>
    private void OpenNewItemDialog(bool isDir) => OpenNewItemDialogWorspace(isDir, targetDir: null);

    /// <summary>
    /// Opens the new item dialog for a specific directory context.
    /// </summary>
    /// <param name="isDir">Whether the new item is a directory.</param>
    /// <param name="targetDir">The target directory context.</param>
    private void OpenNewItemDialogWorspace(bool isDir, WorkspaceItem? targetDir = null)
    {
        _targetDirContext = targetDir;
        _newItemIsDir = isDir;
        _newItemName = _newItemError = string.Empty;
        _showNewItem = true;
        _focusDialogInput = true;

        // Without an explicit target the dialog shows a destination picker: preselect the folder that will be used.
        _selectedNewItemPath = null;
        if (targetDir is null)
            _selectedNewItemPath = GetBasePathForNewItem();
    }

    /// <summary>
    /// Handles keyboard events in the new item dialog.
    /// </summary>
    /// <param name="e">The keyboard event arguments.</param>
    private async Task HandleNewItemKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Enter", StringComparison.OrdinalIgnoreCase)) await ConfirmNewItem();
        if (string.Equals(e.Key, "Escape", StringComparison.OrdinalIgnoreCase)) _showNewItem = false;
    }

    /// <summary>
    /// Confirms and creates the new file or directory.
    /// </summary>
    private async Task ConfirmNewItem()
    {
        _newItemError = string.Empty;
        if (string.IsNullOrWhiteSpace(_newItemName)) { _newItemError = "Informe um nome."; return; }
        if (_workspace is null) return;

        var basePath = GetBasePathForNewItem();
        var fullPath = Path.Combine(basePath, _newItemName);

        try
        {
            if (_newItemIsDir)
            {
                if (Directory.Exists(fullPath))
                {
                    Toast.ShowError("Uma pasta com este nome já existe neste local.");
                    return;
                }
                await WorkspaceRepo.CreateDirectoryAsync(fullPath);
            }
            else
            {
                if (File.Exists(fullPath))

                {
                    Toast.ShowError("Um arquivo com este nome já existe neste local.");
                    return;

                }
                await WorkspaceRepo.CreateFileAsync(fullPath); await LoadFile(fullPath);
            }

            _showNewItem = false;
            await RefreshTree();
        }
        catch (Exception ex)
        {

            _newItemError = ex.Message;

        }
    }

    /// <summary>
    /// Determines the base path where a new file or directory should be created,
    /// based on the current dialog context (target directory, context menu item, or active tab).
    /// If a target directory context is set and is a file, returns the directory of that file.
    /// If it is a directory, returns the full path of the context menu item.
    /// Otherwise, uses the directory of the active tab or, if none, the workspace root path.
    /// </summary>
    /// <returns>The base path for creating the new item.</returns>
    private string GetBasePathForNewItem()
    {
        if (!string.IsNullOrEmpty(_selectedNewItemPath))
            return _selectedNewItemPath;

        if (_targetDirContext is not null)
        {
            if (_targetDirContext.Type == WorkspaceItemType.File)
                return Path.GetDirectoryName(_targetDirContext.FullPath)!;
            return _targetDirContext.FullPath;
        }

        if (EditorState.ActiveTab is not null)
            return Path.GetDirectoryName(EditorState.ActiveTab.FullPath)!;

        return _workspace!.RootPath;
    }

    /// <summary>
    /// Opens the quick add modal for a given path and category.
    /// </summary>
    /// <param name="args">Tuple containing the path and category.</param>
    private void OpenQuickAddModal((string Path, string Category) args)
    {
        _quickAddPath = args.Path;
        _quickAddCategory = args.Category;
        _quickAddOpen = true;
    }

    /// <summary>
    /// Closes the quick add modal.
    /// </summary>
    private void CloseQuickAdd() => _quickAddOpen = false;

    /// <summary>
    /// Handles the event when a new item is created via quick add.
    /// </summary>
    /// <param name="path">The path of the created item.</param>
    private async Task OnItemCreated(string? path)
    {
        await RefreshTree();

        if (!string.IsNullOrEmpty(path))
            await LoadFile(path);
    }

    private async Task<bool> ConfirmAsync(string message)
    {
        try
        {
            return await JS.InvokeAsync<bool>("confirm", message);
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Recursively collects all directory paths in the workspace tree.
    /// </summary>
    /// <param name="node">The current workspace item node.</param>
    private static IEnumerable<WorkspaceItem> CollectDirectories(WorkspaceItem node)
    {
        if (node.Type is WorkspaceItemType.Directory or WorkspaceItemType.ApiProxy or WorkspaceItemType.SharedFlow or WorkspaceItemType.Environment)
        {
            yield return node;
        }

        foreach (var child in node.Children)
        {
            foreach (var childDir in CollectDirectories(child))
            {
                yield return childDir;
            }
        }
    }
}