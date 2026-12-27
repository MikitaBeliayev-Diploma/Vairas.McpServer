namespace Vairas.McpServer.Business.Services;

/// <summary>
/// The closed list of tools the model may call, and the one exact form of their arguments. The chat service holds
/// the same list; the two are compared when it connects.
/// </summary>
public static class ToolCatalog
{
    private const string Text = "string";
    private const string Integer = "integer";

    // The keywords of JSON Schema the argument schemas are written with.
    private const string TypeKeyword = "type";
    private const string PropertiesKeyword = "properties";
    private const string RequiredKeyword = "required";

    private static readonly string[] InstantArguments =
    [
        ToolArguments.From,
        ToolArguments.To,
        ToolArguments.StartsAt,
        ToolArguments.EndsAt,
    ];

    public static readonly IReadOnlyList<ToolDefinition> All =
    [
        new(
            ToolNames.GetMyEnrollments,
            "Read enrollments in the selected school: my own by default, or with scope \"school\" those I may see as staff (an administrator all, a teacher those of the assigned groups).",
            Schema([], (ToolArguments.Scope, Text)),
            false
        ),
        new(
            ToolNames.GetMyLessons,
            "Read lessons in a UTC window of at most 31 days: my own by default, or every lesson of the selected school with scope \"school\" (administrators only).",
            Schema(
                [ToolArguments.From, ToolArguments.To],
                (ToolArguments.From, Text),
                (ToolArguments.To, Text),
                (ToolArguments.Scope, Text)
            ),
            false
        ),
        new(
            ToolNames.GetStudentTrainingProgress,
            "Read owner-authorized training progress. Unknown values remain unknown.",
            Schema([ToolArguments.EnrollmentId], (ToolArguments.EnrollmentId, Text)),
            false
        ),
        new(
            ToolNames.FindAvailableLessons,
            "Read provisional slots. Never holds a reservation.",
            Schema(
                [
                    ToolArguments.BranchId,
                    ToolArguments.TeacherId,
                    ToolArguments.Category,
                    ToolArguments.From,
                    ToolArguments.To,
                    ToolArguments.DurationMinutes,
                ],
                (ToolArguments.SchoolId, Text),
                (ToolArguments.BranchId, Text),
                (ToolArguments.TeacherId, Text),
                (ToolArguments.Category, Text),
                (ToolArguments.From, Text),
                (ToolArguments.To, Text),
                (ToolArguments.DurationMinutes, Integer),
                (ToolArguments.EnrollmentId, Text),
                (ToolArguments.StudentId, Text),
                (ToolArguments.VehicleId, Text)
            ),
            false
        ),
        new(
            ToolNames.GetSchoolResources,
            "Read the selected school's branches, groups, people (names with their studentId and teacherId) and vehicles, so names such as an instructor, a learner, a group or a registration number can be turned into the identifiers other tools need. Parts the caller may not see are listed in \"unavailable\".",
            Schema([]),
            false
        ),
        new(
            ToolNames.PreviewLessonBooking,
            "Prepare an exact advisory booking preview. A practical lesson needs enrollmentId, studentId and vehicleId; a theory lesson needs groupId instead. Only users with the owner's booking permission can use it.",
            Schema(
                [
                    ToolArguments.BranchId,
                    ToolArguments.TeacherId,
                    ToolArguments.Category,
                    ToolArguments.StartsAt,
                    ToolArguments.EndsAt,
                ],
                (ToolArguments.SchoolId, Text),
                (ToolArguments.BranchId, Text),
                (ToolArguments.EnrollmentId, Text),
                (ToolArguments.StudentId, Text),
                (ToolArguments.GroupId, Text),
                (ToolArguments.TeacherId, Text),
                (ToolArguments.VehicleId, Text),
                (ToolArguments.Category, Text),
                (ToolArguments.StartsAt, Text),
                (ToolArguments.EndsAt, Text)
            ),
            true
        ),
        new(
            ToolNames.PreviewLessonRescheduling,
            "Prepare an exact advisory move preview of a practical lesson (enrollmentId) or a theory lesson (groupId). No lesson is moved.",
            Schema(
                [
                    ToolArguments.LessonId,
                    ToolArguments.ExpectedVersion,
                    ToolArguments.StartsAt,
                    ToolArguments.EndsAt,
                    ToolArguments.Reason,
                ],
                (ToolArguments.SchoolId, Text),
                (ToolArguments.LessonId, Text),
                (ToolArguments.EnrollmentId, Text),
                (ToolArguments.GroupId, Text),
                (ToolArguments.ExpectedVersion, Integer),
                (ToolArguments.StartsAt, Text),
                (ToolArguments.EndsAt, Text),
                (ToolArguments.Reason, Text)
            ),
            true
        ),
    ];

    public static ToolDefinition Definition(string name)
    {
        return All.SingleOrDefault(t => t.Name == name) ?? throw new BadRequestException(FailureReasons.ToolNotAllowed);
    }

    /// <summary>
    /// Checks the arguments of a tool call and writes them in one exact form: identifiers as lower-case GUIDs,
    /// date-times as UTC instants. The checks run in this order, and the first one that fails names the refusal.
    /// </summary>
    public static JsonElement Normalize(string name, JsonElement value, Guid school)
    {
        var definition = Definition(name);
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        _ = CanonicalJson.Serialize(value);
        RequireDeclaredArguments(definition, value);
        RequireRequiredArguments(definition, value);

        var normalized = JsonNode.Parse(value.GetRawText())!.AsObject();
        WriteIdentifiersAndInstants(value, school, normalized);
        RequireValidChoices(normalized);
        RequireLessonShape(name, normalized);
        RequireValidNumbersAndCategory(normalized);
        RequireValidPeriods(normalized);
        return JsonSerializer.SerializeToElement(normalized);
    }

    private static JsonElement Schema(string[] required, params (string Name, string Type)[] fields)
    {
        return Wire.Element(
            new
            {
                type = "object",
                additionalProperties = false,
                required,
                properties = fields.ToDictionary(
                    p => p.Name,
                    p => p.Type == Integer ? (object)new { type = Integer } : new { type = Text }
                ),
            }
        );
    }

    /// <summary>Every argument is one the tool declares and has the declared type.</summary>
    private static void RequireDeclaredArguments(ToolDefinition definition, JsonElement value)
    {
        var allowed = definition.Schema.GetProperty(PropertiesKeyword);
        foreach (var property in value.EnumerateObject())
        {
            if (!allowed.TryGetProperty(property.Name, out var schema))
            {
                throw new BadRequestException(FailureReasons.InvalidToolArguments);
            }

            var type = schema.GetProperty(TypeKeyword).GetString();
            if (
                type == Text && property.Value.ValueKind != JsonValueKind.String
                || type == Integer
                    && (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out _))
            )
            {
                throw new BadRequestException(FailureReasons.InvalidToolArguments);
            }
        }
    }

    private static void RequireRequiredArguments(ToolDefinition definition, JsonElement value)
    {
        foreach (var required in definition.Schema.GetProperty(RequiredKeyword).EnumerateArray())
        {
            if (!value.TryGetProperty(required.GetString()!, out _))
            {
                throw new BadRequestException(FailureReasons.MissingToolArgument);
            }
        }
    }

    /// <summary>
    /// Rewrites identifiers and date-times in their exact form. A school other than the one the token is bound to is
    /// answered as a resource that does not exist.
    /// </summary>
    private static void WriteIdentifiersAndInstants(JsonElement value, Guid school, JsonObject normalized)
    {
        foreach (var property in value.EnumerateObject())
        {
            if (property.Name.EndsWith(ToolArguments.IdSuffix, StringComparison.Ordinal))
            {
                if (!Guid.TryParse(property.Value.GetString(), out var id) || id == Guid.Empty)
                {
                    throw new BadRequestException(FailureReasons.InvalidToolArguments);
                }

                if (property.Name == ToolArguments.SchoolId && id != school)
                {
                    throw new NotFoundException(FailureReasons.ResourceNotAvailable);
                }

                normalized[property.Name] = id.ToString("D");
            }

            if (InstantArguments.Contains(property.Name))
            {
                if (
                    !DateTimeOffset.TryParse(
                        property.Value.GetString(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out var time
                    )
                )
                {
                    throw new BadRequestException(FailureReasons.InvalidToolArguments);
                }

                normalized[property.Name] = InputRules
                    .ToStoredInstant(time)
                    .ToString("O", CultureInfo.InvariantCulture);
            }
        }
    }

    private static void RequireValidChoices(JsonObject normalized)
    {
        if (
            normalized[ToolArguments.Reason] is JsonNode reason
            && (
                string.IsNullOrWhiteSpace(reason.GetValue<string>())
                || reason.GetValue<string>().Length > ToolLimits.ReasonLength
            )
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (
            normalized[ToolArguments.Scope] is JsonNode scope
            && scope.GetValue<string>() is not (ToolArguments.OwnScope or ToolArguments.SchoolScope)
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }
    }

    /// <summary>A lesson is either practical (one learner, one vehicle) or theory (one group): the two shapes never mix.</summary>
    private static void RequireLessonShape(string name, JsonObject normalized)
    {
        var group = normalized[ToolArguments.GroupId] is not null;
        var enrollment = normalized[ToolArguments.EnrollmentId] is not null;
        var student = normalized[ToolArguments.StudentId] is not null;
        var vehicle = normalized[ToolArguments.VehicleId] is not null;

        if (name == ToolNames.PreviewLessonBooking)
        {
            var practical = !group && enrollment && student && vehicle;
            var theory = group && !enrollment && !student && !vehicle;
            if (!practical && !theory)
            {
                throw new BadRequestException(FailureReasons.MissingToolArgument);
            }
        }

        if (name == ToolNames.PreviewLessonRescheduling && group == enrollment)
        {
            throw new BadRequestException(FailureReasons.MissingToolArgument);
        }
    }

    private static void RequireValidNumbersAndCategory(JsonObject normalized)
    {
        if (normalized[ToolArguments.ExpectedVersion] is JsonNode version && version.GetValue<int>() < 1)
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (
            normalized[ToolArguments.DurationMinutes] is JsonNode duration
            && duration.GetValue<int>() is < 1 or > ToolLimits.MinutesInDay
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (
            normalized[ToolArguments.Category] is JsonNode category
            && (
                string.IsNullOrWhiteSpace(category.GetValue<string>())
                || category.GetValue<string>().Length > ToolLimits.CategoryLength
            )
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }
    }

    private static void RequireValidPeriods(JsonObject normalized)
    {
        if (Instant(normalized, ToolArguments.From) is { } from && Instant(normalized, ToolArguments.To) is { } to)
        {
            if (to <= from || to - from > ToolLimits.QueryWindow)
            {
                throw new BadRequestException(FailureReasons.QueryWindowExceeded);
            }
        }

        if (
            Instant(normalized, ToolArguments.StartsAt) is { } startsAt
            && Instant(normalized, ToolArguments.EndsAt) is { } endsAt
            && endsAt <= startsAt
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }
    }

    private static DateTimeOffset? Instant(JsonObject normalized, string argument)
    {
        return normalized[argument] is JsonNode node
            ? DateTimeOffset.Parse(node.GetValue<string>(), CultureInfo.InvariantCulture)
            : null;
    }
}
