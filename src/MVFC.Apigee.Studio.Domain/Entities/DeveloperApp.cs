namespace MVFC.Apigee.Studio.Domain.Entities;

/// <summary>
/// Represents an Apigee Developer App in the emulator.
/// </summary>
/// <param name="Name">The unique name of the application.</param>
/// <param name="DisplayName">The user-friendly name of the application.</param>
/// <param name="DeveloperId">The unique identifier of the developer (often email).</param>
/// <param name="DeveloperEmail">The email address of the developer.</param>
/// <param name="ApiProducts">The list of API products associated with the app.</param>
/// <param name="AppId">The unique ID assigned by the emulator/Apigee.</param>
/// <param name="CallbackUrl">The callback URL for the application.</param>
/// <param name="ExpiryType">The expiration policy (e.g., 'never').</param>
/// <param name="Status">The current status of the app (e.g., 'approved').</param>
/// <param name="Credentials">The list of credentials (keys/secrets) for the app.</param>
public sealed record DeveloperApp(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("developerId")] string DeveloperId,
    [property: JsonPropertyName("developerEmail")] string DeveloperEmail,
    [property: JsonPropertyName("apiProducts")] IReadOnlyList<string> ApiProducts,
    [property: JsonPropertyName("appId")] string? AppId = null,
    [property: JsonPropertyName("callbackUrl")] string CallbackUrl = "",
    [property: JsonPropertyName("expiryType")] string ExpiryType = "never",
    [property: JsonPropertyName("status")] string Status = "approved",
    [property: JsonPropertyName("credentials")] IReadOnlyList<AppCredential>? Credentials = null)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DeveloperApp"/> record with default values.
    /// </summary>
    public DeveloperApp() : this("", "", "", "", [], null, "", "never", "approved", []) { }

    /// <summary>
    /// Matches a local app definition against live apps from the emulator.
    /// Prefers an exact <paramref name="appId"/>, then <paramref name="name"/> + developer, then the name alone when a
    /// single app has it. The emulator does not tell the developer of an app: that is unknown, not a different developer.
    /// </summary>
    /// <param name="liveApps">Apps of the emulator.</param>
    /// <param name="appId">Local app ID, which changes when the emulator is recreated.</param>
    /// <param name="name">Local app name.</param>
    /// <param name="developerEmail">Local developer email.</param>
    /// <param name="developerId">Local developer ID.</param>
    /// <param name="match">The live app, when the result is <see cref="AppMatchStatus.Matched"/>.</param>
    /// <param name="isNameShared">Another local app has the same name, so the name alone does not identify this one.</param>
    public static AppMatchStatus Match(
        IReadOnlyList<DeveloperApp> liveApps,
        string? appId,
        string? name,
        string? developerEmail,
        string? developerId,
        out DeveloperApp? match,
        bool isNameShared = false)
    {
        match = null;

        if (!string.IsNullOrWhiteSpace(appId))
        {
            var byId = liveApps.Where(l => string.Equals(l.AppId, appId, StringComparison.Ordinal)).ToList();
            if (byId.Count > 1)
                return AppMatchStatus.Ambiguous;

            if (byId.Count == 1 && IsSameDeveloper(byId[0], developerEmail, developerId) != false)
            {
                match = byId[0];
                return AppMatchStatus.Matched;
            }
        }

        if (string.IsNullOrWhiteSpace(name))
            return AppMatchStatus.NotFound;

        var candidates = liveApps
            .Where(l => string.Equals(l.Name, name, StringComparison.Ordinal))
            .Select(l => (App: l, SameDeveloper: IsSameDeveloper(l, developerEmail, developerId)))
            .Where(c => c.SameDeveloper != false)
            .ToList();
        var isDeveloperKnown = candidates.Exists(c => c.SameDeveloper == true);
        if (isDeveloperKnown)
            candidates.RemoveAll(c => c.SameDeveloper != true);

        if (candidates.Count == 0)
            return AppMatchStatus.NotFound;

        if (candidates.Count > 1 || (isNameShared && !isDeveloperKnown))
            return AppMatchStatus.Ambiguous;

        match = candidates[0].App;
        return AppMatchStatus.Matched;
    }

    /// <summary>
    /// Compares the developers. Null when one of the sides does not have it.
    /// </summary>
    private static bool? IsSameDeveloper(DeveloperApp live, string? developerEmail, string? developerId)
    {
        // Either field may hold the email or the ID.
        string?[] local = [developerEmail, developerId];
        string?[] remote = [live.DeveloperEmail, live.DeveloperId];
        if (local.All(string.IsNullOrWhiteSpace) || remote.All(string.IsNullOrWhiteSpace))
            return null;

        return local.Any(l => !string.IsNullOrWhiteSpace(l) && remote.Contains(l, StringComparer.OrdinalIgnoreCase));
    }
}
