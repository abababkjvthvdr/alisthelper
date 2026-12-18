using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AListHelper;

internal sealed class FlexibleStringConverter : JsonConverter<string>
{
	public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		long value;
		return reader.TokenType switch
		{
			JsonTokenType.String => reader.GetString() ?? "", 
			JsonTokenType.Number => reader.TryGetInt64(out value) ? value.ToString() : reader.GetDouble().ToString(CultureInfo.InvariantCulture), 
			JsonTokenType.True => "true", 
			JsonTokenType.False => "false", 
			_ => "", 
		};
	}

	public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
	{
		writer.WriteStringValue(value ?? "");
	}
}
