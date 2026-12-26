namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

using System.IO.Enumeration;

/// <summary>
/// Blazor component for deploying an Apigee workspace to the local Apigee Emulator.
/// </summary>
public partial class DeploymentPanel : ComponentBase
{
    /// <summary>
    /// The target environment for deployment.
    /// </summary>
    private string _deployEnv = "local";

    /// <summary>
    /// Indicates if a deployment operation is in progress.
    /// </summary>
    private bool _deploying;

    /// <summary>
    /// Messages displayed to the user about deployment status.
    /// </summary>
    private List<string> _deployMessages = [];

    /// <summary>
    /// The workspace to deploy from.
    /// </summary>
    [Parameter]
    public ApigeeWorkspace? Workspace { get; set; }

    /// <summary>
    /// Changes whenever workspace files change; the diff is recalculated only then.
    /// </summary>
    [Parameter]
    public int ContentVersion { get; set; }

    /// <summary>
    /// Raised after a deploy, which may have updated the app credentials in the workspace.
    /// </summary>
    [Parameter]
    public EventCallback OnDeployed { get; set; }

    private (ApigeeWorkspace? Workspace, int Version)? _loaded;

    /// <summary>
    /// Use case for orchestrating deployment to the Apigee Emulator.
    /// </summary>
    [Inject]
    public required DeployToEmulatorUseCase DeployUseCase { get; set; }

    /// <summary>
    /// What the Emulator page already loaded in this session.
    /// </summary>
    [Inject]
    public required EmulatorViewCache EmulatorCache { get; set; }

    /// <summary>
    /// Service for displaying toast notifications.
    /// </summary>
    [Inject]
    public required ToastService Toast { get; set; }

    /// <summary>
    /// Preview of changes since last deployment.
    /// </summary>
    private BundleDiff? _diff;

    // Analysis results for preview
    private bool _showPreview;
    private LintResult? _structuralLint;
    private IList<ApigeeLintResult>? _deepLint;
    private (ApigeeWorkspace? Workspace, int Version)? _analysisVersion;

    private const string StaleAnalysis = "Os arquivos mudaram durante a análise. Clique em Deploy Workspace para analisar de novo.";

    private static readonly string[] IgnoredFolders = [".git", ".vs", "node_modules"];

    /// <summary>
    /// Total number of files in the workspace.
    /// </summary>
    private int _totalFiles;

    protected override async Task OnParametersSetAsync()
    {
        // The diff hashes every file: skip renders that changed nothing on disk (typing, switching tabs).
        if (_loaded == (Workspace, ContentVersion))
            return;

        _loaded = (Workspace, ContentVersion);
        if (_analysisVersion != (Workspace, ContentVersion))
        {
            if (_showPreview)
                Toast.ShowWarning(StaleAnalysis);

            InvalidateAnalysis();
        }

        await RefreshDiff();
    }

    private void InvalidateAnalysis()
    {
        // Left open, the preview would say that there are no problems.
        _showPreview = false;
        _structuralLint = null;
        _deepLint = null;
        _analysisVersion = null;
    }

    private async Task RefreshDiff()
    {
        if (Workspace is null) return;

        try
        {
            _diff = await DeployUseCase.GetPreviewDiffAsync(Workspace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast.ShowWarning("Não foi possível calcular as alterações: " + ex.Message);
        }

        try
        {
            if (Directory.Exists(Workspace.RootPath))
            {
                var root = Workspace.RootPath;
                _totalFiles = await Task.Run(() => CountFiles(root));
            }
        }
        catch { _totalFiles = 0; }
    }

    /// <summary>
    /// Counts the files without entering the ignored folders, which may hold thousands of entries.
    /// </summary>
    internal static int CountFiles(string root) =>
        new FileSystemEnumerable<bool>(root, (ref FileSystemEntry _) => true, new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false })
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory,
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !IgnoredFolders.Contains(entry.FileName.ToString(), StringComparer.OrdinalIgnoreCase),
        }.Count();

    /// <summary>
    /// Initiates deployment of the entire workspace.
    /// </summary>
    internal async Task DeployFull()
    {
        if (Workspace is null) return;

        try
        {
            _deploying = true;
            var analyzed = (Workspace, ContentVersion);
            var (structuralLint, deepLint, diff) = await DeployUseCase.PreDeployAnalysisAsync(Workspace);
            if (analyzed != (Workspace, ContentVersion))
            {
                Toast.ShowWarning(StaleAnalysis);
                return;
            }

            (_structuralLint, _deepLint, _diff) = (structuralLint, deepLint, diff);
            _analysisVersion = analyzed;
            _showPreview = true;
        }
        catch (Exception ex)
        {
            Toast.ShowError("Erro na análise pré-deploy: " + ex.Message);
        }
        finally
        {
            _deploying = false;
        }
    }

    private async Task ConfirmDeployment()
    {
        _showPreview = false;
        if (Workspace is null) return;
        await RunDeploy(() => DeployUseCase.ExecuteFullAsync(Workspace, _deployEnv, _deepLint));
        await OnDeployed.InvokeAsync();
        await RefreshDiff();
    }

    private void CancelDeployment()
    {
        _showPreview = false;
    }

    /// <summary>
    /// Runs the deployment action, updates UI state, and handles success or error feedback.
    /// </summary>
    /// <param name="action">The deployment action to execute.</param>
    private async Task RunDeploy(Func<Task<IReadOnlyList<string>>> action)
    {
        _deploying = true;
        _deployMessages = ["Deploying..."];
        StateHasChanged();

        try
        {
            var results = await action();
            _deployMessages = [.. results];

            if (results.Any(m => m.Contains("[WARNING]", StringComparison.OrdinalIgnoreCase) || m.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)))
                Toast.ShowWarning("Deploy concluído com avisos.");
            else
                Toast.ShowSuccess("Deploy realizado com sucesso!");
        }
        catch (Exception ex)
        {
            _deployMessages = [$"✘ Erro fatal no deploy: {ex.Message}"];
            Toast.ShowError("Erro fatal no deploy.");
        }
        finally
        {
            _deploying = false;
            EmulatorCache.InvalidateData();
            StateHasChanged();
        }
    }
}
