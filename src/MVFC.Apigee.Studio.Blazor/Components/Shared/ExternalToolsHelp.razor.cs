namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

public partial class ExternalToolsHelp : ComponentBase
{
    private bool _checkingNpm = true;
    private bool _npmInstalled;
    private bool _installing;
    private bool _installingNode;
    private bool _installFinished;
    private bool _installFailed;
    private bool _nodeInstallFinished;
    private bool _nodeInstallFailed;
    private readonly List<string> _outputLines = [];

    [Inject]
    public required IToolInstallerService ToolInstaller { get; set; }

    [Inject]
    public required IConfiguration Config { get; set; }

    protected override async Task OnInitializedAsync()
    {
        await CheckNpmAsync();
    }

    private async Task CheckNpmAsync()
    {
        _checkingNpm = true;
        _npmInstalled = await ToolInstaller.IsToolInstalledAsync("npm");
        _checkingNpm = false;
    }

    private async Task InstallNode()
    {
        _installingNode = true;
        _nodeInstallFinished = false;
        _nodeInstallFailed = false;
        _outputLines.Clear();

        var success = await ToolInstaller.InstallNodeAsync(AppendOutput);

        _installingNode = false;
        _nodeInstallFinished = success;
        _nodeInstallFailed = !success;

        if (success)
        {
            _npmInstalled = await ToolInstaller.IsToolInstalledAsync("npm");
        }
    }

    private async Task InstallNow()
    {
        var toolName = Config["ExternalTools:LintTool"] ?? "apigeelint";
        _installing = true;
        _installFinished = false;
        _installFailed = false;
        _outputLines.Clear();

        var success = await ToolInstaller.InstallToolAsync(toolName, AppendOutput);

        _installing = false;
        _installFinished = success;
        _installFailed = !success;
    }

    private void AppendOutput(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;

        _ = InvokeAsync(() =>
        {
            _outputLines.Add(line);
            StateHasChanged();
        });
    }
}