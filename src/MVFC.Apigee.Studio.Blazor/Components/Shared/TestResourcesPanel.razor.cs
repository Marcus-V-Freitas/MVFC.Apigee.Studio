namespace MVFC.Apigee.Studio.Blazor.Components.Shared;

/// <summary>
/// Panel for managing test resources like API Products, Developers, and Developer Apps.
/// Provides functionality to sync resources with the emulator and manage local test data.
/// </summary>
public partial class TestResourcesPanel
{
    /// <summary>
    /// The current active workspace.
    /// </summary>
    [Parameter] public ApigeeWorkspace? Workspace { get; set; }

    /// <summary>
    /// Changes whenever workspace files change; the resources are reloaded only then.
    /// </summary>
    [Parameter] public int ContentVersion { get; set; }

    private (ApigeeWorkspace? Workspace, int Version)? _loaded;

    /// <summary>
    /// Event callback triggered when resources are modified and saved.
    /// </summary>
    [Parameter] public EventCallback OnResourcesChanged { get; set; }

    [Inject] private EditorStateService EditorService { get; set; } = default!;
    [Inject] private Services.ToastService ToastService { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private IApigeeEmulatorClient EmulatorClient { get; set; } = default!;
    [Inject] private SyncTestAppsUseCase SyncTestApps { get; set; } = default!;
    [Inject] private EmulatorViewCache EmulatorCache { get; set; } = default!;

    private TestResources Resources { get; set; } = new([], [], []);
    private bool Loading { get; set; } = true;
    private ResourceTab ActiveTab { get; set; } = ResourceTab.Products;

    // --- Modal State ---
    private bool ShowProductModal { get; set; }
    private ApiProduct? EditingProduct { get; set; }
    private string ProductName { get; set; } = "";
    private string ProductDisplayName { get; set; } = "";

    private bool ShowDeveloperModal { get; set; }
    private Developer? EditingDeveloper { get; set; }
    private string DeveloperEmail { get; set; } = "";
    private string DeveloperFirstName { get; set; } = "";
    private string DeveloperLastName { get; set; } = "";

    private bool ShowAppModal { get; set; }
    private bool ShowDevDropdown { get; set; }
    private DeveloperApp? EditingApp { get; set; }
    private string AppName { get; set; } = "";
    private string AppDeveloperEmail { get; set; } = "";
    private List<string> SelectedProducts { get; set; } = [];
    private List<string> SelectedProxies { get; set; } = [];

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (Workspace != null && _loaded != (Workspace, ContentVersion))
        {
            _loaded = (Workspace, ContentVersion);
            await LoadResources();
        }
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("initLucide");
        }
        catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
        {
            // Ignore JS interop failures when circuit is disconnected or cancelled.
        }
    }

    /// <summary>
    /// Loads test resources from the workspace's test directory.
    /// </summary>
    private async Task LoadResources()
    {
        if (Workspace == null)
        {
            return;
        }

        Loading = true;
        try
        {
            Resources = await WorkspaceRepository.GetTestResourcesAsync(Workspace);
        }
        finally
        {
            Loading = false;
        }
    }

    /// <summary>
    /// Saves the current state of test resources to the workspace and notifies other components.
    /// </summary>
    /// <returns>True if the resources were saved; otherwise, false (the user is notified and local changes are undone).</returns>
    private async Task<bool> SaveResources()
    {
        if (Workspace == null)
        {
            return false;
        }

        try
        {
            await WorkspaceRepository.SaveTestResourcesAsync(Workspace, Resources);

            // Sync open editor tabs with exactly what was written to disk
            var testDir = Path.Combine(Workspace.RootPath, "test");
            foreach (var fileName in new[] { "products.json", "developers.json", "developerapps.json" })
            {
                var path = Path.Combine(testDir, fileName);
                EditorService.SyncTabContent(path, await WorkspaceRepository.ReadFileAsync(path));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ToastService.ShowError($"Erro ao salvar recursos de teste: {ex.Message}");
            await LoadResources();
            return false;
        }

        await OnResourcesChanged.InvokeAsync();
        StateHasChanged();
        return true;
    }

    /// <summary>
    /// Internal tabs for the resource panel.
    /// </summary>
    private enum ResourceTab { Products, Developers, Apps }

    // --- Actions ---

    /// <summary>
    /// Opens the modal to add a new API Product.
    /// </summary>
    private void AddProduct()
    {
        EditingProduct = null;
        ProductName = "";
        ProductDisplayName = "";
        SelectedProxies = [.. WorkspaceRepository.ListApiProxies(Workspace!)];
        ShowProductModal = true;
    }

    /// <summary>
    /// Opens the modal to edit an existing API Product.
    /// </summary>
    /// <param name="prod">The product to edit.</param>
    private void EditProduct(ApiProduct prod)
    {
        EditingProduct = prod;
        ProductName = prod.Name;
        ProductDisplayName = prod.DisplayName;
        SelectedProxies = prod.Proxies?.ToList() ?? [];
        ShowProductModal = true;
    }

    /// <summary>
    /// Toggles the selection state of an API Proxy for the current product being edited.
    /// </summary>
    /// <param name="proxyName">The name of the proxy.</param>
    private void ToggleProxy(string proxyName)
    {
        if (!SelectedProxies.Remove(proxyName))
        {
            SelectedProxies.Add(proxyName);
        }
    }

    /// <summary>
    /// Saves the product currently being edited to the local resource state.
    /// </summary>
    private async Task SaveProduct()
    {
        if (string.IsNullOrWhiteSpace(ProductName))
        {
            return;
        }

        var displayName = string.IsNullOrWhiteSpace(ProductDisplayName) ? ProductName : ProductDisplayName;
        if (!string.Equals(ProductName, EditingProduct?.Name, StringComparison.Ordinal) &&
            Resources.Products.Any(p => string.Equals(p.Name, ProductName, StringComparison.Ordinal)))
        {
            ToastService.ShowError($"Já existe um produto chamado '{ProductName}'.");
            return;
        }

        var newProduct = BuildProduct(displayName);

        if (EditingProduct != null)
        {
            Resources = Resources with
            {
                Products = [.. Resources.Products.Select(p => string.Equals(p.Name, EditingProduct.Name, StringComparison.Ordinal) ? newProduct : p)],
            };
        }
        else
        {
            Resources = Resources with { Products = [.. Resources.Products, newProduct] };
        }

        if (!await SaveResources()) return;
        ShowProductModal = false;
        ToastService.ShowSuccess($"Produto '{ProductName}' salvo com sucesso.");
    }

    /// <summary>
    /// Removes an API Product from the local resource state.
    /// </summary>
    /// <param name="prod">The product to delete.</param>
    private async Task DeleteProduct(ApiProduct prod)
    {
        Resources = Resources with
        {
            Products = [.. Resources.Products.Where(p => p != prod)],
        };
        if (!await SaveResources()) return;
        ToastService.ShowInfo($"Produto '{prod.Name}' removido.");
    }

    /// <summary>
    /// Opens the modal to add a new Developer.
    /// </summary>
    private void AddDeveloper()
    {
        EditingDeveloper = null;
        DeveloperEmail = "";
        DeveloperFirstName = "";
        DeveloperLastName = "";
        ShowDeveloperModal = true;
    }

    /// <summary>
    /// Opens the modal to edit an existing Developer.
    /// </summary>
    /// <param name="dev">The developer to edit.</param>
    private void EditDeveloper(Developer dev)
    {
        EditingDeveloper = dev;
        DeveloperEmail = dev.Email;
        DeveloperFirstName = dev.FirstName;
        DeveloperLastName = dev.LastName;
        ShowDeveloperModal = true;
    }

    /// <summary>
    /// Saves the developer currently being edited to the local resource state.
    /// </summary>
    private async Task SaveDeveloper()
    {
        if (string.IsNullOrWhiteSpace(DeveloperEmail))
        {
            return;
        }

        if (!string.Equals(DeveloperEmail, EditingDeveloper?.Email, StringComparison.OrdinalIgnoreCase) &&
            Resources.Developers.Any(d => string.Equals(d.Email, DeveloperEmail, StringComparison.OrdinalIgnoreCase)))
        {
            ToastService.ShowError($"Já existe um desenvolvedor com o e-mail '{DeveloperEmail}'.");
            return;
        }

        var newDev = BuildDeveloper();

        if (EditingDeveloper != null)
        {
            Resources = Resources with
            {
                Developers = [.. Resources.Developers.Select(d => string.Equals(d.Email, EditingDeveloper.Email, StringComparison.Ordinal) ? newDev : d)],
            };
        }
        else
        {
            Resources = Resources with { Developers = [.. Resources.Developers, newDev] };
        }

        if (!await SaveResources()) return;
        ShowDeveloperModal = false;
        ToastService.ShowSuccess($"Desenvolvedor '{DeveloperEmail}' salvo.");
    }

    /// <summary>
    /// Removes a Developer from the local resource state.
    /// </summary>
    /// <param name="dev">The developer to delete.</param>
    private async Task DeleteDeveloper(Developer dev)
    {
        Resources = Resources with
        {
            Developers = [.. Resources.Developers.Where(d => d != dev)],
        };
        if (!await SaveResources()) return;
        ToastService.ShowInfo($"Desenvolvedor '{dev.Email}' removido.");
    }

    /// <summary>
    /// Toggles the visibility of the developer selection dropdown in the App modal.
    /// </summary>
    private async Task ToggleDevDropdown()
    {
        ShowDevDropdown = !ShowDevDropdown;
        if (ShowDevDropdown)
        {
            await Task.Yield();
            try
            {
                await JSRuntime.InvokeVoidAsync("initLucide");
            }
            catch (Exception ex) when (ex is JSDisconnectedException or JSException or TaskCanceledException)
            {
                // Ignore JS interop failures when circuit is disconnected or cancelled.
            }
        }
    }

    /// <summary>
    /// Selects a developer from the custom dropdown.
    /// </summary>
    /// <param name="email">The email of the selected developer.</param>
    private async Task SelectDeveloper(string email)
    {
        AppDeveloperEmail = email;
        ShowDevDropdown = false;
        StateHasChanged();
        await Task.Yield();
    }

    /// <summary>
    /// Opens the modal to add a new Developer App.
    /// </summary>
    private void AddApp()
    {
        EditingApp = null;
        AppName = "";
        AppDeveloperEmail = Resources.Developers.Count > 0 ? Resources.Developers[0].Email : "";
        SelectedProducts = [];
        ShowDevDropdown = false;
        ShowAppModal = true;
    }

    /// <summary>
    /// Opens the modal to edit an existing Developer App.
    /// </summary>
    /// <param name="app">The app to edit.</param>
    private void EditApp(DeveloperApp app)
    {
        EditingApp = app;
        AppName = app.Name;
        AppDeveloperEmail = AppOwnerEmail(app);
        SelectedProducts = [.. app.ApiProducts];
        ShowDevDropdown = false;
        ShowAppModal = true;
    }

    // The builders below start from the record being edited to keep the fields the forms do not show
    // (quota, environments, attributes, credentials, callback URL...).

    private ApiProduct BuildProduct(string displayName)
    {
        var original = EditingProduct ?? new ApiProduct(ProductName, displayName, "Test Product", "auto", ["local"], []);
        return original with { Name = ProductName, DisplayName = displayName, Proxies = [.. SelectedProxies] };
    }

    private Developer BuildDeveloper()
    {
        var original = EditingDeveloper ?? new Developer(DeveloperEmail, "", "", DeveloperEmail);
        var emailChanged = !string.Equals(DeveloperEmail, original.Email, StringComparison.Ordinal);
        return original with
        {
            Email = DeveloperEmail,
            FirstName = DeveloperFirstName,
            LastName = DeveloperLastName,
            UserName = emailChanged ? DeveloperEmail : original.UserName,
        };
    }

    private DeveloperApp BuildApp()
    {
        var original = EditingApp ?? new DeveloperApp(AppName, AppName, AppDeveloperEmail, AppDeveloperEmail, []);
        var nameChanged = !string.Equals(AppName, original.Name, StringComparison.Ordinal);
        var ownerChanged = !string.Equals(AppDeveloperEmail, AppOwnerEmail(original), StringComparison.Ordinal);
        return original with
        {
            Name = AppName,
            DisplayName = nameChanged ? AppName : original.DisplayName,
            DeveloperId = ownerChanged ? AppDeveloperEmail : original.DeveloperId,
            DeveloperEmail = AppDeveloperEmail,
            ApiProducts = [.. SelectedProducts],
        };
    }

    private static string AppOwnerEmail(DeveloperApp app) =>
        string.IsNullOrWhiteSpace(app.DeveloperEmail) ? app.DeveloperId : app.DeveloperEmail;

    /// <summary>
    /// Toggles the selection state of an API Product for the current app being edited.
    /// </summary>
    /// <param name="productName">The name of the product.</param>
    private void ToggleProduct(string productName)
    {
        if (!SelectedProducts.Remove(productName))
        {
            SelectedProducts.Add(productName);
        }
    }

    /// <summary>
    /// Saves the developer app currently being edited to the local resource state.
    /// </summary>
    private async Task SaveApp()
    {
        if (string.IsNullOrWhiteSpace(AppName) ||
            string.IsNullOrWhiteSpace(AppDeveloperEmail))
        {
            return;
        }

        if (!string.Equals(AppName, EditingApp?.Name, StringComparison.Ordinal) &&
            Resources.Apps.Any(a => string.Equals(a.Name, AppName, StringComparison.Ordinal)))
        {
            ToastService.ShowError($"Já existe um app chamado '{AppName}'.");
            return;
        }

        var newApp = BuildApp();

        if (EditingApp != null)
        {
            Resources = Resources with
            {
                Apps = [.. Resources.Apps.Select(a => string.Equals(a.Name, EditingApp.Name, StringComparison.Ordinal) ? newApp : a)],
            };
        }
        else
        {
            Resources = Resources with { Apps = [.. Resources.Apps, newApp] };
        }

        if (!await SaveResources()) return;
        ShowAppModal = false;
        ToastService.ShowSuccess($"App '{AppName}' salvo.");
        await SyncCredentialsAsync(publish: true);
    }

    /// <summary>
    /// Synchronizes app credentials from the live emulator environment.
    /// </summary>
    private Task SyncCredentials() => SyncCredentialsAsync(publish: false);

    /// <summary>
    /// Brings the most recent credentials generated by the emulator into the workspace apps.
    /// </summary>
    /// <param name="publish">True to send the test resources first, so the emulator generates the credentials.</param>
    private async Task SyncCredentialsAsync(bool publish)
    {
        if (Workspace is null) return;

        Loading = true;
        StateHasChanged();
        try
        {
            if (publish)
            {
                if (!await EmulatorClient.IsAliveAsync())
                {
                    ToastService.ShowInfo("Emulador offline: as chaves serão sincronizadas no próximo deploy.");
                    return;
                }

                await SyncTestApps.PublishAsync(Workspace);
                EmulatorCache.InvalidateData();
            }

            if (await SyncTestApps.SyncAsync(Workspace) == 0)
            {
                ToastService.ShowWarning("Nenhuma chave encontrada no emulador. Faça o deploy primeiro.");
                return;
            }

            var path = Path.Combine(Workspace.RootPath, "test", "developerapps.json");
            EditorService.SyncTabContent(path, await WorkspaceRepository.ReadFileAsync(path));
            await LoadResources();
            await OnResourcesChanged.InvokeAsync();
            ToastService.ShowSuccess("Credenciais sincronizadas com o emulador!");
        }
        catch (Exception ex)
        {
            ToastService.ShowError($"Erro ao sincronizar: {ex.Message}");
        }
        finally
        {
            Loading = false;
        }
    }

    /// <summary>
    /// Removes a Developer App from the local resource state.
    /// </summary>
    /// <param name="app">The app to delete.</param>
    private async Task DeleteApp(DeveloperApp app)
    {
        Resources = Resources with
        {
            Apps = [.. Resources.Apps.Where(a => a != app)],
        };
        if (!await SaveResources()) return;
        ToastService.ShowInfo($"App '{app.Name}' removido.");
    }
}
