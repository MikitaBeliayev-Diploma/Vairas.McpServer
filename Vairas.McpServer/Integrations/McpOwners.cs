using System.Globalization;
using System.Text.Json;
using Vairas.McpServer.Business;
using Vairas.McpServer.Configuration.Options;

namespace Vairas.McpServer.Integrations;

public sealed class McpOwners(
    OwnerTransport transport,
    DependencyOptions options,
    DelegatedTokens delegated,
    TimeProvider clock
) : IMcpOwners
{
    public async Task<McpActor> ReadmitAsync(McpActor actor, CancellationToken ct)
    {
        var start = clock.GetUtcNow();
        var session = await transport.SendAsync(
            options.AuthBaseUrl,
            "internal/v1/sessions/validate",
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
            throw McpErrors.Dependency("IDENTITY_BINDING_INVALID");
        }

        if (!session.GetProperty("active").GetBoolean())
        {
            throw new UnauthorizedException("SESSION_INVALID");
        }

        var until = session.GetProperty("validUntil").GetDateTimeOffset();
        McpRules.Fresh(until, clock.GetUtcNow());
        var profile = await transport.SendAsync(
            options.BusinessApiBaseUrl,
            "api/v1/users/me",
            HttpMethod.Get,
            null,
            await delegated.ForOwnerAsync(actor, "user-management", "mcp.context.read", ct),
            ct,
            concealForbidden: false
        );
        var user = profile.GetProperty("userId").GetGuid();
        if (user == Guid.Empty || actor.UserId != Guid.Empty && actor.UserId != user)
        {
            throw McpErrors.Dependency("IDENTITY_BINDING_INVALID");
        }

        if (profile.GetProperty("status").GetString() != "Active")
        {
            throw new ForbiddenException("PROFILE_INACTIVE");
        }

        return actor with
        {
            UserId = user,
            ValidUntil = McpRules.Instant(until < start.AddSeconds(30) ? until : start.AddSeconds(30)),
        };
    }

    public async Task<SchoolAccess> AccessAsync(Guid school, McpActor actor, CancellationToken ct)
    {
        var result = await transport.SendAsync(
            options.SchoolBaseUrl,
            "internal/v1/assistant/access",
            HttpMethod.Post,
            new { schoolId = school, actorUserId = actor.UserId },
            null,
            ct
        );
        return result.Deserialize<SchoolAccess>(Wire.Json) ?? throw McpErrors.Dependency("OWNER_RESPONSE_INVALID");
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
        if (name == "get_school_resources")
        {
            return await SchoolResourcesAsync(school, actor, ct);
        }

        var owner = name switch
        {
            "get_my_enrollments" => "school-management",
            "get_student_training_progress" => "learning-tracking",
            "get_my_lessons" or "find_available_lessons" => "scheduling",
            _ => throw McpErrors.Invalid("TOOL_NOT_ALLOWED"),
        };
        actor = actor with { UserBearer = await delegated.ForOwnerAsync(actor, owner, "mcp." + name, ct) };
        string Query(string key) => Uri.EscapeDataString(args.GetProperty(key).ToString());
        if (name == "get_my_enrollments")
        {
            // The owner decides who sees what: School answers the school scope by the caller's current relationships.
            var staff =
                args.TryGetProperty("scope", out var wanted) && wanted.GetString() == "school"
                    ? $"?scope=school&schoolId={school:D}"
                    : "";
            var result = await transport.SendAsync(
                options.BusinessApiBaseUrl,
                "api/v1/users/me/enrollments" + staff,
                HttpMethod.Get,
                null,
                actor.UserBearer,
                ct
            );
            return Wire.Element(
                new
                {
                    enrollments = result
                        .EnumerateArray()
                        .Where(e => e.GetProperty("schoolId").GetGuid() == school)
                        .Take(50)
                        .ToArray(),
                }
            );
        }
        if (name == "get_my_lessons")
        {
            // The owner decides: Scheduling answers the school scope to administrators only.
            var scope =
                args.TryGetProperty("scope", out var requested) && requested.GetString() == "school"
                    ? "&scope=school"
                    : "";
            var result = await transport.SendAsync(
                options.BusinessApiBaseUrl,
                $"api/v1/users/me/lessons?schoolId={school:D}&from={Query("from")}&to={Query("to")}{scope}",
                HttpMethod.Get,
                null,
                actor.UserBearer,
                ct
            );
            return Wire.Element(
                new
                {
                    lessons = result
                        .EnumerateArray()
                        .Where(e => e.GetProperty("schoolId").GetGuid() == school)
                        .Take(50)
                        .ToArray(),
                }
            );
        }
        if (name == "get_student_training_progress")
        {
            var enrollment = args.GetProperty("enrollmentId").GetGuid();
            return await transport.SendAsync(
                options.BusinessApiBaseUrl,
                $"api/v1/student-trainings/{enrollment:D}/progress?schoolId={school:D}",
                HttpMethod.Get,
                null,
                actor.UserBearer,
                ct
            );
        }
        if (name == "find_available_lessons")
        {
            var query = string.Join(
                '&',
                args.EnumerateObject()
                    .Where(p => p.Name != "schoolId")
                    .Select(p => Uri.EscapeDataString(p.Name) + "=" + Uri.EscapeDataString(p.Value.ToString()))
            );
            return await transport.SendAsync(
                options.BusinessApiBaseUrl,
                $"api/v1/schools/{school:D}/availability?{query}",
                HttpMethod.Get,
                null,
                actor.UserBearer,
                ct
            );
        }
        throw McpErrors.Invalid("TOOL_NOT_ALLOWED");
    }

    /// <summary>
    /// Names and identifiers of the school's branches, groups, people and vehicles from their owners. Each owner decides
    /// what the caller may see; a part it refuses is reported as unavailable instead of failing the whole answer.
    /// </summary>
    private async Task<JsonElement> SchoolResourcesAsync(Guid school, McpActor actor, CancellationToken ct)
    {
        const int limit = 40;
        var unavailable = new List<string>();
        var schoolToken = await delegated.ForOwnerAsync(actor, "school-management", "mcp.get_school_resources", ct);
        var vehicleToken = await delegated.ForOwnerAsync(actor, "vehicle-management", "mcp.get_school_resources", ct);
        async Task<JsonElement?> Part(string part, string path, string token)
        {
            try
            {
                return await transport.SendAsync(options.BusinessApiBaseUrl, path, HttpMethod.Get, null, token, ct);
            }
            catch (NotFoundException)
            {
                unavailable.Add(part);
                return null;
            }
        }
        static object? Text(JsonElement item, string key) =>
            item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        static IEnumerable<JsonElement> Items(JsonElement? list, Guid school) =>
            list is { ValueKind: JsonValueKind.Array } array
                ? array
                    .EnumerateArray()
                    .Where(e =>
                        !e.TryGetProperty("schoolId", out var owner)
                        || owner.ValueKind != JsonValueKind.String
                        || owner.GetGuid() == school
                    )
                    .Take(limit)
                : [];
        var branches = await Part("branches", $"api/v1/schools/{school:D}/branches", schoolToken);
        var groups = await Part("groups", $"api/v1/schools/{school:D}/groups", schoolToken);
        var people = await Part("people", $"api/v1/schools/{school:D}/people", schoolToken);
        var vehicles = await Part("vehicles", $"api/v1/schools/{school:D}/vehicles?limit={limit}", vehicleToken);
        return Wire.Element(
            new
            {
                branches = Items(branches, school)
                    .Select(b => new
                    {
                        branchId = Text(b, "branchId"),
                        name = Text(b, "name"),
                        city = Text(b, "city"),
                        status = Text(b, "status"),
                    })
                    .ToArray(),
                groups = Items(groups, school)
                    .Select(g => new
                    {
                        groupId = Text(g, "groupId"),
                        branchId = Text(g, "branchId"),
                        name = Text(g, "name"),
                        categoryCode = Text(g, "categoryCode"),
                    })
                    .ToArray(),
                people = people is null
                    ? null
                    : Items(people, school)
                        .Select(p => new
                        {
                            userId = Text(p, "userId"),
                            firstName = Text(p, "firstName"),
                            lastName = Text(p, "lastName"),
                            roles = p.TryGetProperty("roles", out var roles) && roles.ValueKind == JsonValueKind.Array
                                ? roles
                                    .EnumerateArray()
                                    .Where(r => r.ValueKind == JsonValueKind.String)
                                    .Select(r => r.GetString())
                                    .ToArray()
                                : [],
                            studentId = Text(p, "studentId"),
                            teacherId = Text(p, "teacherId"),
                        })
                        .ToArray(),
                vehicles = vehicles is null
                    ? null
                    : Items(
                            vehicles is { } page
                            && page.ValueKind == JsonValueKind.Object
                            && page.TryGetProperty("items", out var found)
                                ? found
                                : null,
                            school
                        )
                        .Select(v => new
                        {
                            vehicleId = Text(v, "vehicleId"),
                            branchId = Text(v, "branchId"),
                            registrationNumber = Text(v, "registrationNumber"),
                            manufacturer = Text(v, "manufacturer"),
                            model = Text(v, "model"),
                            transmission = Text(v, "transmission"),
                            status = Text(v, "status"),
                            categories = v.TryGetProperty("categories", out var categories)
                            && categories.ValueKind == JsonValueKind.Array
                                ? categories
                                    .EnumerateArray()
                                    .Where(c => c.ValueKind == JsonValueKind.String)
                                    .Select(c => c.GetString())
                                    .ToArray()
                                : [],
                            teacherIds = v.TryGetProperty("teacherAssignments", out var assignments)
                            && assignments.ValueKind == JsonValueKind.Array
                                ? assignments
                                    .EnumerateArray()
                                    .Select(a => Text(a, "teacherId"))
                                    .Where(t => t is not null)
                                    .ToArray()
                                : [],
                        })
                        .ToArray(),
                unavailable,
            }
        );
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
        actor = actor with { UserBearer = await delegated.ForOwnerAsync(actor, "scheduling", "mcp." + name, ct) };
        JsonElement result;
        if (name == "preview_lesson_booking")
        {
            Guid? Optional(string key) => args.TryGetProperty(key, out var value) ? value.GetGuid() : null;
            // The same owner route previews a practical lesson (learner and vehicle) and a theory lesson (group).
            var body = new
            {
                schoolId = school,
                branchId = args.GetProperty("branchId").GetGuid(),
                enrollmentId = Optional("enrollmentId"),
                studentId = Optional("studentId"),
                groupId = Optional("groupId"),
                teacherId = args.GetProperty("teacherId").GetGuid(),
                vehicleId = Optional("vehicleId"),
                category = args.GetProperty("category").GetString(),
                startsAt = args.GetProperty("startsAt").GetDateTimeOffset().ToUniversalTime(),
                endsAt = args.GetProperty("endsAt").GetDateTimeOffset().ToUniversalTime(),
            };
            result = await transport.SendAsync(
                options.BusinessApiBaseUrl,
                "api/v1/lessons/booking-previews",
                HttpMethod.Post,
                body,
                actor.UserBearer,
                ct
            );
        }
        else if (name == "preview_lesson_rescheduling")
        {
            var lesson = args.GetProperty("lessonId").GetGuid();
            var body = new
            {
                expectedVersion = args.GetProperty("expectedVersion").GetInt32(),
                startsAt = args.GetProperty("startsAt").GetDateTimeOffset().ToUniversalTime(),
                endsAt = args.GetProperty("endsAt").GetDateTimeOffset().ToUniversalTime(),
                reason = args.GetProperty("reason").GetString(),
            };
            result = await transport.SendAsync(
                options.BusinessApiBaseUrl,
                $"api/v1/lessons/{lesson:D}/rescheduling-previews?schoolId={school:D}",
                HttpMethod.Post,
                body,
                actor.UserBearer,
                ct
            );
            // The lesson must be the one the caller named: same learner for a practical lesson, same group for a theory lesson.
            var subject = args.TryGetProperty("groupId", out _) ? "groupId" : "enrollmentId";
            if (
                !result.GetProperty("arguments").TryGetProperty(subject, out var owned)
                || owned.ValueKind != JsonValueKind.String
                || owned.GetGuid() != args.GetProperty(subject).GetGuid()
            )
            {
                throw McpErrors.Missing();
            }
        }
        else
        {
            throw McpErrors.Invalid("TOOL_NOT_ALLOWED");
        }

        if (result.GetProperty("arguments").GetProperty("schoolId").GetGuid() != school)
        {
            throw McpErrors.Dependency("OWNER_PREVIEW_INVALID");
        }

        return result.Deserialize<OwnerPreview>(Wire.Json) ?? throw McpErrors.Dependency("OWNER_PREVIEW_INVALID");
    }
}
