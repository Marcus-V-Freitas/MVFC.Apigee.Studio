using System.Net.Http.Headers;

namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Builds the request of the HTTP Client. The <c>{{VARIABLE_NAME}}</c> references are resolved only here,
/// so their values never go back to the form or to the saved collections.
/// </summary>
internal static class RequestComposer
{
    private const string ContentType = "Content-Type";
    private const string DefaultContentType = "application/json";

    /// <summary>
    /// Builds the request and tells which variables it carries.
    /// </summary>
    /// <param name="method">HTTP method.</param>
    /// <param name="url">URL template.</param>
    /// <param name="headers">Header templates.</param>
    /// <param name="body">Body template, or null when there is none.</param>
    /// <param name="lookup">Source of the variables. The environment when it is null.</param>
    /// <exception cref="InvalidOperationException">Thrown if a variable is missing or has a value that cannot be sent.</exception>
    public static (HttpRequestMessage Request, IReadOnlyCollection<string> Variables) Compose(
        string method,
        string url,
        IEnumerable<HeaderEntry> headers,
        string? body,
        Func<string, string?>? lookup = null)
    {
        var source = lookup ?? Environment.GetEnvironmentVariable;
        var variables = new SortedSet<string>(StringComparer.Ordinal);
        var missing = new HashSet<string>(StringComparer.Ordinal);
        var resolving = new HashSet<string>(StringComparer.Ordinal);

        var resolvedUrl = Resolve(url, EncodeInUrl);
        var resolvedHeaders = headers
            .Where(h => !string.IsNullOrWhiteSpace(h.Key))
            .Select(h => (Template: h.Key, Key: Resolve(h.Key), Value: Resolve(h.Value)))
            .ToList();
        var contentType = resolvedHeaders.Find(h => string.Equals(h.Key, ContentType, StringComparison.OrdinalIgnoreCase)).Value ?? DefaultContentType;
        var resolvedBody = string.IsNullOrWhiteSpace(body) ? null : Resolve(body, EncoderFor(contentType));

        EnvironmentVariableResolver.ThrowIfMissing(missing);

        // A line break would end the header and let the rest of the value become another one.
        if (resolvedHeaders.Find(h => HasLineBreak(h.Key) || HasLineBreak(h.Value)).Template is { } broken)
            throw new InvalidOperationException($"O header '{broken}' tem uma quebra de linha. Verifique o valor da variável.");

        var request = new HttpRequestMessage(new HttpMethod(method), resolvedUrl);
        if (resolvedBody is not null)
            request.Content = new StringContent(resolvedBody, Encoding.UTF8, DefaultContentType);

        foreach (var (_, key, value) in resolvedHeaders)
            AddHeader(request, key, value);

        return (request, variables);

        string Resolve(string? template, Func<string, string, string>? encode = null) =>
            EnvironmentVariableResolver.Resolve(template ?? string.Empty, Read, missing, encode);

        string? Read(string name)
        {
            variables.Add(name);
            var value = source(name);
            if (value?.Contains("{{", StringComparison.Ordinal) != true)
                return value;

            // As in Postman, a value may reference other variables.
            if (!resolving.Add(name))
                throw new InvalidOperationException($"A variável '{name}' faz referência a ela mesma.");

            var resolved = EnvironmentVariableResolver.Resolve(value, Read, missing);
            resolving.Remove(name);
            return resolved;
        }
    }

    private static void AddHeader(HttpRequestMessage request, string key, string value)
    {
        HttpHeaders target = request.Headers;
        if (key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase) && request.Content is not null)
        {
            // Replace defaults such as Content-Type instead of sending two values.
            target = request.Content.Headers;
            target.Remove(key);
        }

        target.TryAddWithoutValidation(key, value);
    }

    private static Func<string, string, string>? EncoderFor(string contentType)
    {
        if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
            return EncodeInJson;

        return contentType.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            ? (_, value) => Uri.EscapeDataString(value)
            : null;
    }

    /// <summary>
    /// Encodes only the value of a query parameter: elsewhere the variable may hold an address or several segments.
    /// </summary>
    private static string EncodeInUrl(string textBefore, string value)
    {
        var query = textBefore.IndexOf('?', StringComparison.Ordinal);
        var isParameterValue = query >= 0 && textBefore.LastIndexOf('=') > Math.Max(query, textBefore.LastIndexOf('&'));
        return isParameterValue ? Uri.EscapeDataString(value) : value;
    }

    /// <summary>
    /// Escapes the value inside a JSON string. Outside one it may be a number, a boolean or a whole object.
    /// </summary>
    private static string EncodeInJson(string textBefore, string value)
    {
        var insideString = false;
        var escaped = false;
        foreach (var character in textBefore)
        {
            if (character == '"' && !escaped)
                insideString = !insideString;

            escaped = insideString && character == '\\' && !escaped;
        }

        return insideString ? JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(value) : value;
    }

    private static bool HasLineBreak(string text) => text.AsSpan().ContainsAny('\r', '\n');
}
