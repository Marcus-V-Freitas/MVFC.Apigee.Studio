using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace MVFC.Apigee.Studio.Tests;

public sealed class DeploymentPanelTests
{
    private const string PreviewTitle = "Análise Pré-Implantação";

    [Fact]
    public async Task Preview_WhenFilesChangeWhileItIsOpen_ClosesAndWarns()
    {
        var html = await RunAsync(async (host, toasts) =>
        {
            await host.Panel!.DeployFull();
            host.Refresh(filesChanged: false);
            toasts.Should().BeEmpty();
        });
        html.Should().Contain(PreviewTitle);

        html = await RunAsync(async (host, toasts) =>
        {
            await host.Panel!.DeployFull();
            host.Refresh(filesChanged: true);
            toasts.Should().ContainSingle();
        });
        html.Should().NotContain(PreviewTitle);
    }

    [Fact]
    public async Task Preview_WhenFilesChangeDuringTheAnalysis_DoesNotOpen()
    {
        var analysis = new TaskCompletionSource<IList<ApigeeLintResult>>(TaskCreationOptions.RunContinuationsAsynchronously);

        var html = await RunAsync(async (host, toasts) =>
        {
            var deploy = host.Panel!.DeployFull();
            host.Refresh(filesChanged: true);
            analysis.SetResult([]);
            await deploy;
            host.Refresh(filesChanged: false);
            toasts.Should().ContainSingle();
        }, analysis.Task);

        html.Should().NotContain(PreviewTitle);
    }

    private static async Task<string> RunAsync(Func<DeploymentPanelHost, List<ToastMessage>, Task> steps, Task<IList<ApigeeLintResult>>? analysis = null)
    {
        using var temp = new TempWorkspace();
        var emulator = Substitute.For<IApigeeEmulatorClient>();
        var lint = Substitute.For<IApigeeLintRunner>();
        lint.RunLintAsync(Arg.Any<ApigeeWorkspace>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(analysis ?? Task.FromResult<IList<ApigeeLintResult>>([]));
        var toast = new ToastService();
        var toasts = new List<ToastMessage>();
        toast.OnShow += toasts.Add;

        await using var services = new ServiceCollection()
            .AddSingleton(new DeployToEmulatorUseCase(
                emulator, temp.Repository, new BundleSnapshotRepository(), lint, new BundleLinter(),
                new SyncTestAppsUseCase(emulator, temp.Repository), NullLogger<DeployToEmulatorUseCase>.Instance))
            .AddSingleton(new EmulatorViewCache())
            .AddSingleton(toast)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            DeploymentPanelHost? host = null;
            var root = await renderer.RenderComponentAsync<DeploymentPanelHost>(ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(DeploymentPanelHost.Workspace)] = temp.Workspace,
                [nameof(DeploymentPanelHost.OnCreated)] = (Action<DeploymentPanelHost>)(created => host = created),
            }));
            await steps(host!, toasts);
            return WebUtility.HtmlDecode(root.ToHtmlString());
        });
    }
}
