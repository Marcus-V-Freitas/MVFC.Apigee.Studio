using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MVFC.Apigee.Studio.Blazor.Desktop;

/// <summary>
/// Runs the Studio as a desktop application: opens the browser and ends with its last tab.
/// </summary>
internal static class DesktopMode
{
    internal const string EnabledKey = "Desktop:Enabled";

    private static readonly string[] AddressKeys = ["urls", "http_ports", "https_ports"];

    /// <summary>
    /// Published with <c>DesktopPublish=true</c>.
    /// </summary>
    public static bool IsDesktopBuild { get; } = AppContext.TryGetSwitch("MVFC.Apigee.Studio.Desktop", out var isDesktop) && isDesktop;

    public static bool IsEnabled(IConfiguration configuration, bool isDesktopBuild) =>
        configuration.GetValue(EnabledKey, isDesktopBuild);

    public static async Task<DesktopInstance?> AcquireInstanceAsync()
    {
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(2) };
        return await DesktopInstance.AcquireAsync(UserSettings.DataFolder, client, OpenBrowser, TimeProvider.System);
    }

    public static void AddDesktop(this WebApplicationBuilder builder)
    {
        // Any free port, only on this machine.
        if (!HasAddress(builder.Configuration))
            builder.WebHost.UseUrls(new UriBuilder(Uri.UriSchemeHttp, IPAddress.Loopback.ToString(), 0).ToString());

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<CircuitHandler, DesktopCircuitHandler>();
    }

    public static void UseDesktop(this WebApplication app, DesktopInstance instance, string dataFolder, Action<string> openBrowser)
    {
        app.MapGet(DesktopInstance.HealthPath, () => DesktopInstance.HealthResponse);
        app.Lifetime.ApplicationStopping.Register(instance.Withdraw);
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            var address = BrowserAddress(app.Urls);
            app.Logger.LogDesktopStarted(address);
            try
            {
                instance.Publish(address);
                openBrowser(address);
            }
            catch (Exception ex)
            {
                app.Logger.LogBrowserFailed(ex, address);
                DesktopStartupLog.Write(dataFolder, $"Não foi possível abrir o navegador em {address}{Environment.NewLine}{ex}");
            }
        });
    }

    public static void OpenBrowser(string address) =>
        Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    /// <summary>
    /// Gets an address the browser can open: a server that listens on every interface reports <c>0.0.0.0</c> or <c>[::]</c>.
    /// </summary>
    internal static string BrowserAddress(IEnumerable<string> urls)
    {
        var address = urls.Select(BindingAddress.Parse).OrderBy(a => string.Equals(a.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)).First();
        var host = address.Host is "0.0.0.0" or "[::]" or "*" or "+" ? "localhost" : address.Host;
        return $"{address.Scheme}://{host}:{address.Port.ToString(CultureInfo.InvariantCulture)}";
    }

    private static bool HasAddress(ConfigurationManager configuration) =>
        AddressKeys.Any(key => !string.IsNullOrWhiteSpace(configuration[key]))
        || configuration.GetSection("Kestrel:Endpoints").GetChildren().Any();
}
