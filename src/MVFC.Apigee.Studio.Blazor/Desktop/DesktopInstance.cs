namespace MVFC.Apigee.Studio.Blazor.Desktop;

/// <summary>
/// Allows a single desktop instance per user. The operating system releases the locked file even after a crash.
/// </summary>
internal sealed class DesktopInstance : IDisposable
{
    internal const string HealthPath = "/desktop/instance";
    internal const string HealthResponse = "MVFC.Apigee.Studio";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(250);

    private readonly FileStream _lock;
    private readonly string _addressFile;

    private DesktopInstance(FileStream fileLock, string addressFile)
    {
        _lock = fileLock;
        _addressFile = addressFile;
    }

    /// <summary>
    /// Becomes the running instance or opens the one that already exists.
    /// </summary>
    /// <returns>This instance, or null when another one was opened.</returns>
    /// <exception cref="TimeoutException">Another instance is running and does not answer.</exception>
    public static async Task<DesktopInstance?> AcquireAsync(string folder, HttpClient client, Action<string> openBrowser, TimeProvider time)
    {
        Directory.CreateDirectory(folder);
        var addressFile = Path.Combine(folder, "desktop.url");
        var start = time.GetTimestamp();

        // The other instance may still be starting or already closing, so both checks are repeated.
        do
        {
            if (TryLock(Path.Combine(folder, "desktop.lock")) is { } fileLock)
            {
                File.Delete(addressFile);
                return new DesktopInstance(fileLock, addressFile);
            }

            if (await FindRunningAsync(addressFile, client) is { } address)
            {
                openBrowser(address);
                return null;
            }

            await Task.Delay(RetryInterval, time);
        }
        while (time.GetElapsedTime(start) < Timeout);

        throw new TimeoutException("O Studio já está em execução, mas não responde. Encerre o processo MVFC.Apigee.Studio.Blazor e abra de novo.");
    }

    /// <summary>
    /// Tells the next executions where this one is.
    /// </summary>
    public void Publish(string address) => File.WriteAllText(_addressFile, address);

    /// <summary>
    /// Stops being offered to the next executions.
    /// </summary>
    public void Withdraw()
    {
        try
        {
            File.Delete(_addressFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Whoever reads the address also checks if it answers.
        }
    }

    public void Dispose() => _lock.Dispose();

    private static FileStream? TryLock(string file)
    {
        try
        {
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static async Task<string?> FindRunningAsync(string addressFile, HttpClient client)
    {
        try
        {
            var address = await File.ReadAllTextAsync(addressFile);
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
                return null;

            // Another program may be using the port.
            var response = await client.GetStringAsync(new Uri(uri, HealthPath));
            return string.Equals(response, HealthResponse, StringComparison.Ordinal) ? address : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }
}
