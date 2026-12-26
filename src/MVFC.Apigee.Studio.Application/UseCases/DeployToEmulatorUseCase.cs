namespace MVFC.Apigee.Studio.Application.UseCases;

/// <summary>
/// Orchestrates the deployment to the Apigee Emulator.
/// Swaps the order: Proxy first, then Test Resources.
/// </summary>
public sealed class DeployToEmulatorUseCase(
    IApigeeEmulatorClient emulatorClient,
    IWorkspaceRepository workspaceRepository,
    IBundleSnapshotRepository snapshotRepository,
    IApigeeLintRunner lintRunner,
    IBundleLinter bundleLinter,
    SyncTestAppsUseCase syncTestApps,
    ILogger<DeployToEmulatorUseCase> logger)
{
    private readonly ILogger<DeployToEmulatorUseCase> _logger = logger;
    private readonly IBundleLinter _bundleLinter = bundleLinter;

    /// <summary>
    /// Executes a full deployment of the workspace to the specified environment.
    /// </summary>
    /// <param name="workspace">The workspace to deploy.</param>
    /// <param name="environment">The target environment name.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A list of informational messages about the deployment process.</returns>
    public Task<IReadOnlyList<string>> ExecuteFullAsync(
        ApigeeWorkspace workspace,
        string environment,
        CancellationToken ct = default) =>
        ExecuteFullAsync(workspace, environment, lintResults: null, ct);

    /// <summary>
    /// Executes a full deployment reusing the apigeelint results of a previous <see cref="PreDeployAnalysisAsync"/>.
    /// </summary>
    /// <param name="workspace">The workspace to deploy.</param>
    /// <param name="environment">The target environment name.</param>
    /// <param name="lintResults">The results already shown to the user, or null to run apigeelint now.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A list of informational messages about the deployment process.</returns>
    public async Task<IReadOnlyList<string>> ExecuteFullAsync(
        ApigeeWorkspace workspace,
        string environment,
        IList<ApigeeLintResult>? lintResults,
        CancellationToken ct = default)
    {
        var structural = LintStructure(workspace);
        if (!structural.IsValid)
        {
            var errorCount = structural.Issues.Count(i => string.Equals(i.Severity, "error", StringComparison.OrdinalIgnoreCase));
            throw new InvalidOperationException($"Deploy bloqueado: {errorCount} erro(s) estrutural(is) encontrado(s) no workspace.");
        }

        var messages = new List<string>();

        // The lint only adds a warning to the result: it runs while the bundle is being deployed.
        using var lintCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var lintWarning = GetLintWarningAsync(workspace, lintResults, lintCts.Token);
        try
        {
            await DeployMainBundleAsync(workspace, environment, ct);

            // Give the emulator a moment to activate the proxy before deploying test resources
            await Task.Delay(1000, ct);

            await DeployTestResourcesAsync(workspace, messages, ct);
        }
        catch
        {
            await lintCts.CancelAsync();
            await lintWarning;
            throw;
        }

        if (await lintWarning is { } warnings && warnings.Count > 0)
            messages.InsertRange(0, warnings);

        messages.Add($"[SUCCESS] Proxy implantado com sucesso em '{environment}'.");
        return messages;
    }

    /// <summary>
    /// Performs analysis before deployment, including structural linting, deep linting, and bundle diffing.
    /// </summary>
    /// <param name="workspace">The workspace to analyze.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A tuple containing structural lint results, deep lint results, and the bundle diff.</returns>
    public async Task<(LintResult Structural, IList<ApigeeLintResult> Deep, BundleDiff Diff)> PreDeployAnalysisAsync(
        ApigeeWorkspace workspace,

        CancellationToken ct = default)
    {
        // Independent reads of the workspace: structural lint, apigeelint and the diff run at the same time.
        var structural = Task.Run(() => LintStructure(workspace), ct);
        var deep = lintRunner.RunLintAsync(workspace, ct: ct);
        var diff = snapshotRepository.GetDiffAsync(workspace, ct);
        await Task.WhenAll(structural, deep, diff);

        return (await structural, await deep, await diff);
    }

    private LintResult LintStructure(ApigeeWorkspace workspace) =>
        new([.. workspaceRepository.ListApiProxies(workspace).SelectMany(proxyName => _bundleLinter.Lint(workspace.RootPath, proxyName).Issues)]);

    /// <summary>
    /// Gets a preview of what has changed since the last deployment.
    /// </summary>
    /// <param name="workspace">The workspace to check.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The bundle diff representing changes since the last snapshot.</returns>
    public async Task<BundleDiff> GetPreviewDiffAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        return await snapshotRepository.GetDiffAsync(workspace, ct);
    }

    private async Task<IReadOnlyList<string>> GetLintWarningAsync(ApigeeWorkspace workspace, IList<ApigeeLintResult>? lintResults, CancellationToken ct)
    {
        var warnings = new List<string>();
        try
        {
            lintResults ??= await lintRunner.RunLintAsync(workspace, ct: ct);

            if (lintResults.Any(r => r.Status == ApigeeLintStatus.ToolUnavailable))
                warnings.Add("[WARNING] apigeelint não está disponível; a validação de linting não foi executada.");

            if (lintResults.Any(r => r.Status == ApigeeLintStatus.ExecutionFailed))
                warnings.Add("[WARNING] Falha técnica ao executar o apigeelint; a validação de linting não foi concluída.");

            var errors = lintResults
                .Where(r => r.Status == ApigeeLintStatus.Finding)
                .SelectMany(r => r.Messages)
                .Count(m => m.Severity == 2);
            if (errors > 0)
                warnings.Add($"[WARNING] O bundle possui {errors.ToString(CultureInfo.InvariantCulture)} erro(s) de linting detectados pelo apigeelint.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Cancellation is handled by the caller.
        }
        catch (Exception ex)
        {
            warnings.Add($"[WARNING] Falha técnica ao executar o apigeelint: {ex.Message}");
        }

        return warnings;
    }

    private async Task DeployMainBundleAsync(ApigeeWorkspace workspace, string environment, CancellationToken ct)
    {
        await workspaceRepository.EnsureEnvironmentAsync(workspace, environment, ct);
        var fullZipPath = await workspaceRepository.BuildWorkspaceZipAsync(workspace, ct);
        try
        {
            await emulatorClient.DeployBundleAsync(environment, fullZipPath, ct);
            await snapshotRepository.CreateSnapshotAsync(workspace, ct);
        }
        finally
        {
            if (File.Exists(fullZipPath))
                File.Delete(fullZipPath);
        }
    }

    private async Task DeployTestResourcesAsync(ApigeeWorkspace workspace, List<string> messages, CancellationToken ct)
    {
        try
        {
            _logger.LogDeployingTestResources();
            await syncTestApps.PublishAsync(workspace, ct);
            _logger.LogTestResourcesDeployed();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            messages.Add($"[WARNING] Falha ao enviar recursos de teste: {ex.Message}");
            return;
        }

        try
        {
            await syncTestApps.SyncAsync(workspace, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            messages.Add($"[WARNING] Falha ao sincronizar as chaves dos apps: {ex.Message}");
        }
    }
}
