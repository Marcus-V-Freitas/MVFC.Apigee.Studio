namespace MVFC.Apigee.Studio.Domain.Enums;

/// <summary>
/// Distinguishes normal apigeelint findings from optional tool unavailability or technical execution failures.
/// </summary>
public enum ApigeeLintStatus
{
    /// <summary>
    /// Normal linting result produced for a bundle file.
    /// </summary>
    Finding,

    /// <summary>
    /// The optional apigeelint CLI is not installed or could not be found in PATH.
    /// </summary>
    ToolUnavailable,

    /// <summary>
    /// The apigeelint CLI timed out, returned invalid output, or failed technically before finishing.
    /// </summary>
    ExecutionFailed,
}
