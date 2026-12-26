namespace MVFC.Apigee.Studio.Blazor.Components.Pages;

/// <summary>
/// Variables of the API client page.
/// </summary>
public partial class ApiClient
{
    private HttpVariableSettings _variables = HttpVariableSettings.Empty;
    private bool _editingVariables;
    private IReadOnlyCollection<string> _missingNames = [];

    /// <summary>
    /// Saved variables.
    /// </summary>
    [Inject]
    public required IHttpVariableRepository VariableRepository { get; set; }

    /// <summary>
    /// Names referenced by the request in the form.
    /// </summary>
    private IReadOnlyCollection<string> ReferencedNames =>
        EnvironmentVariableResolver.NamesIn([_url, .. _headers.SelectMany(h => new[] { h.Key, h.Value }), IsBodyMethod(_method) ? _body : string.Empty]);

    /// <summary>
    /// What was defined in the Studio comes before the variables of the operating system.
    /// </summary>
    private string? FindVariable(string name) =>
        _variables.Find(name) ?? (_variables.IsUnreadable(name) ? null : Environment.GetEnvironmentVariable(name));

    private async Task LoadVariables()
    {
        try
        {
            _variables = await VariableRepository.GetAsync();
            if (string.Join(", ", _variables.UnreadableNames) is { Length: > 0 } names)
                Toast.ShowWarning($"Não foi possível recuperar o valor de: {names}. Nada foi apagado; para substituir, digite outro valor em Variáveis.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Toast.ShowError("Erro ao abrir as variáveis: " + ex.Message);
        }
    }

    private void EditVariables()
    {
        _missingNames = [.. ReferencedNames.Where(n => FindVariable(n) is null)];
        _editingVariables = true;
    }

    private Task<bool> SelectEnvironment(ChangeEventArgs e) =>
        UpdateVariablesAsync(v => v with { ActiveId = e.Value as string is { Length: > 0 } id ? id : null });

    private async Task SaveVariables(HttpVariableSettings settings)
    {
        if (!await UpdateVariablesAsync(_ => settings))
            return;

        _editingVariables = false;
        Toast.ShowSuccess("Variáveis salvas.");
    }

    private async Task<bool> UpdateVariablesAsync(Func<HttpVariableSettings, HttpVariableSettings> change)
    {
        try
        {
            _variables = await VariableRepository.UpdateAsync(change);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Toast.ShowError("Erro ao salvar as variáveis: " + ex.Message);
            return false;
        }
    }
}
