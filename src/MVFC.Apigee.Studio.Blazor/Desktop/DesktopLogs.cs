namespace MVFC.Apigee.Studio.Blazor.Desktop;

internal static partial class DesktopLogs
{
    [LoggerMessage(LogLevel.Information, "Studio disponível em {Address}")]
    public static partial void LogDesktopStarted(this ILogger logger, string address);

    [LoggerMessage(LogLevel.Error, "Não foi possível abrir o navegador em {Address}")]
    public static partial void LogBrowserFailed(this ILogger logger, Exception exception, string address);

    [LoggerMessage(LogLevel.Information, "Nenhuma guia aberta: encerrando o Studio")]
    public static partial void LogLastTabClosed(this ILogger logger);
}
