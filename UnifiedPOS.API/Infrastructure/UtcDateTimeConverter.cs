using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnifiedPOS.API.Infrastructure;

/// <summary>Every stored time is UTC, but SQL Server returns it without saying so; browsers would read it as local time.</summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value);
}
