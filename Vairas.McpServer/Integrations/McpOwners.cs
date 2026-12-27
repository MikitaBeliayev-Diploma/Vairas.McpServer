namespace Vairas.McpServer.Integrations;

/// <summary>
/// The owning services as the tools use them. Authentication and School Management are asked directly, as this
/// server; everything a tool reads or previews is asked through the gateway with a token of the user, so each owner
/// applies its own authorization.
/// </summary>
public sealed class McpOwners(
    OwnerTransport transport,
    DependencyOptions options,
    DelegatedTokens delegated,
    SchoolResourcesReader schoolResources,
    TimeProvider clock
) : IMcpOwners
{
    public async Task<McpActor> ReadmitAsync(McpActor actor, CancellationToken ct)
    {
        var start = clock.GetUtcNow();
        var session = await transport.SendAsync(
            options.AuthBaseUrl,
            IntegrationConstants.SessionValidationPath,
            HttpMethod.Post,
            new { identityId = actor.IdentityId, sessionId = actor.SessionId },
            null,
            ct
        );
        if (
            session.GetProperty("identityId").GetGuid() != actor.IdentityId
            || session.GetProperty("sessionId").GetGuid() != actor.SessionId
        )
        {
            throw new ServiceUnavailableException(FailureReasons.IdentityBindingInvalid);
        }

        if (!session.GetProperty("active").GetBoolean())
        {
            throw new UnauthorizedException(FailureReasons.SessionInvalid);
        }

        var until = session.GetProperty("validUntil").GetDateTimeOffset();
        InputRules.RequireFresh(until, clock.GetUtcNow());

        var profile = await transport.SendAsync(
            options.BusinessApiBaseUrl,
            IntegrationConstants.SelfProfilePath,
            HttpMethod.Get,
            null,
            await delegated.ForOwnerAsync(
                actor,
                IntegrationConstants.UserManagement,
                ReadPreviewDelegation.ContextScope,
                ct
            ),
            ct,
            concealForbidden: false
        );
        var user = profile.GetProperty("userId").GetGuid();
        if (user == Guid.Empty || actor.UserId != Guid.Empty && actor.UserId != user)
        {
            throw new ServiceUnavailableException(FailureReasons.IdentityBindingInvalid);
        }

        if (profile.GetProperty("status").GetString() != IntegrationConstants.ActiveUserStatus)
        {
            throw new ForbiddenException(FailureReasons.ProfileInactive);
        }

        // The check is trusted for a short time, and never longer than the session itself.
        var trusted = start.AddSeconds(IntegrationConstants.ActorTrustSeconds);
        return actor with { UserId = user, ValidUntil = InputRules.ToStoredInstant(until < trusted ? until : trusted) };
    }

    public async Task<SchoolAccess> AccessAsync(Guid school, McpActor actor, CancellationToken ct)
    {
        var access = await transport.SendAsync(
            options.SchoolBaseUrl,
            IntegrationConstants.AssistantAccessPath,
            HttpMethod.Post,
            new { schoolId = school, actorUserId = actor.UserId },
            null,
            ct
        );
        return access.Deserialize<SchoolAccess>(Wire.Json)
            ?? throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
    }

    public async Task<JsonElement> ReadToolAsync(
        string name,
        JsonElement arguments,
        Guid school,
        McpActor actor,
        CancellationToken ct
    )
    {
        var args = ToolCatalog.Normalize(name, arguments, school);
        return name switch
        {
            ToolNames.GetSchoolResources => await schoolResources.ReadAsync(school, actor, ct),
            ToolNames.GetMyEnrollments => await ReadEnrollmentsAsync(args, school, actor, ct),
            ToolNames.GetMyLessons => await ReadLessonsAsync(args, school, actor, ct),
            ToolNames.GetStudentTrainingProgress => await ReadProgressAsync(args, school, actor, ct),
            ToolNames.FindAvailableLessons => await FindAvailableLessonsAsync(args, school, actor, ct),
            _ => throw new BadRequestException(FailureReasons.ToolNotAllowed),
        };
    }

    public async Task<OwnerPreview> PreviewAsync(
        string name,
        JsonElement arguments,
        Guid school,
        McpActor actor,
        CancellationToken ct
    )
    {
        var args = ToolCatalog.Normalize(name, arguments, school);
        var bearer = await delegated.ForOwnerAsync(actor, IntegrationConstants.Scheduling, ToolScopes.Of(name), ct);
        var preview = name switch
        {
            ToolNames.PreviewLessonBooking => await PreviewBookingAsync(args, school, bearer, ct),
            ToolNames.PreviewLessonRescheduling => await PreviewReschedulingAsync(args, school, bearer, ct),
            _ => throw new BadRequestException(FailureReasons.ToolNotAllowed),
        };
        if (preview.GetProperty("arguments").GetProperty(ToolArguments.SchoolId).GetGuid() != school)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerPreviewInvalid);
        }

        return preview.Deserialize<OwnerPreview>(Wire.Json)
            ?? throw new ServiceUnavailableException(FailureReasons.OwnerPreviewInvalid);
    }

    private async Task<JsonElement> ReadEnrollmentsAsync(
        JsonElement args,
        Guid school,
        McpActor actor,
        CancellationToken ct
    )
    {
        var bearer = await TokenForToolAsync(
            actor,
            IntegrationConstants.SchoolManagement,
            ToolNames.GetMyEnrollments,
            ct
        );
        // The owner decides who sees what: School answers the school scope by the caller's current relationships.
        var staff = AsksForSchoolScope(args) ? $"?scope=school&schoolId={school:D}" : "";
        var enrollments = await GetAsync(IntegrationConstants.OwnEnrollmentsPath + staff, bearer, ct);
        return Wire.Element(new { enrollments = OfSchool(enrollments, school) });
    }

    private async Task<JsonElement> ReadLessonsAsync(
        JsonElement args,
        Guid school,
        McpActor actor,
        CancellationToken ct
    )
    {
        var bearer = await TokenForToolAsync(actor, IntegrationConstants.Scheduling, ToolNames.GetMyLessons, ct);
        // The owner decides: Scheduling answers the school scope to administrators only.
        var scope = AsksForSchoolScope(args) ? "&scope=school" : "";
        var from = Uri.EscapeDataString(args.GetProperty(ToolArguments.From).ToString());
        var to = Uri.EscapeDataString(args.GetProperty(ToolArguments.To).ToString());
        var lessons = await GetAsync(
            $"{IntegrationConstants.OwnLessonsPath}?schoolId={school:D}&from={from}&to={to}{scope}",
            bearer,
            ct
        );
        return Wire.Element(new { lessons = OfSchool(lessons, school) });
    }

    private async Task<JsonElement> ReadProgressAsync(
        JsonElement args,
        Guid school,
        McpActor actor,
        CancellationToken ct
    )
    {
        var bearer = await TokenForToolAsync(
            actor,
            IntegrationConstants.LearningTracking,
            ToolNames.GetStudentTrainingProgress,
            ct
        );
        var enrollment = args.GetProperty(ToolArguments.EnrollmentId).GetGuid();
        return await GetAsync($"api/v1/student-trainings/{enrollment:D}/progress?schoolId={school:D}", bearer, ct);
    }

    private async Task<JsonElement> FindAvailableLessonsAsync(
        JsonElement args,
        Guid school,
        McpActor actor,
        CancellationToken ct
    )
    {
        var bearer = await TokenForToolAsync(
            actor,
            IntegrationConstants.Scheduling,
            ToolNames.FindAvailableLessons,
            ct
        );
        // The school is in the path; every other argument is passed on as it was written.
        var query = string.Join(
            '&',
            args.EnumerateObject()
                .Where(p => p.Name != ToolArguments.SchoolId)
                .Select(p => Uri.EscapeDataString(p.Name) + "=" + Uri.EscapeDataString(p.Value.ToString()))
        );
        return await GetAsync($"api/v1/schools/{school:D}/availability?{query}", bearer, ct);
    }

    /// <summary>The same owner route previews a practical lesson (learner and vehicle) and a theory lesson (group).</summary>
    private Task<JsonElement> PreviewBookingAsync(JsonElement args, Guid school, string bearer, CancellationToken ct)
    {
        var body = new
        {
            schoolId = school,
            branchId = args.GetProperty(ToolArguments.BranchId).GetGuid(),
            enrollmentId = OptionalId(args, ToolArguments.EnrollmentId),
            studentId = OptionalId(args, ToolArguments.StudentId),
            groupId = OptionalId(args, ToolArguments.GroupId),
            teacherId = args.GetProperty(ToolArguments.TeacherId).GetGuid(),
            vehicleId = OptionalId(args, ToolArguments.VehicleId),
            category = args.GetProperty(ToolArguments.Category).GetString(),
            startsAt = args.GetProperty(ToolArguments.StartsAt).GetDateTimeOffset().ToUniversalTime(),
            endsAt = args.GetProperty(ToolArguments.EndsAt).GetDateTimeOffset().ToUniversalTime(),
        };
        return transport.SendAsync(
            options.BusinessApiBaseUrl,
            IntegrationConstants.BookingPreviewsPath,
            HttpMethod.Post,
            body,
            bearer,
            ct
        );
    }

    private async Task<JsonElement> PreviewReschedulingAsync(
        JsonElement args,
        Guid school,
        string bearer,
        CancellationToken ct
    )
    {
        var lesson = args.GetProperty(ToolArguments.LessonId).GetGuid();
        var body = new
        {
            expectedVersion = args.GetProperty(ToolArguments.ExpectedVersion).GetInt32(),
            startsAt = args.GetProperty(ToolArguments.StartsAt).GetDateTimeOffset().ToUniversalTime(),
            endsAt = args.GetProperty(ToolArguments.EndsAt).GetDateTimeOffset().ToUniversalTime(),
            reason = args.GetProperty(ToolArguments.Reason).GetString(),
        };
        var preview = await transport.SendAsync(
            options.BusinessApiBaseUrl,
            $"api/v1/lessons/{lesson:D}/rescheduling-previews?schoolId={school:D}",
            HttpMethod.Post,
            body,
            bearer,
            ct
        );

        // The lesson must be the one the caller named: same learner for a practical lesson, same group for a theory lesson.
        var subject = args.TryGetProperty(ToolArguments.GroupId, out _)
            ? ToolArguments.GroupId
            : ToolArguments.EnrollmentId;
        if (
            !preview.GetProperty("arguments").TryGetProperty(subject, out var owned)
            || owned.ValueKind != JsonValueKind.String
            || owned.GetGuid() != args.GetProperty(subject).GetGuid()
        )
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        return preview;
    }

    private Task<string> TokenForToolAsync(McpActor actor, string owner, string tool, CancellationToken ct)
    {
        return delegated.ForOwnerAsync(actor, owner, ToolScopes.Of(tool), ct);
    }

    private Task<JsonElement> GetAsync(string path, string bearer, CancellationToken ct)
    {
        return transport.SendAsync(options.BusinessApiBaseUrl, path, HttpMethod.Get, null, bearer, ct);
    }

    private static bool AsksForSchoolScope(JsonElement args)
    {
        return args.TryGetProperty(ToolArguments.Scope, out var scope)
            && scope.GetString() == ToolArguments.SchoolScope;
    }

    /// <summary>Only what belongs to the school of the call is passed on, and no more than one answer may hold.</summary>
    private static JsonElement[] OfSchool(JsonElement list, Guid school)
    {
        return list.EnumerateArray()
            .Where(item => item.GetProperty(ToolArguments.SchoolId).GetGuid() == school)
            .Take(IntegrationConstants.ListLimit)
            .ToArray();
    }

    private static Guid? OptionalId(JsonElement args, string name)
    {
        return args.TryGetProperty(name, out var value) ? value.GetGuid() : null;
    }
}
