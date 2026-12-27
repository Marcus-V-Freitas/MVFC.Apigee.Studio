using Microsoft.AspNetCore.DataProtection;
using MVFC.Apigee.Studio.Blazor.Desktop;

/// <summary>
/// Entry point for the MVFC.Apigee.Studio Blazor application.
/// Configures services, middleware, and application pipeline.
/// </summary>
if (DesktopMode.IsDesktopBuild)
    AppDomain.CurrentDomain.UnhandledException += (_, e) => DesktopStartupLog.Write(UserSettings.DataFolder, e.ExceptionObject);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // A shortcut may start the application from any folder.
    ContentRootPath = DesktopMode.IsDesktopBuild ? AppContext.BaseDirectory : null,
});

builder.Services.AddSingleton(new UserSettings(builder.Configuration, UserSettings.DataFolder));

var isDesktop = DesktopMode.IsEnabled(builder.Configuration, DesktopMode.IsDesktopBuild);
using var instance = isDesktop ? await DesktopMode.AcquireInstanceAsync() : null;
if (isDesktop && instance is null)
    return;

if (isDesktop)
    builder.AddDesktop();

/// <summary>
/// Adds Blazor server-side components and infrastructure services.
/// </summary>
builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents()
                .AddHubOptions(options => options.MaximumReceiveMessageSize = 10 * 1024 * 1024);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddDataProtection().SetApplicationName("MVFC.Apigee.Studio"); // Otherwise moving the app folder would lose the saved variables.
builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

/// <summary>
/// Configures a named HttpClient ("EmulatorRuntime") for reverse proxy to the emulator runtime (default: http://localhost:8998).
/// </summary>
var runtimeUrl = builder.Configuration["EmulatorRuntime:BaseUrl"] ?? new UriBuilder(Uri.UriSchemeHttp, "localhost", 8998).ToString();
builder.Services.AddHttpClient("EmulatorRuntime", client =>
{
    client.BaseAddress = new Uri(runtimeUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHttpClient("ApiClient", client =>
    client.Timeout = TimeSpan.FromSeconds(60)).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
    })
    .RemoveAllLoggers(); // The URL may carry a secret.

/// <summary>
/// Registers application use cases for dependency injection.
/// </summary>
builder.Services.AddTransient<CreateWorkspaceUseCase>();
builder.Services.AddTransient<DeployToEmulatorUseCase>();
builder.Services.AddTransient<GeneratePolicyUseCase>();
builder.Services.AddTransient<RenamePolicyUseCase>();
builder.Services.AddTransient<SyncTestAppsUseCase>();
builder.Services.AddTransient<WaitForEmulatorUseCase>();

/// <summary>
/// Registers UI and linting services for dependency injection.
/// </summary>
builder.Services.AddScoped<ToastService>();
builder.Services.AddScoped<EditorStateService>();
builder.Services.AddScoped<SessionStateService>();

/// <summary>
/// Registers the proxy trace service as a singleton to persist across middleware requests.
/// </summary>
builder.Services.AddSingleton<IProxyTraceService, ProxyTraceService>();

/// <summary>
/// Registers the Emulator page data as a singleton so it survives browser reloads.
/// </summary>
builder.Services.AddSingleton<EmulatorViewCache>();

var app = builder.Build();

/// <summary>
/// Configures error handling for non-development environments.
/// </summary>
if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");

// The browser checks for a newer file before using its copy. Without it, an update of the Studio kept showing old styles.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
});
app.UseAntiforgery();


/// <summary>
/// Maps the root Blazor component and enables interactive server render mode.
/// </summary>
app.MapRazorComponents<MVFC.Apigee.Studio.Blazor.Components.App>().AddInteractiveServerRenderMode();

if (instance is not null)
    app.UseDesktop(instance, UserSettings.DataFolder, DesktopMode.OpenBrowser);

await app.RunAsync();
