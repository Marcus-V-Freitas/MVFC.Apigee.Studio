using MVFC.Apigee.Studio.Blazor.Components.Pages;

namespace MVFC.Apigee.Studio.Tests;

/// <summary>
/// HTTP Client page filled in through the session, as when the user returns to it.
/// </summary>
internal sealed class ApiClientHarness : ApiClient
{
    public Task OpenAsync() => OnInitializedAsync();
}
