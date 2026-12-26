namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Dialog that edits the environments and variables of the HTTP Client.
/// </summary>
public partial class VariablesDialog : ComponentBase
{
    internal List<EnvironmentDraft> Drafts { get; } = [];
    private EnvironmentDraft _selected = new();
    private string? _error;

    /// <summary>
    /// Variables saved so far.
    /// </summary>
    [Parameter, EditorRequired]
    public HttpVariableSettings Settings { get; set; } = HttpVariableSettings.Empty;

    /// <summary>
    /// Names without a value, added to the list for the user to fill in.
    /// </summary>
    [Parameter]
    public IReadOnlyCollection<string> MissingNames { get; set; } = [];

    /// <summary>
    /// Raised with the new settings. The environment being edited becomes the one in use.
    /// </summary>
    [Parameter]
    public EventCallback<HttpVariableSettings> OnSave { get; set; }

    /// <summary>
    /// Raised when the user gives up.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        Drafts.Add(new() { Name = "Globais", Variables = ToDrafts(Settings.Globals) });
        Drafts.AddRange(Settings.Environments.Select(e => new EnvironmentDraft { Id = e.Id, Name = e.Name, Variables = ToDrafts(e.Variables) }));
        Select(Drafts.Find(d => string.Equals(d.Id, Settings.Active?.Id, StringComparison.Ordinal)) ?? Drafts[0]);
    }

    private void Select(EnvironmentDraft environment)
    {
        _selected = environment;
        foreach (var name in MissingNames.Where(n => !_selected.Variables.Exists(v => string.Equals(v.Name, n, StringComparison.Ordinal))))
            _selected.Variables.Add(new() { Name = name });

        if (_selected.Variables.Count == 0)
            _selected.Variables.Add(new());
    }

    private void AddEnvironment()
    {
        var environment = new EnvironmentDraft { Id = Guid.NewGuid().ToString("N") };
        Drafts.Add(environment);
        Select(environment);
    }

    private void RemoveEnvironment()
    {
        Drafts.Remove(_selected);
        Select(Drafts[0]);
    }

    internal async Task Save()
    {
        foreach (var draft in Drafts)
        {
            // Suggested names left blank are suggested again when needed.
            draft.Variables.RemoveAll(v => v.Value.Length == 0 && v.UnreadableValue is null && (string.IsNullOrWhiteSpace(v.Name) || MissingNames.Contains(v.Name, StringComparer.Ordinal)));
            _error = Validate(draft);
            if (_error is null)
                continue;

            _selected = draft;
            return;
        }

        var activeId = _selected.Id ?? (Drafts.Exists(d => string.Equals(d.Id, Settings.ActiveId, StringComparison.Ordinal)) ? Settings.ActiveId : null);
        await OnSave.InvokeAsync(new HttpVariableSettings(
            ToVariables(Drafts[0]),
            [.. Drafts.Skip(1).Select(d => new HttpEnvironment(d.Id!, d.Name.Trim(), ToVariables(d)))],
            activeId));
    }

    private static string? Validate(EnvironmentDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
            return "Informe o nome do ambiente.";

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in draft.Variables.Select(v => v.Name.Trim()))
        {
            if (!EnvironmentVariableResolver.IsValidName(name))
                return $"Nome de variável inválido: '{name}'. Use letras sem acento, números, '_', '-' ou '.'.";
            if (!names.Add(name))
                return $"A variável '{name}' está repetida em {draft.Name}.";
        }

        return null;
    }

    private static string TitleOf(EnvironmentDraft draft) =>
        string.IsNullOrWhiteSpace(draft.Name) ? "(sem nome)" : draft.Name;

    private static List<VariableDraft> ToDrafts(IReadOnlyList<HttpVariable> variables) =>
        [.. variables.Select(v => new VariableDraft { Name = v.Name, Value = v.Value, IsHidden = v.IsHidden, UnreadableValue = v.IsUnreadable ? v.UnreadableValue : null })];

    private static List<HttpVariable> ToVariables(EnvironmentDraft draft) =>
        [.. draft.Variables.Select(v => new HttpVariable(v.Name.Trim(), v.Value, v.IsHidden) { UnreadableValue = v.UnreadableValue })];

    private async Task HandleKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Escape", StringComparison.Ordinal))
            await OnCancel.InvokeAsync();
    }
}
