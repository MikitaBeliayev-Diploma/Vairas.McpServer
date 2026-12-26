using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;
using Vairas.McpServer.Business;
using Vairas.McpServer.Configuration.Options;
using Vairas.McpServer.Integrations;
using Xunit;

namespace Vairas.McpServer.Tests;

/// <summary>
/// The real owner client over the real transport and token exchange; only the HTTP answers of the owner services are
/// set up by the test.
/// </summary>
[Trait("Category", "Unit")]
public sealed class McpOwnersTests
{
    private const string Auth = "https://localhost:7100";
    private const string School = "https://localhost:7200";
    private const string Api = "https://localhost:7000";

    private static readonly Guid SchoolId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));

    private readonly McpActor actor = new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.Empty,
        "user-token",
        DateTimeOffset.MaxValue,
        SchoolId,
        []
    );

    [Theory]
    [InlineData(300, 30)]
    [InlineData(10, 10)]
    public async Task Readmission_confirms_the_session_and_the_profile_and_is_valid_for_30_seconds_at_most(
        int sessionSeconds,
        int expectedSeconds
    )
    {
        var http = Owners(call =>
            call.Path switch
            {
                "/internal/v1/sessions/validate" => Session(validSeconds: sessionSeconds),
                "/api/v1/users/me" => OwnerHttp.Json(new { userId = UserId, status = "Active" }),
                _ => null,
            }
        );
        var admitted = await Client(http).ReadmitAsync(actor, default);
        Assert.Equal(UserId, admitted.UserId);
        Assert.Equal(clock.GetUtcNow().AddSeconds(expectedSeconds), admitted.ValidUntil);
        var session = Call(http, "/internal/v1/sessions/validate");
        Assert.Equal(Auth, session.Origin);
        Assert.Equal(FixedWorkloadToken.Value, session.Bearer);
        Assert.Equal(actor.IdentityId, session.Json().GetProperty("identityId").GetGuid());
        Assert.Equal(actor.SessionId, session.Json().GetProperty("sessionId").GetGuid());
        var profile = Call(http, "/api/v1/users/me");
        Assert.Equal(Api, profile.Origin);
        Assert.Equal("delegated:https://localhost:7001/:mcp.context.read", profile.Bearer);
    }

    [Theory]
    [InlineData("identity", 503, "IDENTITY_BINDING_INVALID")]
    [InlineData("session", 503, "IDENTITY_BINDING_INVALID")]
    [InlineData("inactive", 401, "SESSION_INVALID")]
    [InlineData("expired", 503, "ADMISSION_EXPIRED")]
    [InlineData("noUser", 503, "IDENTITY_BINDING_INVALID")]
    [InlineData("otherUser", 503, "IDENTITY_BINDING_INVALID")]
    [InlineData("suspended", 403, "PROFILE_INACTIVE")]
    [InlineData("forbidden", 403, "PROFILE_INACTIVE")]
    public async Task Readmission_is_refused_when_the_session_or_the_profile_is_not_the_admitted_one(
        string variant,
        int status,
        string code
    )
    {
        var http = Owners(call =>
            call.Path switch
            {
                "/internal/v1/sessions/validate" => variant switch
                {
                    "identity" => Session(identityId: Guid.NewGuid()),
                    "session" => Session(sessionId: Guid.NewGuid()),
                    "inactive" => Session(active: false),
                    "expired" => Session(validSeconds: 0),
                    _ => Session(),
                },
                "/api/v1/users/me" => variant switch
                {
                    "noUser" => OwnerHttp.Json(new { userId = Guid.Empty, status = "Active" }),
                    "suspended" => OwnerHttp.Json(new { userId = UserId, status = "Suspended" }),
                    "forbidden" => new(HttpStatusCode.Forbidden),
                    _ => OwnerHttp.Json(new { userId = UserId, status = "Active" }),
                },
                _ => null,
            }
        );
        var asked = variant == "otherUser" ? actor with { UserId = Guid.NewGuid() } : actor;
        var error = await Errors.ThrowsBusinessAsync(() => Client(http).ReadmitAsync(asked, default));
        Assert.Equal(status, error.HttpStatus());
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Access_is_what_the_school_service_answers_for_this_person()
    {
        var granted = new SchoolAccess(SchoolId, UserId, true, false, new('a', 64), clock.GetUtcNow().AddSeconds(30));
        var http = Owners(call =>
            call.Path == "/internal/v1/assistant/access" ? OwnerHttp.Json(Wire.Element(granted).GetRawText()) : null
        );
        var access = await Client(http).AccessAsync(SchoolId, actor with { UserId = UserId }, default);
        Assert.Equal(granted, access);
        var call = Assert.Single(http.Calls);
        Assert.Equal(School, call.Origin);
        Assert.Equal(FixedWorkloadToken.Value, call.Bearer);
        Assert.Equal(SchoolId, call.Json().GetProperty("schoolId").GetGuid());
        Assert.Equal(UserId, call.Json().GetProperty("actorUserId").GetGuid());
    }

    [Fact]
    public async Task An_empty_access_answer_is_refused()
    {
        var http = Owners(_ => OwnerHttp.Json("null"));
        var error = await Errors.ThrowsBusinessAsync(() => Client(http).AccessAsync(SchoolId, actor, default));
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("OWNER_RESPONSE_INVALID", error.Code);
    }

    [Theory]
    [InlineData(null, "/api/v1/users/me/enrollments")]
    [InlineData("mine", "/api/v1/users/me/enrollments")]
    [InlineData("school", "/api/v1/users/me/enrollments?scope=school&schoolId={school}")]
    public async Task Enrollments_are_read_from_the_school_owner_and_limited_to_the_selected_school(
        string? scope,
        string path
    )
    {
        var mine = new { enrollmentId = Guid.NewGuid(), schoolId = SchoolId };
        var http = Owners(call =>
            call.Path.StartsWith("/api/v1/users/me/enrollments", StringComparison.Ordinal)
                ? OwnerHttp.Json(new[] { mine, new { enrollmentId = Guid.NewGuid(), schoolId = Guid.NewGuid() } })
                : null
        );
        var arguments = scope is null ? Wire.Element(new { }) : Wire.Element(new { scope });
        var result = await Client(http).ReadToolAsync("get_my_enrollments", arguments, SchoolId, actor, default);
        var enrollment = Assert.Single(result.GetProperty("enrollments").EnumerateArray());
        Assert.Equal(mine.enrollmentId, enrollment.GetProperty("enrollmentId").GetGuid());
        var call = Call(http, "/api/v1/users/me/enrollments");
        Assert.Equal(path.Replace("{school}", SchoolId.ToString("D")), call.Path);
        Assert.Equal("delegated:https://localhost:7200/:mcp.get_my_enrollments", call.Bearer);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("school", "&scope=school")]
    public async Task Lessons_are_read_for_the_window_and_limited_to_the_selected_school(string? scope, string suffix)
    {
        var mine = new { lessonId = Guid.NewGuid(), schoolId = SchoolId };
        var http = Owners(call =>
            call.Path.StartsWith("/api/v1/users/me/lessons", StringComparison.Ordinal)
                ? OwnerHttp.Json(new[] { mine, new { lessonId = Guid.NewGuid(), schoolId = Guid.NewGuid() } })
                : null
        );
        var arguments = Wire.Element(
            new Dictionary<string, string?>
            {
                ["from"] = "2030-01-07T00:00:00Z",
                ["to"] = "2030-01-14T00:00:00Z",
                ["scope"] = scope,
            }
                .Where(pair => pair.Value is not null)
                .ToDictionary()
        );
        var result = await Client(http).ReadToolAsync("get_my_lessons", arguments, SchoolId, actor, default);
        var lesson = Assert.Single(result.GetProperty("lessons").EnumerateArray());
        Assert.Equal(mine.lessonId, lesson.GetProperty("lessonId").GetGuid());
        var call = Call(http, "/api/v1/users/me/lessons");
        Assert.Equal(
            $"/api/v1/users/me/lessons?schoolId={SchoolId:D}&from={Uri.EscapeDataString("2030-01-07T00:00:00.0000000+00:00")}"
                + $"&to={Uri.EscapeDataString("2030-01-14T00:00:00.0000000+00:00")}{suffix}",
            call.Path
        );
        Assert.Equal("delegated:https://localhost:7300/:mcp.get_my_lessons", call.Bearer);
    }

    [Fact]
    public async Task Training_progress_is_returned_as_the_learning_owner_answers_it()
    {
        var enrollment = Guid.NewGuid();
        var http = Owners(call =>
            call.Path.Contains("/progress", StringComparison.Ordinal)
                ? OwnerHttp.Json(new { completedLessons = 7 })
                : null
        );
        var result = await Client(http)
            .ReadToolAsync(
                "get_student_training_progress",
                Wire.Element(new { enrollmentId = enrollment }),
                SchoolId,
                actor,
                default
            );
        Assert.Equal(7, result.GetProperty("completedLessons").GetInt32());
        var call = Call(http, "/api/v1/student-trainings/");
        Assert.Equal($"/api/v1/student-trainings/{enrollment:D}/progress?schoolId={SchoolId:D}", call.Path);
        Assert.Equal("delegated:https://localhost:7500/:mcp.get_student_training_progress", call.Bearer);
    }

    [Fact]
    public async Task Available_lessons_are_asked_for_with_every_argument_but_the_school()
    {
        var branch = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        var http = Owners(call =>
            call.Path.Contains("/availability", StringComparison.Ordinal)
                ? OwnerHttp.Json(new { slots = Array.Empty<object>() })
                : null
        );
        var arguments = Wire.Element(
            new
            {
                schoolId = SchoolId,
                branchId = branch,
                teacherId = teacher,
                category = "B",
                from = "2030-01-07T08:00:00Z",
                to = "2030-01-08T08:00:00Z",
                durationMinutes = 45,
            }
        );
        var result = await Client(http).ReadToolAsync("find_available_lessons", arguments, SchoolId, actor, default);
        Assert.Equal(JsonValueKind.Array, result.GetProperty("slots").ValueKind);
        var call = Call(http, "/api/v1/schools/");
        var query = call.Path[(call.Path.IndexOf('?') + 1)..].Split('&').Select(Uri.UnescapeDataString).ToArray();
        Assert.StartsWith($"/api/v1/schools/{SchoolId:D}/availability?", call.Path);
        Assert.Contains($"branchId={branch:D}", query);
        Assert.Contains($"teacherId={teacher:D}", query);
        Assert.Contains("category=B", query);
        Assert.Contains("durationMinutes=45", query);
        Assert.DoesNotContain(query, part => part.StartsWith("schoolId=", StringComparison.Ordinal));
        Assert.Equal("delegated:https://localhost:7300/:mcp.find_available_lessons", call.Bearer);
    }

    [Fact]
    public async Task School_resources_are_gathered_from_their_owners_and_shaped_for_the_assistant()
    {
        var branch = Guid.NewGuid().ToString("D");
        var teacher = Guid.NewGuid().ToString("D");
        var http = Owners(call =>
            call.Path switch
            {
                var path when path.EndsWith("/branches", StringComparison.Ordinal) => OwnerHttp.Json(
                    new object[]
                    {
                        new
                        {
                            branchId = branch,
                            schoolId = SchoolId,
                            name = "Centre",
                            city = "Vilnius",
                            status = "Active",
                            internalNote = "hidden",
                        },
                        new
                        {
                            branchId = Guid.NewGuid(),
                            schoolId = Guid.NewGuid(),
                            name = "Other school",
                        },
                    }
                ),
                var path when path.EndsWith("/groups", StringComparison.Ordinal) => OwnerHttp.Json(
                    new[]
                    {
                        new
                        {
                            groupId = "g-1",
                            branchId = branch,
                            name = "B evening",
                            categoryCode = "B",
                        },
                    }
                ),
                var path when path.EndsWith("/people", StringComparison.Ordinal) => OwnerHttp.Json(
                    new[]
                    {
                        new
                        {
                            userId = "u-1",
                            firstName = "Jonas",
                            lastName = "Jonaitis",
                            roles = new object[] { "Teacher", 5 },
                            teacherId = teacher,
                        },
                    }
                ),
                var path when path.Contains("/vehicles", StringComparison.Ordinal) => OwnerHttp.Json(
                    new
                    {
                        items = new[]
                        {
                            new
                            {
                                vehicleId = "v-1",
                                branchId = branch,
                                registrationNumber = "ABC123",
                                manufacturer = "Toyota",
                                model = "Corolla",
                                transmission = "Manual",
                                status = "Active",
                                categories = new[] { "B" },
                                teacherAssignments = new object[]
                                {
                                    new { teacherId = teacher },
                                    new { note = "no teacher" },
                                },
                            },
                        },
                    }
                ),
                _ => null,
            }
        );
        var result = await Client(http)
            .ReadToolAsync("get_school_resources", Wire.Element(new { }), SchoolId, actor, default);
        var foundBranch = Assert.Single(result.GetProperty("branches").EnumerateArray());
        Assert.Equal(branch, foundBranch.GetProperty("branchId").GetString());
        Assert.Equal("Vilnius", foundBranch.GetProperty("city").GetString());
        Assert.False(foundBranch.TryGetProperty("internalNote", out _));
        Assert.Equal(
            "B",
            Assert.Single(result.GetProperty("groups").EnumerateArray()).GetProperty("categoryCode").GetString()
        );
        var person = Assert.Single(result.GetProperty("people").EnumerateArray());
        Assert.Equal(["Teacher"], person.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.Equal(teacher, person.GetProperty("teacherId").GetString());
        Assert.Equal(JsonValueKind.Null, person.GetProperty("studentId").ValueKind);
        var vehicle = Assert.Single(result.GetProperty("vehicles").EnumerateArray());
        Assert.Equal("ABC123", vehicle.GetProperty("registrationNumber").GetString());
        Assert.Equal(
            ["B"],
            vehicle.GetProperty("categories").EnumerateArray().Select(category => category.GetString())
        );
        Assert.Equal([teacher], vehicle.GetProperty("teacherIds").EnumerateArray().Select(id => id.GetString()));
        Assert.Empty(result.GetProperty("unavailable").EnumerateArray());
        Assert.Equal("delegated:https://localhost:7200/:mcp.get_school_resources", Call(http, "/branches").Bearer);
        Assert.Equal("delegated:https://localhost:7400/:mcp.get_school_resources", Call(http, "/vehicles").Bearer);
        Assert.EndsWith("/vehicles?limit=40", Call(http, "/vehicles").Path);
    }

    [Fact]
    public async Task A_part_of_the_school_resources_its_owner_refuses_is_reported_as_unavailable()
    {
        var http = Owners(call =>
            call.Path.EndsWith("/branches", StringComparison.Ordinal)
            || call.Path.EndsWith("/groups", StringComparison.Ordinal)
                ? OwnerHttp.Json("[]")
                : new(
                    call.Path.EndsWith("/people", StringComparison.Ordinal)
                        ? HttpStatusCode.Forbidden
                        : HttpStatusCode.NotFound
                )
        );
        var result = await Client(http)
            .ReadToolAsync("get_school_resources", Wire.Element(new { }), SchoolId, actor, default);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("people").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("vehicles").ValueKind);
        Assert.Empty(result.GetProperty("branches").EnumerateArray());
        Assert.Equal(
            ["people", "vehicles"],
            result.GetProperty("unavailable").EnumerateArray().Select(part => part.GetString())
        );
    }

    [Fact]
    public async Task A_tool_outside_the_catalogue_is_refused_without_a_call()
    {
        var http = Owners(_ => null);
        var error = await Errors.ThrowsBusinessAsync(() =>
            Client(http).ReadToolAsync("delete_lesson", Wire.Element(new { }), SchoolId, actor, default)
        );
        Assert.Equal(400, error.HttpStatus());
        Assert.Equal("TOOL_NOT_ALLOWED", error.Code);
        Assert.Empty(http.Calls);
    }

    [Fact]
    public async Task A_preview_tool_is_not_a_read_tool()
    {
        var http = Owners(_ => null);
        var error = await Errors.ThrowsBusinessAsync(() =>
            Client(http)
                .ReadToolAsync(
                    "preview_lesson_rescheduling",
                    Rescheduling(Guid.NewGuid(), "enrollmentId", Guid.NewGuid()),
                    SchoolId,
                    actor,
                    default
                )
        );
        Assert.Equal("TOOL_NOT_ALLOWED", error.Code);
        Assert.Empty(http.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_booking_preview_is_prepared_by_the_scheduling_owner_for_a_practical_or_a_theory_lesson(
        bool theory
    )
    {
        var branch = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var http = Owners(call =>
            call.Path == "/api/v1/lessons/booking-previews" ? Preview("Booking", SchoolId) : null
        );
        var fields = new Dictionary<string, object>
        {
            ["branchId"] = branch,
            ["teacherId"] = teacher,
            ["category"] = "B",
            ["startsAt"] = "2030-01-07T10:00:00+02:00",
            ["endsAt"] = "2030-01-07T10:45:00+02:00",
        };
        if (theory)
        {
            fields["groupId"] = subject;
        }
        else
        {
            fields["enrollmentId"] = subject;
            fields["studentId"] = Guid.NewGuid();
            fields["vehicleId"] = Guid.NewGuid();
        }

        var preview = await Client(http)
            .PreviewAsync("preview_lesson_booking", Wire.Element(fields), SchoolId, actor, default);
        Assert.Equal("Booking", preview.Kind);
        Assert.Equal(SchoolId, preview.Arguments.GetProperty("schoolId").GetGuid());
        var call = Call(http, "/api/v1/lessons/booking-previews");
        var body = call.Json();
        Assert.Equal("POST", call.Method);
        Assert.Equal("delegated:https://localhost:7300/:mcp.preview_lesson_booking", call.Bearer);
        Assert.Equal(SchoolId, body.GetProperty("schoolId").GetGuid());
        Assert.Equal(branch, body.GetProperty("branchId").GetGuid());
        Assert.Equal(teacher, body.GetProperty("teacherId").GetGuid());
        Assert.Equal(
            new DateTimeOffset(2030, 1, 7, 8, 0, 0, TimeSpan.Zero),
            body.GetProperty("startsAt").GetDateTimeOffset()
        );
        Assert.Equal(TimeSpan.Zero, body.GetProperty("endsAt").GetDateTimeOffset().Offset);
        Assert.Equal(subject, body.GetProperty(theory ? "groupId" : "enrollmentId").GetGuid());
        Assert.Equal(JsonValueKind.Null, body.GetProperty(theory ? "vehicleId" : "groupId").ValueKind);
    }

    [Theory]
    [InlineData("enrollmentId")]
    [InlineData("groupId")]
    public async Task A_rescheduling_preview_is_prepared_for_the_lesson_of_the_named_learner_or_group(string subject)
    {
        var lesson = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var http = Owners(call =>
            call.Path.Contains("/rescheduling-previews", StringComparison.Ordinal)
                ? Preview("Rescheduling", SchoolId, subject, owner)
                : null
        );
        var preview = await Client(http)
            .PreviewAsync(
                "preview_lesson_rescheduling",
                Rescheduling(lesson, subject, owner),
                SchoolId,
                actor,
                default
            );
        Assert.Equal("Rescheduling", preview.Kind);
        var call = Call(http, "/rescheduling-previews");
        var body = call.Json();
        Assert.Equal($"/api/v1/lessons/{lesson:D}/rescheduling-previews?schoolId={SchoolId:D}", call.Path);
        Assert.Equal("delegated:https://localhost:7300/:mcp.preview_lesson_rescheduling", call.Bearer);
        Assert.Equal(3, body.GetProperty("expectedVersion").GetInt32());
        Assert.Equal("Teacher is ill", body.GetProperty("reason").GetString());
        Assert.Equal(
            new DateTimeOffset(2030, 1, 8, 9, 0, 0, TimeSpan.Zero),
            body.GetProperty("startsAt").GetDateTimeOffset()
        );
    }

    [Theory]
    [InlineData("other")]
    [InlineData("absent")]
    [InlineData("notText")]
    public async Task A_rescheduling_preview_of_a_lesson_of_somebody_else_is_not_available(string variant)
    {
        var asked = Guid.NewGuid();
        var http = Owners(call =>
            call.Path.Contains("/rescheduling-previews", StringComparison.Ordinal)
                ? variant switch
                {
                    "other" => Preview("Rescheduling", SchoolId, "enrollmentId", Guid.NewGuid()),
                    "absent" => Preview("Rescheduling", SchoolId),
                    _ => Preview("Rescheduling", SchoolId, "enrollmentId", 5),
                }
                : null
        );
        var error = await Errors.ThrowsBusinessAsync(() =>
            Client(http)
                .PreviewAsync(
                    "preview_lesson_rescheduling",
                    Rescheduling(Guid.NewGuid(), "enrollmentId", asked),
                    SchoolId,
                    actor,
                    default
                )
        );
        Assert.Equal(404, error.HttpStatus());
        Assert.Equal("RESOURCE_NOT_AVAILABLE", error.Code);
    }

    [Fact]
    public async Task A_preview_the_owner_prepared_for_another_school_is_refused()
    {
        var owner = Guid.NewGuid();
        var http = Owners(call =>
            call.Path.Contains("/rescheduling-previews", StringComparison.Ordinal)
                ? Preview("Rescheduling", Guid.NewGuid(), "enrollmentId", owner)
                : null
        );
        var error = await Errors.ThrowsBusinessAsync(() =>
            Client(http)
                .PreviewAsync(
                    "preview_lesson_rescheduling",
                    Rescheduling(Guid.NewGuid(), "enrollmentId", owner),
                    SchoolId,
                    actor,
                    default
                )
        );
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("OWNER_PREVIEW_INVALID", error.Code);
    }

    [Fact]
    public async Task A_read_tool_is_not_a_preview_tool()
    {
        var http = Owners(_ => null);
        var arguments = Wire.Element(new { from = "2030-01-07T00:00:00Z", to = "2030-01-08T00:00:00Z" });
        var error = await Errors.ThrowsBusinessAsync(() =>
            Client(http).PreviewAsync("get_my_lessons", arguments, SchoolId, actor, default)
        );
        Assert.Equal(400, error.HttpStatus());
        Assert.Equal("TOOL_NOT_ALLOWED", error.Code);
        Assert.DoesNotContain(http.Calls, call => call.Path != "/connect/token");
    }

    private static JsonElement Rescheduling(Guid lesson, string subject, Guid owner)
    {
        return Wire.Element(
            new Dictionary<string, object>
            {
                ["lessonId"] = lesson,
                [subject] = owner,
                ["expectedVersion"] = 3,
                ["startsAt"] = "2030-01-08T09:00:00Z",
                ["endsAt"] = "2030-01-08T09:45:00Z",
                ["reason"] = "Teacher is ill",
            }
        );
    }

    private static HttpResponseMessage Preview(string kind, Guid school, string? subject = null, object? owner = null)
    {
        var arguments = new Dictionary<string, object> { ["schoolId"] = school };
        if (subject is not null)
        {
            arguments[subject] = owner!;
        }

        return OwnerHttp.Json(
            new
            {
                previewVersion = "1",
                kind,
                arguments,
                sourceRevisions = new { lesson = 3 },
                display = new { title = "Synthetic preview" },
            }
        );
    }

    private HttpResponseMessage Session(
        Guid? identityId = null,
        Guid? sessionId = null,
        bool active = true,
        int validSeconds = 300
    )
    {
        return OwnerHttp.Json(
            new
            {
                identityId = identityId ?? actor.IdentityId,
                sessionId = sessionId ?? actor.SessionId,
                active,
                validUntil = clock.GetUtcNow().AddSeconds(validSeconds),
            }
        );
    }

    /// <summary>
    /// The owner services of one test. The token exchange answers for every owner with a token that names the resource
    /// and the scope, so a test can tell which delegated token a call carried.
    /// </summary>
    private static OwnerHttp Owners(Func<OwnerHttp.Call, HttpResponseMessage?> answer)
    {
        return new(call =>
        {
            if (call.Path == "/connect/token")
            {
                var form = call.Form();
                return OwnerHttp.Json(
                    new
                    {
                        access_token = $"delegated:{form["resource"]}:{form["scope"]}",
                        issued_token_type = form["subject_token_type"],
                        token_type = "Bearer",
                        scope = form["scope"],
                        expires_in = 30,
                    }
                );
            }

            return answer(call) ?? new(HttpStatusCode.NotFound);
        });
    }

    private static OwnerHttp.Call Call(OwnerHttp http, string pathPart)
    {
        return Assert.Single(http.Calls, call => call.Path.Contains(pathPart, StringComparison.Ordinal));
    }

    private McpOwners Client(OwnerHttp http)
    {
        var options = new DependencyOptions { ClientSecret = "synthetic-secret" };
        var transport = new OwnerTransport(http, new FixedWorkloadToken(), new HttpContextAccessor());
        return new(transport, options, new DelegatedTokens(http, options), clock);
    }
}
