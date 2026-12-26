namespace MVFC.Apigee.Studio.Blazor.Components.Pages;

/// <summary>
/// Blazor page component for managing the Apigee Emulator lifecycle and deployments.
/// Allows the user to check emulator status, start/stop the Docker container, list available images,
/// and deploy bundles to a selected environment.
/// </summary>
public partial class Emulator : ComponentBase, IDisposable
{
    private bool _disposed;

    /// <summary>
    /// Cancels the wait for the emulator to become ready, when one is in progress.
    /// </summary>
    private Action? _cancelWait;

    /// <summary>
    /// Indicates if the emulator is alive (reachable and running).
    /// </summary>
    private bool _alive;

    /// <summary>
    /// Indicates if the emulator status is currently being checked.
    /// </summary>
    private bool _checking;

    /// <summary>
    /// The base URL of the Apigee Emulator.
    /// </summary>
    private string _baseUrl = new UriBuilder(Uri.UriSchemeHttp, "localhost", 8080).ToString();

    /// <summary>
    /// Stores the last error message encountered when checking emulator status.
    /// </summary>
    private string? _statusError;

    /// <summary>
    /// Path to the ZIP bundle to deploy.
    /// </summary>
    private string ZipPath
    {
        get => EmulatorCache.ZipPath;
        set => EmulatorCache.ZipPath = value;
    }

    /// <summary>
    /// Target environment for deployment (e.g., "local").
    /// </summary>
    private string DeployEnvironment
    {
        get => EmulatorCache.DeployEnvironment;
        set => EmulatorCache.DeployEnvironment = value;
    }

    /// <summary>
    /// Indicates if a deployment is currently in progress.
    /// </summary>
    private bool _deploying;

    /// <summary>
    /// Message displayed to the user about deployment status.
    /// </summary>
    private string _message = string.Empty;

    /// <summary>
    /// Indicates if the last deployment message is an error.
    /// </summary>
    private bool _isError;

    /// <summary>
    /// The Docker image currently selected for the emulator.
    /// </summary>
    private string Image
    {
        get => EmulatorCache.SelectedImage ?? string.Empty;
        set => EmulatorCache.SelectedImage = value;
    }

    /// <summary>
    /// List of available Docker images for the emulator.
    /// </summary>
    private List<string> _images = [];

    /// <summary>
    /// Indicates if a Docker operation (start/stop) is in progress.
    /// </summary>
    private bool _dockerBusy;

    /// <summary>
    /// Message displayed to the user about Docker operations.
    /// </summary>
    private string _dockerMessage = string.Empty;

    /// <summary>
    /// Indicates if the last Docker operation resulted in an error.
    /// </summary>
    private bool _dockerError;

    /// <summary>
    /// The Docker image currently running in the container.
    /// </summary>
    private string? _runningImage;

    /// <summary>
    /// Client for communicating with the Apigee Emulator.
    /// </summary>
    [Inject]
    public required IApigeeEmulatorClient EmulatorClient { get; set; }

    /// <summary>
    /// Use case that waits for the emulator to answer after a start.
    /// </summary>
    [Inject]
    public required WaitForEmulatorUseCase WaitForEmulator { get; set; }

    /// <summary>
    /// Application configuration provider.
    /// </summary>
    [Inject]
    public required IConfiguration Config { get; set; }

    /// <summary>
    /// What the Emulator page already loaded in this session.
    /// </summary>
    [Inject]
    public required EmulatorViewCache EmulatorCache { get; set; }

    /// <summary>
    /// Service for displaying toast notifications.
    /// </summary>
    [Inject]
    public required ToastService Toast { get; set; }

    /// <summary>
    /// Indicates if deployment actions should be disabled (when deploying or emulator is not alive).
    /// </summary>
    private bool DeployDisabled =>
        _deploying || !_alive;

    /// <summary>
    /// Returns the status text for the emulator to display in the UI.
    /// Shows "Verificando..." if checking, "Emulator online" if alive,
    /// or "Emulator offline" otherwise.
    /// </summary>
    /// <returns>Status text for the emulator.</returns>
    private string GetStatusText()
    {
        if (_checking)
            return "Verificando...";
        return _alive ? "Emulator online" : "Emulator offline";
    }

    /// <summary>
    /// Loads emulator configuration. Images and status are queried only when the app has not loaded them yet.
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        _baseUrl = Config["ApigeeEmulator:BaseUrl"] ?? new UriBuilder(Uri.UriSchemeHttp, "localhost", 8080).ToString();
        EmulatorCache.SelectedImage ??= Config["ApigeeEmulator:Image"] ?? "gcr.io/apigee-release/hybrid/apigee-emulator:latest";

        _images = [.. EmulatorCache.Images ?? []];
        _alive = EmulatorCache.Online is true;
        _runningImage = EmulatorCache.RunningImage;

        await Task.WhenAll(
            EmulatorCache.Online is null ? Check() : Task.CompletedTask,
            EmulatorCache.Images is null ? LoadImages() : Task.CompletedTask);
    }

    /// <summary>
    /// Loads the list of available Docker images for the emulator.
    /// </summary>
    private async Task LoadImages()
    {
        try
        {
            var list = await EmulatorClient.ListImagesAsync();
            _images = [.. list];
            EmulatorCache.Images = list;

            if (string.IsNullOrWhiteSpace(Image))
                Image = _images.FirstOrDefault(i => i.Contains("apigee", StringComparison.OrdinalIgnoreCase)) ?? "gcr.io/apigee-release/hybrid/apigee-emulator:latest";
        }
        catch (Exception ex)
        {
            _dockerMessage = "Não foi possível listar imagens: " + ex.Message;
            _dockerError = true;
        }
    }

    /// <summary>
    /// Starts the emulator Docker container with the selected image.
    /// </summary>
    private async Task StartContainer()
    {
        if (string.IsNullOrWhiteSpace(Image))
        {
            _dockerMessage = "Informe a imagem Docker.";
            _dockerError = true;
            return;
        }

        await RunDockerAsync("iniciar", async () =>
        {
            await EmulatorClient.StartContainerAsync(Image);
            return "\u2714 Container iniciado.";
        });
        await WaitUntilReadyAsync();
    }

    /// <summary>
    /// Stops the emulator Docker container.
    /// </summary>
    private async Task StopContainer()
    {
        await RunDockerAsync("parar", async () =>
        {
            await EmulatorClient.StopContainerAsync();
            return "\u2714 Container parado.";
        });
        await Check();
    }

    /// <summary>
    /// Restarts the emulator Docker container (Stops then Starts).
    /// </summary>
    private async Task RestartContainer()
    {
        await RunDockerAsync("reiniciar", async () =>
        {
            _dockerMessage = "Reiniciando...";
            await EmulatorClient.StopContainerAsync();
            await EmulatorClient.StartContainerAsync(Image);
            return "\u2714 Container reiniciado.";
        });
        await WaitUntilReadyAsync();
    }

    /// <summary>
    /// Runs a Docker operation, ending any wait for a previous start, and reports its result.
    /// </summary>
    /// <param name="verb">What the operation does, for the error message.</param>
    /// <param name="operation">The operation; returns the success message.</param>
    private async Task RunDockerAsync(string verb, Func<Task<string>> operation)
    {
        _cancelWait?.Invoke();
        _dockerBusy = true;
        _dockerMessage = string.Empty;
        _dockerError = false;
        try
        {
            _dockerMessage = await operation();
        }
        catch (Exception ex)
        {
            _dockerMessage = $"\u2718 Erro ao {verb}: " + ex.Message;
            _dockerError = true;
        }
        finally
        {
            _dockerBusy = false;
            EmulatorCache.Invalidate();
        }
    }

    /// <summary>
    /// Waits for the emulator to answer after a start. The buttons stay enabled so the user can stop it meanwhile.
    /// </summary>
    private async Task WaitUntilReadyAsync()
    {
        if (_dockerError || _disposed)
            return;

        var started = _dockerMessage;
        using var cts = new CancellationTokenSource();
        Action cancel = cts.Cancel;
        _cancelWait = cancel;
        _alive = false;
        _dockerMessage = started + " Aguardando o emulator ficar pronto...";
        StateHasChanged();

        try
        {
            var timeout = TimeSpan.FromSeconds(Config.GetValue("ApigeeEmulator:StartupTimeoutSeconds", 120));
            var readiness = await WaitForEmulator.ExecuteAsync(timeout, TimeSpan.FromSeconds(2), cts.Token);
            _dockerError = readiness != EmulatorReadiness.Ready;
            _dockerMessage = readiness switch
            {
                EmulatorReadiness.Ready => started + " Emulator pronto.",
                EmulatorReadiness.ContainerExited => "\u2718 O container encerrou durante a inicialização. Verifique a imagem e as portas.",
                _ => $"\u2718 O container está rodando, mas o emulator não respondeu em {timeout.TotalSeconds:0} s. Use Refresh para verificar de novo.",
            };
            await Check();
        }
        catch (OperationCanceledException)
        {
            // Another Docker operation started or the page was closed.
        }
        finally
        {
            if (_cancelWait == cancel)
                _cancelWait = null;
        }
    }

    /// <summary>
    /// Checks if the emulator is alive and updates the status.
    /// </summary>
    private async Task Check()
    {
        _checking = true;
        _statusError = null;

        try
        {
            _alive = await EmulatorClient.IsAliveAsync();
            if (_alive)
            {
                // Docker may take long to answer: show the status without waiting for it.
                EmulatorCache.SetOnline(runningImage: null);
                _checking = false;
                StateHasChanged();

                _runningImage = await EmulatorClient.GetRunningImageAsync();
                EmulatorCache.SetOnline(_runningImage);
            }
            else
            {
                _runningImage = null;
                EmulatorCache.SetOffline();
            }
        }
        catch (Exception ex)
        {
            _alive = false;
            _runningImage = null;
            EmulatorCache.SetOffline();
            _statusError = "Não foi possível conectar: " + ex.Message;
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>
    /// Resets the Apigee Emulator context.
    /// </summary>
    private async Task ResetEmulator()
    {
        _checking = true;
        _statusError = null;
        try
        {
            await EmulatorClient.ResetAsync();
            EmulatorCache.InvalidateData();
            Toast.ShowSuccess("Emulator resetado com sucesso.");
            await Check();
        }
        catch (Exception ex)
        {
            _statusError = "Erro no reset: " + ex.Message;
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>
    /// Deploys a bundle ZIP to the emulator in the selected environment.
    /// </summary>
    private async Task QuickDeploy()
    {
        if (string.IsNullOrWhiteSpace(ZipPath))
        {
            _message = "Informe o caminho do ZIP.";
            _isError = true;
            return;
        }

        _deploying = true;
        _message = string.Empty;
        _isError = false;

        try
        {
            await EmulatorClient.DeployBundleAsync(DeployEnvironment, ZipPath);
            _message = "\u2714 Deploy realizado com sucesso!";
        }
        catch (Exception ex)
        {
            _message = "\u2718 Erro: " + ex.Message;
            _isError = true;
        }
        finally
        {
            _deploying = false;
            EmulatorCache.InvalidateData();
        }
    }

    /// <summary>
    /// Ends any wait for the emulator to start.
    /// </summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Dispose pattern implementation.
    /// </summary>
    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
            _cancelWait?.Invoke();

        _disposed = true;
    }
}