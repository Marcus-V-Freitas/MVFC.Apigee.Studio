namespace MVFC.Apigee.Studio.Application.UseCases;

/// <summary>
/// Sends the test resources to the emulator and brings back the credentials it generates for the apps.
/// </summary>
public sealed class SyncTestAppsUseCase(IApigeeEmulatorClient emulatorClient, IWorkspaceRepository workspaceRepository)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Sends the products, developers and apps of the workspace to the emulator.
    /// </summary>
    public async Task PublishAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var zipPath = await workspaceRepository.BuildTestBundleZipAsync(workspace, ct);
        try
        {
            await emulatorClient.DeployTestDataAsync(zipPath, ct);
        }
        finally
        {
            if (File.Exists(zipPath))
                File.Delete(zipPath);
        }
    }

    /// <summary>
    /// Saves the live credentials to the workspace, waiting briefly for the emulator to generate them.
    /// </summary>
    /// <returns>The number of workspace apps that have a live credential.</returns>
    public async Task<int> SyncAsync(ApigeeWorkspace workspace, CancellationToken ct = default)
    {
        var apps = (await workspaceRepository.GetTestResourcesAsync(workspace, ct)).Apps;
        if (apps.Count == 0)
            return 0;

        var liveApps = await emulatorClient.GetLiveDeveloperAppsAsync(ct);
        for (var attempt = 1; attempt < MaxAttempts && !apps.All(app => IsSettled(liveApps, apps, app)); attempt++)
        {
            await Task.Delay(RetryDelay, ct);
            liveApps = await emulatorClient.GetLiveDeveloperAppsAsync(ct);
        }

        var synced = await workspaceRepository.SaveAppCredentialsAsync(workspace, liveApps, ct);
        var ambiguous = apps
            .Where(app => Match(liveApps, apps, app, out _) == AppMatchStatus.Ambiguous)
            .Select(app => app.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (ambiguous.Count > 0)
        {
            throw new InvalidOperationException(
                $"Não foi possível sincronizar de forma inequívoca o(s) app(s): {string.Join(", ", ambiguous)}. Os dados locais desses apps foram preservados.");
        }

        return synced;
    }

    /// <summary>
    /// Waiting longer does not solve an ambiguity, only a credential not generated yet.
    /// </summary>
    private static bool IsSettled(IReadOnlyList<DeveloperApp> liveApps, IReadOnlyList<DeveloperApp> apps, DeveloperApp app) =>
        Match(liveApps, apps, app, out var live) switch
        {
            AppMatchStatus.Matched => live?.Credentials is { Count: > 0 },
            AppMatchStatus.Ambiguous => true,
            _ => false,
        };

    private static AppMatchStatus Match(IReadOnlyList<DeveloperApp> liveApps, IReadOnlyList<DeveloperApp> apps, DeveloperApp app, out DeveloperApp? live) =>
        DeveloperApp.Match(liveApps, app.AppId, app.Name, app.DeveloperEmail, app.DeveloperId, out live,
            isNameShared: apps.Count(a => string.Equals(a.Name, app.Name, StringComparison.Ordinal)) > 1);
}
