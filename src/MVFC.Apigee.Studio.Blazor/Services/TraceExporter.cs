namespace MVFC.Apigee.Studio.Blazor.Services;

/// <summary>
/// Serializes trace transactions for download.
/// </summary>
public static class TraceExporter
{
    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        Converters = { new VariableReadConverter(), new VariableSetConverter(), new VariableRemovedConverter() },
    };

    /// <summary>
    /// Converts a transaction to indented JSON.
    /// </summary>
    /// <param name="transaction">The transaction to export.</param>
    /// <returns>The JSON document.</returns>
    public static string ToJson(TraceTransaction transaction) => JsonSerializer.Serialize(transaction, _options);

    // System.Text.Json ignores tuple fields, so without these converters every variable is exported as "{}".
    private sealed class VariableReadConverter : WriteOnlyConverter<(string Name, string Value)>
    {
        protected override void WriteProperties(Utf8JsonWriter writer, (string Name, string Value) value)
        {
            writer.WriteString("Name", value.Name);
            writer.WriteString("Value", value.Value);
        }
    }

    private sealed class VariableSetConverter : WriteOnlyConverter<(string Name, string Value, bool Success)>
    {
        protected override void WriteProperties(Utf8JsonWriter writer, (string Name, string Value, bool Success) value)
        {
            writer.WriteString("Name", value.Name);
            writer.WriteString("Value", value.Value);
            writer.WriteBoolean("Success", value.Success);
        }
    }

    private sealed class VariableRemovedConverter : WriteOnlyConverter<(string Name, bool Success)>
    {
        protected override void WriteProperties(Utf8JsonWriter writer, (string Name, bool Success) value)
        {
            writer.WriteString("Name", value.Name);
            writer.WriteBoolean("Success", value.Success);
        }
    }

    private abstract class WriteOnlyConverter<T> : JsonConverter<T>
    {
        protected abstract void WriteProperties(Utf8JsonWriter writer, T value);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            WriteProperties(writer, value);
            writer.WriteEndObject();
        }
    }
}
