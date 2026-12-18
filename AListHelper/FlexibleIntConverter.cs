using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AListHelper;

internal sealed class FlexibleIntConverter : JsonConverter<int>
{
	public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
		case JsonTokenType.Number:
		{
			if (reader.TryGetInt32(out var value))
			{
				return value;
			}
			return (int)reader.GetDouble();
		}
		case JsonTokenType.String:
		{
			string text = reader.GetString() ?? "";
			int result;
			return int.TryParse(text.Trim(), out result) ? result : 0;
		}
		case JsonTokenType.True:
			return 1;
		default:
			return 0;
		}
	}

	public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
	{
		writer.WriteNumberValue(value);
	}
}
