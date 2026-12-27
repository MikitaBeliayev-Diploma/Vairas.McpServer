namespace Vairas.McpServer.Business.Services;

/// <summary>
/// The one exact text of a JSON value: properties sorted by name, no white space, whole numbers only. Two values
/// that mean the same have the same text and so the same hash. The chat service writes arguments in the same form,
/// so it must never change.
/// </summary>
public static class CanonicalJson
{
    /// <summary>The largest whole number every JSON reader, JavaScript included, reads exactly.</summary>
    private const long MaxSafeInteger = 9007199254740991;

    public static string Hash(JsonElement value)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(value))));
    }

    public static string Serialize(JsonElement value)
    {
        var buffer = new StringBuilder();
        Write(buffer, value);
        return buffer.ToString();
    }

    private static void Write(StringBuilder buffer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(buffer, value);
                break;
            case JsonValueKind.Array:
                WriteArray(buffer, value);
                break;
            case JsonValueKind.String:
                WriteString(buffer, value.GetString()!);
                break;
            case JsonValueKind.Number:
                if (!value.TryGetInt64(out var number) || number is < -MaxSafeInteger or > MaxSafeInteger)
                {
                    throw new BadRequestException(FailureReasons.UnsafeNumber);
                }

                buffer.Append(number.ToString(CultureInfo.InvariantCulture));
                break;
            case JsonValueKind.True:
                buffer.Append("true");
                break;
            case JsonValueKind.False:
                buffer.Append("false");
                break;
            case JsonValueKind.Null:
                buffer.Append("null");
                break;
            default:
                throw new BadRequestException(FailureReasons.ValidationFailed);
        }
    }

    private static void WriteObject(StringBuilder buffer, JsonElement value)
    {
        var properties = value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        if (properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
        {
            throw new BadRequestException(FailureReasons.DuplicateProperty);
        }

        buffer.Append('{');
        for (var i = 0; i < properties.Length; i++)
        {
            if (i > 0)
            {
                buffer.Append(',');
            }

            WriteString(buffer, properties[i].Name);
            buffer.Append(':');
            Write(buffer, properties[i].Value);
        }

        buffer.Append('}');
    }

    private static void WriteArray(StringBuilder buffer, JsonElement value)
    {
        buffer.Append('[');
        var first = true;
        foreach (var item in value.EnumerateArray())
        {
            if (!first)
            {
                buffer.Append(',');
            }

            first = false;
            Write(buffer, item);
        }

        buffer.Append(']');
    }

    private static void WriteString(StringBuilder buffer, string value)
    {
        InputRules.RequireValidUnicode(value);
        buffer.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"':
                    buffer.Append("\\\"");
                    break;
                case '\\':
                    buffer.Append("\\\\");
                    break;
                case '\b':
                    buffer.Append("\\b");
                    break;
                case '\t':
                    buffer.Append("\\t");
                    break;
                case '\n':
                    buffer.Append("\\n");
                    break;
                case '\f':
                    buffer.Append("\\f");
                    break;
                case '\r':
                    buffer.Append("\\r");
                    break;
                default:
                    if (c < 0x20)
                    {
                        buffer.Append("\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        buffer.Append(c);
                    }

                    break;
            }
        }

        buffer.Append('"');
    }
}
