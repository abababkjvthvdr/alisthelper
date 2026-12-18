using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AListHelper;

internal sealed class FlexibleBoolConverter : JsonConverter<bool>
{
	public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		bool result;
		int value;
		return reader.TokenType switch
		{
			JsonTokenType.True => true, 
			JsonTokenType.False => false, 
			JsonTokenType.String => bool.TryParse(reader.GetString(), out result) & result, 
			JsonTokenType.Number => reader.TryGetInt32(out value) && value != 0, 
			_ => false, 
		};
	}

	public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options)
	{
		writer.WriteBooleanValue(value);
	}
}
