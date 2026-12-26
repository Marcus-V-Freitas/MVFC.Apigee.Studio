namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Dialog that asks for a name, or only for a confirmation when there is no <see cref="Label"/>.
/// </summary>
public partial class PromptDialog : ComponentBase
{
    private string _value = string.Empty;
    private ElementReference _focus;

    /// <summary>
    /// Dialog title.
    /// </summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Text shown below the title.
    /// </summary>
    [Parameter]
    public string? Message { get; set; }

    /// <summary>
    /// Label of the text field. Without it, the dialog only confirms a destructive action.
    /// </summary>
    [Parameter]
    public string? Label { get; set; }

    /// <summary>
    /// Values to choose from, instead of typing.
    /// </summary>
    [Parameter]
    public IReadOnlyList<(string Value, string Text)>? Options { get; set; }

    /// <summary>
    /// Initial text.
    /// </summary>
    [Parameter]
    public string InitialValue { get; set; } = string.Empty;

    /// <summary>
    /// Text of the confirmation button.
    /// </summary>
    [Parameter]
    public string ConfirmText { get; set; } = "Salvar";

    /// <summary>
    /// Raised with the typed text.
    /// </summary>
    [Parameter]
    public EventCallback<string> OnConfirm { get; set; }

    /// <summary>
    /// Raised when the user gives up.
    /// </summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    private bool CanConfirm => Label is null || Options is not null || !string.IsNullOrWhiteSpace(_value);

    /// <inheritdoc/>
    protected override void OnInitialized() => _value = InitialValue;

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _focus.FocusAsync();
    }

    private async Task Confirm()
    {
        if (CanConfirm)
            await OnConfirm.InvokeAsync(_value.Trim());
    }

    private async Task HandleKey(KeyboardEventArgs e)
    {
        if (string.Equals(e.Key, "Escape", StringComparison.Ordinal))
            await OnCancel.InvokeAsync();
    }
}
