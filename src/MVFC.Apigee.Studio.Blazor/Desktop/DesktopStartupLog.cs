namespace MVFC.Apigee.Studio.Blazor.Desktop;

/// <summary>
/// Keeps the last failure in a file, because the desktop application has no console to show it.
/// </summary>
internal static class DesktopStartupLog
{
    public const string FileName = "startup-error.log";

    public static void Write(string folder, object failure)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, FileName), $"{DateTimeOffset.Now:O}{Environment.NewLine}{failure}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The original failure matters more than not being able to write it down.
        }
    }
}
