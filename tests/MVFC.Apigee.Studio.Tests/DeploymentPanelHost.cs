using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// Page that holds the deployment panel and tells it when the files change.
/// </summary>
internal sealed class DeploymentPanelHost : ComponentBase
{
    private int _version;

    [Parameter]
    public ApigeeWorkspace? Workspace { get; set; }

    [Parameter]
    public Action<DeploymentPanelHost>? OnCreated { get; set; }

    public DeploymentPanel? Panel { get; private set; }

    public void Refresh(bool filesChanged)
    {
        if (filesChanged)
            _version++;

        StateHasChanged();
    }

    protected override void OnInitialized() => OnCreated?.Invoke(this);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<DeploymentPanel>(0);
        builder.AddComponentParameter(1, nameof(DeploymentPanel.Workspace), Workspace);
        builder.AddComponentParameter(2, nameof(DeploymentPanel.ContentVersion), _version);
        builder.AddComponentReferenceCapture(3, panel => Panel = (DeploymentPanel)panel);
        builder.CloseComponent();
    }
}
