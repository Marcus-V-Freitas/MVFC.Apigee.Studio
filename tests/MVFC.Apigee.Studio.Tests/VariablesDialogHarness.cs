namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Variables dialog opened without a renderer.
/// </summary>
internal sealed class VariablesDialogHarness : VariablesDialog
{
    public void Open(HttpVariableSettings settings, IReadOnlyCollection<string> missingNames, Action<HttpVariableSettings> onSave)
    {
        Settings = settings;
        MissingNames = missingNames;
        OnSave = new(null, onSave);
        OnInitialized();
    }
}
