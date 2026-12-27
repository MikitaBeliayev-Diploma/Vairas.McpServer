namespace Vairas.McpServer.Business.Services;

/// <summary>Checks of single values that arrive with a call.</summary>
public static class InputRules
{
    /// <summary>A hundred nanoseconds, the unit of .NET time, in one microsecond.</summary>
    private const long TicksPerMicrosecond = 10;

    public static void RequireId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }
    }

    public static void RequireMessageText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > ToolLimits.MessageBytes)
        {
            throw new BadRequestException(FailureReasons.MessageSizeInvalid);
        }

        RequireValidUnicode(text);
    }

    /// <summary>A surrogate without its pair cannot be written as UTF-8 and would be stored as something else.</summary>
    public static void RequireValidUnicode(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsSurrogate(value[i]))
            {
                continue;
            }

            if (!char.IsHighSurrogate(value[i]) || i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1]))
            {
                throw new BadRequestException(FailureReasons.InvalidUnicode);
            }

            i++;
        }
    }

    /// <summary>A check of the session or of the school access is used only until the moment it is valid to.</summary>
    public static void RequireFresh(DateTimeOffset until, DateTimeOffset now)
    {
        if (until <= now)
        {
            throw new ServiceUnavailableException(FailureReasons.AdmissionExpired);
        }
    }

    /// <summary>
    /// The instant in UTC, cut to a microsecond. The owning services keep time with that precision, so an instant
    /// written this way is the same after it has been stored and read back.
    /// </summary>
    public static DateTimeOffset ToStoredInstant(DateTimeOffset value)
    {
        return new(value.UtcTicks - value.UtcTicks % TicksPerMicrosecond, TimeSpan.Zero);
    }
}
