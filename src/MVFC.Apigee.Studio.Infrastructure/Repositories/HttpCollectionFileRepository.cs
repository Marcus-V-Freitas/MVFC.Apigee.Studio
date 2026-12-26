namespace MVFC.Apigee.Studio.Infrastructure.Repositories;

/// <summary>
/// Stores the HTTP collections in a JSON file at the root of the workspaces.
/// A collection may have a file of its own in any folder: the main file then only has a link to it.
/// </summary>
public sealed class HttpCollectionFileRepository(IConfiguration config, IFolderBrowser folderBrowser) : IHttpCollectionRepository
{
    internal const string FileName = ".http-collections.json";
    internal const string CollectionExtension = ".http-collection.json";

    private const string NotACollection = "O arquivo não é uma coleção do Studio.";

    private static readonly SemaphoreSlim FileLock = new(1, 1);

    /// <summary>
    /// Same line endings on every system: the files may be shared through Git.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private string MainFile => Path.Combine(WorkspaceFileSystemRepository.ResolveWorkspacesRoot(config), FileName);

    /// <inheritdoc/>
    public Task<IReadOnlyList<RequestGroup>> GetAllAsync(CancellationToken ct = default) =>
        RunAsync((_, collections) => Task.FromResult(collections), ct);

    /// <inheritdoc/>
    public Task<IReadOnlyList<RequestGroup>> UpdateAsync(
        Func<IReadOnlyList<RequestGroup>, IReadOnlyList<RequestGroup>> change,
        CancellationToken ct = default) =>
        RunAsync((mainFile, before) => SaveAsync(mainFile, before, change(before), ct), ct);

    /// <inheritdoc/>
    public Task<IReadOnlyList<RequestGroup>> AddAsync(RequestGroup collection, string? folder, CancellationToken ct = default) =>
        RunAsync((mainFile, before) => SaveAsync(mainFile, before, [.. before, collection with { Location = NewFileIn(folder, collection.Name) }], ct), ct);

    /// <inheritdoc/>
    public Task<IReadOnlyList<RequestGroup>> MoveAsync(string collectionId, string? folder, CancellationToken ct = default) =>
        RunAsync(async (mainFile, before) =>
        {
            var collection = before.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException("A coleção não existe mais.");
            var oldFile = collection.Location;
            if (folder is null ? oldFile is null : oldFile is not null && PathComparer.Equals(Path.GetDirectoryName(oldFile), folderBrowser.Resolve(folder)))
                return before;

            var location = NewFileIn(folder, collection.Name);
            var after = await SaveAsync(mainFile, before, HttpCollectionEditor.Change(before, collectionId, c => c with { Location = location }), ct);
            if (oldFile is not null)
                TryDelete(oldFile);

            return after;
        }, ct);

    /// <inheritdoc/>
    public Task<IReadOnlyList<RequestGroup>> OpenAsync(string filePath, CancellationToken ct = default) =>
        RunAsync(async (mainFile, before) =>
        {
            var file = folderBrowser.Resolve(filePath);
            if (before.Any(c => c.Location is not null && PathComparer.Equals(c.Location, file)))
                throw new InvalidOperationException("Esta coleção já está na lista.");

            var opened = await LoadFileAsync(new StoredCollection(null, null, file, null, null), file, ct);
            if (opened.Error is not null)
                throw new InvalidOperationException(opened.Error);

            // Requests are found by ID: with two copies, saving in one of them would change the other.
            var ids = before.SelectMany(c => c.Requests.Select(r => r.Id).Append(c.Id)).ToHashSet(StringComparer.Ordinal);
            if (ids.Contains(opened.Id) || opened.Requests.Any(r => ids.Contains(r.Id)))
                throw new InvalidOperationException("Outra cópia desta coleção já está na lista.");

            return await SaveAsync(mainFile, before, [.. before, opened], ct);
        }, ct);

    private async Task<IReadOnlyList<RequestGroup>> RunAsync(
        Func<string, IReadOnlyList<RequestGroup>, Task<IReadOnlyList<RequestGroup>>> action,
        CancellationToken ct)
    {
        await FileLock.WaitAsync(ct);
        try
        {
            var mainFile = MainFile;
            return await action(mainFile, await LoadAsync(mainFile, ct));
        }
        finally
        {
            FileLock.Release();
        }
    }

    private static async Task<IReadOnlyList<RequestGroup>> LoadAsync(string mainFile, CancellationToken ct)
    {
        if (!File.Exists(mainFile))
            return [];

        List<StoredCollection> stored;
        try
        {
            stored = JsonSerializer.Deserialize<List<StoredCollection>>(await File.ReadAllTextAsync(mainFile, ct), JsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            // Treating it as empty would erase the user's requests on the next save.
            throw new InvalidOperationException($"O arquivo de coleções está inválido e não foi alterado: {mainFile}", ex);
        }

        var collections = new List<RequestGroup>(stored.Count);
        foreach (var (index, item) in stored.Index())
        {
            var entry = item with { Id = item.Id ?? $"collection-{index.ToString(CultureInfo.InvariantCulture)}" };
            collections.Add(entry.File is null
                ? ToCollection(entry)
                : await LoadFileAsync(entry, Path.GetFullPath(entry.File, Path.GetDirectoryName(mainFile)!), ct));
        }

        return collections;
    }

    /// <summary>
    /// Reads a collection with a file of its own. A missing drive or folder must not hide the other collections.
    /// </summary>
    private static async Task<RequestGroup> LoadFileAsync(StoredCollection link, string file, CancellationToken ct)
    {
        string error;
        try
        {
            var stored = JsonSerializer.Deserialize<StoredCollection>(await File.ReadAllTextAsync(file, ct), JsonOptions);
            if (stored is { Name: not null, Requests: not null, File: null })
                return ToCollection(stored with { Id = link.Id ?? stored.Id ?? Guid.NewGuid().ToString("N") }) with { Location = file };

            error = NotACollection;
        }
        catch (JsonException)
        {
            error = NotACollection;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            error = "Arquivo não encontrado.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Não foi possível ler o arquivo: " + ex.Message;
        }

        return new RequestGroup(link.Id ?? string.Empty, link.Name ?? Path.GetFileName(file), [], []) { Location = file, Error = error };
    }

    private static RequestGroup ToCollection(StoredCollection stored)
    {
        var id = stored.Id!;
        List<SavedHttpRequest> requests = [.. (stored.Requests ?? []).Select((r, index) => new SavedHttpRequest(
            r.Id ?? $"{id}-{index.ToString(CultureInfo.InvariantCulture)}",
            r.Name ?? string.Empty,
            FolderPath.Normalize(r.Folder),
            r.Method ?? "GET",
            r.Url ?? string.Empty,
            r.Headers ?? [],
            r.Body ?? string.Empty))];
        var folders = (stored.Folders ?? []).Select(FolderPath.Normalize)
            .Concat(requests.Select(r => r.Folder))
            .SelectMany(FolderPath.WithAncestors)
            .Distinct(StringComparer.Ordinal);

        return new RequestGroup(id, stored.Name ?? string.Empty, [.. folders], requests);
    }

    private static async Task<IReadOnlyList<RequestGroup>> SaveAsync(
        string mainFile,
        IReadOnlyList<RequestGroup> before,
        IReadOnlyList<RequestGroup> after,
        CancellationToken ct)
    {
        var changed = after.Where(c => !before.Contains(c, ReferenceEqualityComparer.Instance)).ToList();
        if (changed.FirstOrDefault(c => c.Error is not null) is { } broken)
            throw new InvalidOperationException($"{broken.Error} {broken.Location}");

        var writes = changed
            .Where(c => c.Location is not null)
            .Select(c => (Added: c.Requests.Count - CountOf(before.Where(b => PathComparer.Equals(b.Location, c.Location))), File: c.Location!, Content: Serialize(ToStored(c))))
            .Append((Added: CountOf(after.Where(IsInMainFile)) - CountOf(before.Where(IsInMainFile)), File: mainFile, Content: Serialize(after.Select(c => ToEntry(c, mainFile)))));

        // Whoever receives requests is written first: if the next write fails, they are duplicated instead of lost.
        foreach (var (_, file, content) in writes.OrderByDescending(w => w.Added).ToList())
            await WriteAsync(file, content, ct);

        return after;
    }

    private static bool IsInMainFile(RequestGroup collection) => collection.Location is null;

    private static int CountOf(IEnumerable<RequestGroup> collections) => collections.Sum(c => c.Requests.Count);

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions) + "\n";

    private static StoredCollection ToStored(RequestGroup collection) =>
        new(collection.Id, collection.Name, null, collection.Folders, collection.Requests);

    private static StoredCollection ToEntry(RequestGroup collection, string mainFile)
    {
        if (collection.Location is null)
            return ToStored(collection);

        // Relative to the workspaces when inside them, so the whole folder can be moved or used on another system.
        var relative = Path.GetRelativePath(Path.GetDirectoryName(mainFile)!, collection.Location);
        var isInside = !Path.IsPathRooted(relative) &&
            !string.Equals(relative, "..", StringComparison.Ordinal) &&
            !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
            !relative.StartsWith("../", StringComparison.Ordinal);
        return new(collection.Id, collection.Name, isInside ? relative.Replace(Path.DirectorySeparatorChar, '/') : collection.Location, null, null);
    }

    /// <summary>
    /// Written aside first: an interrupted write must not lose what was already saved.
    /// </summary>
    internal static async Task WriteAsync(string file, string content, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporaryFile = file + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryFile, content, ct);
            File.Move(temporaryFile, file, overwrite: true);
        }
        catch
        {
            TryDelete(temporaryFile);
            throw;
        }
    }

    private string? NewFileIn(string? folder, string collectionName)
    {
        if (folder is null)
            return null;

        // Characters refused by any system, not only by this one.
        var name = string.Concat(collectionName.Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c, StringComparison.Ordinal) ? '-' : c)).Trim(' ', '.');
        var file = Path.Combine(folderBrowser.Resolve(folder), (name.Length == 0 ? "colecao" : name) + CollectionExtension);
        return File.Exists(file)
            ? throw new InvalidOperationException($"Já existe um arquivo com este nome: {file}. Para usá-lo, escolha Abrir coleção.")
            : file;
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A copy left behind does no harm: what was saved is in its own file.
        }
    }
}
