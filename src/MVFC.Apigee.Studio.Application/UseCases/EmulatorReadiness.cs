namespace MVFC.Apigee.Studio.Application.UseCases;

/// <summary>
/// Outcome of waiting for the Apigee Emulator to become ready.
/// </summary>
public enum EmulatorReadiness
{
    /// <summary>
    /// The emulator answered health checks and is ready to accept deployments.
    /// </summary>
    Ready,

    /// <summary>
    /// The emulator container stopped before becoming ready.
    /// </summary>
    ContainerExited,

    /// <summary>
    /// The timeout elapsed before the emulator became ready.
    /// </summary>
    TimedOut,
}
