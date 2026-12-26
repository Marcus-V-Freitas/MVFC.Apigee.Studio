namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Data read from the emulator and shown in the live state viewer.
/// </summary>
public sealed record EmulatorLiveState(
    JsonNode? Deployments,
    JsonArray? Analytics,
    JsonArray? Products,
    JsonArray? Developers,
    JsonArray? Maps);
