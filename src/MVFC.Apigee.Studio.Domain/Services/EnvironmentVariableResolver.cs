using System.Text;
using System.Text.RegularExpressions;

namespace MVFC.Apigee.Studio.Domain.Services;

/// <summary>
/// Resolves <c>{{VARIABLE_NAME}}</c> references from environment variables without mutating the source template.
/// </summary>
public static partial class EnvironmentVariableResolver
{
    private const string NamePattern = "[A-Za-z0-9_][A-Za-z0-9_.-]*";

    [GeneratedRegex(@"\{\{\s*(?<name>" + NamePattern + @")\s*\}\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 200)]
    private static partial Regex VariablePattern();

    [GeneratedRegex("^" + NamePattern + @"\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex ValidName();

    /// <summary>
    /// Checks if the name can be used in a <c>{{VARIABLE_NAME}}</c> reference.
    /// </summary>
    public static bool IsValidName(string name) => ValidName().IsMatch(name);

    /// <summary>
    /// Gets the names referenced by the texts, without repetition.
    /// </summary>
    public static IReadOnlyCollection<string> NamesIn(IEnumerable<string?> texts) =>
        [.. texts.SelectMany(t => VariablePattern().Matches(t ?? string.Empty)).Select(m => m.Groups["name"].Value).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Replaces every <c>{{VARIABLE_NAME}}</c> reference in <paramref name="input"/> using
    /// <paramref name="lookup"/> (defaults to <see cref="Environment.GetEnvironmentVariable(string)"/>).
    /// Any undefined variable name is added to <paramref name="missingVariables"/> and its placeholder is left intact.
    /// <paramref name="encode"/> receives the text already resolved before the reference and the value, and returns what to write.
    /// </summary>
    public static string Resolve(
        string input,
        Func<string, string?>? lookup,
        ICollection<string> missingVariables,
        Func<string, string, string>? encode = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(missingVariables);

        if (!input.Contains("{{", StringComparison.Ordinal))
            return input;

        var resolver = lookup ?? Environment.GetEnvironmentVariable;
        var output = new StringBuilder();
        var position = 0;
        foreach (Match match in VariablePattern().Matches(input))
        {
            output.Append(input, position, match.Index - position);
            position = match.Index + match.Length;

            var name = match.Groups["name"].Value;
            var value = resolver(name);
            if (value is null)
                missingVariables.Add(name);

            output.Append(value is null ? match.Value : encode?.Invoke(output.ToString(), value) ?? value);
        }

        return output.Append(input, position, input.Length - position).ToString();
    }

    /// <summary>
    /// Resolves <c>{{VARIABLE_NAME}}</c> references and throws <see cref="InvalidOperationException"/>
    /// if any referenced variable is undefined.
    /// </summary>
    public static string ResolveOrThrow(string input, Func<string, string?>? lookup = null)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        var resolved = Resolve(input, lookup, missing);
        ThrowIfMissing(missing);
        return resolved;
    }

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when one or more referenced environment variables are missing.
    /// </summary>
    public static void ThrowIfMissing(IReadOnlyCollection<string> missingVariables)
    {
        if (missingVariables.Count == 0)
            return;

        var ordered = string.Join(", ", missingVariables.Order(StringComparer.Ordinal));
        throw new InvalidOperationException($"Variável(is) sem valor: {ordered}. Defina em Variáveis.");
    }
}
