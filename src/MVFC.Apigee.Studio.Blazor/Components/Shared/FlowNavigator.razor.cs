namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

public partial class FlowNavigator : ComponentBase
{
    [Parameter]
    public EndpointStructure? Endpoint { get; set; }

    [Parameter]
    public EventCallback<string> OnStepClick { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            await JS.InvokeVoidAsync("initLucide");
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    [Inject]
    public required IJSRuntime JS { get; set; }
}