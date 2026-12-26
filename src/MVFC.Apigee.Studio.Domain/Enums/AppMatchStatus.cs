namespace MVFC.Apigee.Studio.Domain.Enums;

/// <summary>
/// Result of matching a local <see cref="DeveloperApp"/> definition against live apps from the emulator.
/// </summary>
public enum AppMatchStatus
{
    /// <summary>
    /// No matching live app was found.
    /// </summary>
    NotFound,

    /// <summary>
    /// Exactly one live app matched unambiguously.
    /// </summary>
    Matched,

    /// <summary>
    /// Multiple live apps matched; updating automatically would risk assigning the wrong credentials.
    /// </summary>
    Ambiguous,
}
