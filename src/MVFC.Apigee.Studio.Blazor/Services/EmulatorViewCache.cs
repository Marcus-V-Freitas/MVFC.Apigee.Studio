namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Keeps what the Emulator page loaded and typed while the app runs, so neither returning to the page
/// nor reloading the browser queries the emulator again.
/// </summary>
public sealed class EmulatorViewCache
{
    /// <summary>
    /// Docker image chosen by the user, or null to use the configured one.
    /// </summary>
    public string? SelectedImage { get; set; }

    /// <summary>
    /// Path of the ZIP for the quick deploy.
    /// </summary>
    public string ZipPath { get; set; } = string.Empty;

    /// <summary>
    /// Environment for the quick deploy.
    /// </summary>
    public string DeployEnvironment { get; set; } = "local";

    /// <summary>
    /// Whether the emulator answered the last check, or null when it must be checked.
    /// </summary>
    public bool? Online { get; private set; }

    /// <summary>
    /// Docker image of the running container, when known.
    /// </summary>
    public string? RunningImage { get; private set; }

    /// <summary>
    /// Available Docker images, or null when not loaded.
    /// </summary>
    public IReadOnlyList<string>? Images { get; set; }

    /// <summary>
    /// Live emulator data, or null when not loaded.
    /// </summary>
    public EmulatorLiveState? LiveState { get; set; }

    /// <summary>
    /// Container logs, or null when not loaded.
    /// </summary>
    public string? Logs { get; set; }

    /// <summary>
    /// Remembers that the emulator is online.
    /// </summary>
    public void SetOnline(string? runningImage)
    {
        Online = true;
        RunningImage = runningImage;
    }

    /// <summary>
    /// Remembers that the emulator is offline.
    /// </summary>
    public void SetOffline()
    {
        Online = false;
        RunningImage = null;
        LiveState = null;
        Logs = null;
    }

    /// <summary>
    /// Discards live data and logs, after a deploy or reset changed them.
    /// An offline status is discarded too: something has just talked to the emulator.
    /// </summary>
    public void InvalidateData()
    {
        if (Online is false)
            Online = null;

        LiveState = null;
        Logs = null;
    }

    /// <summary>
    /// Discards everything that was loaded, after the container changed.
    /// </summary>
    public void Invalidate()
    {
        Online = null;
        RunningImage = null;
        Images = null;
        InvalidateData();
    }
}
