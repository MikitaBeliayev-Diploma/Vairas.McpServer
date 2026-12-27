namespace Vairas.McpServer.Tests.Integrations;

/// <summary>
/// The real owner client over the real transport and token exchange; only the HTTP answers of the owner services are
/// set up by the test.
/// </summary>
[Category("Unit")]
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

    [TestCase(300, 30)]
    [TestCase(10, 10)]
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
        Assert.That(admitted.UserId, Is.EqualTo(UserId));
        Assert.That(admitted.ValidUntil, Is.EqualTo(clock.GetUtcNow().AddSeconds(expectedSeconds)));
        var session = Call(http, "/internal/v1/sessions/validate");
        Assert.That(session.Origin, Is.EqualTo(Auth));
        Assert.That(session.Bearer, Is.EqualTo(WorkloadTokenMocks.Value));
        Assert.That(session.Json().GetProperty("identityId").GetGuid(), Is.EqualTo(actor.IdentityId));
        Assert.That(session.Json().GetProperty("sessionId").GetGuid(), Is.EqualTo(actor.SessionId));
        var profile = Call(http, "/api/v1/users/me");
        Assert.That(profile.Origin, Is.EqualTo(Api));
        Assert.That(profile.Bearer, Is.EqualTo("delegated:https://localhost:7001/:mcp.context.read"));
    }

    [TestCase("identity", 503, "IDENTITY_BINDING_INVALID")]
    [TestCase("session", 503, "IDENTITY_BINDING_INVALID")]
    [TestCase("inactive", 401, "SESSION_INVALID")]
    [TestCase("expired", 503, "ADMISSION_EXPIRED")]
    [TestCase("noUser", 503, "IDENTITY_BINDING_INVALID")]
    [TestCase("otherUser", 503, "IDENTITY_BINDING_INVALID")]
    [TestCase("suspended", 403, "PROFILE_INACTIVE")]
    [TestCase("forbidden", 403, "PROFILE_INACTIVE")]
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
        var error = await Expect.ThrowsBusinessAsync(() => Client(http).ReadmitAsync(asked, default));
        Assert.That(error.HttpStatus(), Is.EqualTo(status));
        Assert.That(error.Reason.Code, Is.EqualTo(code));
    }

    [Test]
    public async Task Access_is_what_the_school_service_answers_for_this_person()
    {
        var granted = new SchoolAccess(SchoolId, UserId, true, false, new('a', 64), clock.GetUtcNow().AddSeconds(30));
        var http = Owners(call =>
            call.Path == "/internal/v1/assistant/access" ? OwnerHttp.Json(Wire.Element(granted).GetRawText()) : null
        );
        var access = await Client(http).AccessAsync(SchoolId, actor with { UserId = UserId }, default);
        Assert.That(access, Is.EqualTo(granted));
        var call = Expect.Single(http.Calls);
        Assert.That(call.Origin, Is.EqualTo(School));
        Assert.That(call.Bearer, Is.EqualTo(WorkloadTokenMocks.Value));
        Assert.That(call.Json().GetProperty("schoolId").GetGuid(), Is.EqualTo(SchoolId));
        Assert.That(call.Json().GetProperty("actorUserId").GetGuid(), Is.EqualTo(UserId));
    }

    [Test]
    public async Task An_empty_access_answer_is_refused()
    {
        var http = Owners(_ => OwnerHttp.Json("null"));
        var error = await Expect.ThrowsBusinessAsync(() => Client(http).AccessAsync(SchoolId, actor, default));
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_RESPONSE_INVALID"));
    }

    [TestCase(null, "/api/v1/users/me/enrollments")]
    [TestCase("mine", "/api/v1/users/me/enrollments")]
    [TestCase("school", "/api/v1/users/me/enrollments?scope=school&schoolId={school}")]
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
        var enrollment = Expect.Single(result.GetProperty("enrollments").EnumerateArray());
        Assert.That(enrollment.GetProperty("enrollmentId").GetGuid(), Is.EqualTo(mine.enrollmentId));
        var call = Call(http, "/api/v1/users/me/enrollments");
        Assert.That(call.Path, Is.EqualTo(path.Replace("{school}", SchoolId.ToString("D"))));
        Assert.That(call.Bearer, Is.EqualTo("delegated:https://localhost:7200/:mcp.get_my_enrollments"));
    }

    [TestCase(null, "")]
    [TestCase("school", "&scope=school")]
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
        var lesson = Expect.Single(result.GetProperty("lessons").EnumerateArray());
        Assert.That(lesson.GetProperty("lessonId").GetGuid(), Is.EqualTo(mine.lessonId));
        var call = Call(http, "/api/v1/users/me/lessons");
        Assert.That(
            call.Path,
            Is.EqualTo(
                $"/api/v1/users/me/lessons?schoolId={SchoolId:D}&from={Uri.EscapeDataString("2030-01-07T00:00:00.0000000+00:00")}"
                    + $"&to={Uri.EscapeDataString("2030-01-14T00:00:00.0000000+00:00")}{suffix}"
            )
        );
        Assert.That(call.Bearer, Is.EqualTo("delegated:https://localhost:7300/:mcp.get_my_lessons"));
    }

    [Test]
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
        Assert.That(result.GetProperty("completedLessons").GetInt32(), Is.EqualTo(7));
        var call = Call(http, "/api/v1/student-trainings/");
        Assert.That(call.Path, Is.EqualTo($"/api/v1/student-trainings/{enrollment:D}/progress?schoolId={SchoolId:D}"));
        Assert.That(call.Bearer, Is.EqualTo("delegated:https://localhost:7500/:mcp.get_student_training_progress"));
    }

    [Test]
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
        Assert.That(result.GetProperty("slots").ValueKind, Is.EqualTo(JsonValueKind.Array));
        var call = Call(http, "/api/v1/schools/");
        var query = call.Path[(call.Path.IndexOf('?') + 1)..].Split('&').Select(Uri.UnescapeDataString).ToArray();
        Assert.That(call.Path, Does.StartWith($"/api/v1/schools/{SchoolId:D}/availability?"));
        Assert.That(query, Does.Contain($"branchId={branch:D}"));
        Assert.That(query, Does.Contain($"teacherId={teacher:D}"));
        Assert.That(query, Does.Contain("category=B"));
        Assert.That(query, Does.Contain("durationMinutes=45"));
        Assert.That(query.Any(part => part.StartsWith("schoolId=", StringComparison.Ordinal)), Is.False);
        Assert.That(call.Bearer, Is.EqualTo("delegated:https://localhost:7300/:mcp.find_available_lessons"));
    }

    [Test]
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
        var foundBranch = Expect.Single(result.GetProperty("branches").EnumerateArray());
        Assert.That(foundBranch.GetProperty("branchId").GetString(), Is.EqualTo(branch));
        Assert.That(foundBranch.GetProperty("city").GetString(), Is.EqualTo("Vilnius"));
        Assert.That(foundBranch.TryGetProperty("internalNote", out _), Is.False);
        Assert.That(
            Expect.Single(result.GetProperty("groups").EnumerateArray()).GetProperty("categoryCode").GetString(),
            Is.EqualTo("B")
        );
        var person = Expect.Single(result.GetProperty("people").EnumerateArray());
        Assert.That(
            person.GetProperty("roles").EnumerateArray().Select(role => role.GetString()),
            Is.EqualTo(["Teacher"])
        );
        Assert.That(person.GetProperty("teacherId").GetString(), Is.EqualTo(teacher));
        Assert.That(person.GetProperty("studentId").ValueKind, Is.EqualTo(JsonValueKind.Null));
        var vehicle = Expect.Single(result.GetProperty("vehicles").EnumerateArray());
        Assert.That(vehicle.GetProperty("registrationNumber").GetString(), Is.EqualTo("ABC123"));
        Assert.That(
            vehicle.GetProperty("categories").EnumerateArray().Select(category => category.GetString()),
            Is.EqualTo(["B"])
        );
        Assert.That(
            vehicle.GetProperty("teacherIds").EnumerateArray().Select(id => id.GetString()),
            Is.EqualTo([teacher])
        );
        Assert.That(result.GetProperty("unavailable").EnumerateArray(), Is.Empty);
        Assert.That(
            Call(http, "/branches").Bearer,
            Is.EqualTo("delegated:https://localhost:7200/:mcp.get_school_resources")
        );
        Assert.That(
            Call(http, "/vehicles").Bearer,
            Is.EqualTo("delegated:https://localhost:7400/:mcp.get_school_resources")
        );
        Assert.That(Call(http, "/vehicles").Path, Does.EndWith("/vehicles?limit=40"));
    }

    [Test]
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
        Assert.That(result.GetProperty("people").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(result.GetProperty("vehicles").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(result.GetProperty("branches").EnumerateArray(), Is.Empty);
        Assert.That(
            result.GetProperty("unavailable").EnumerateArray().Select(part => part.GetString()),
            Is.EqualTo(["people", "vehicles"])
        );
    }

    [Test]
    public async Task A_tool_outside_the_catalogue_is_refused_without_a_call()
    {
        var http = Owners(_ => null);
        var error = await Expect.ThrowsBusinessAsync(() =>
            Client(http).ReadToolAsync("delete_lesson", Wire.Element(new { }), SchoolId, actor, default)
        );
        Assert.That(error.HttpStatus(), Is.EqualTo(400));
        Assert.That(error.Reason.Code, Is.EqualTo("TOOL_NOT_ALLOWED"));
        Assert.That(http.Calls, Is.Empty);
    }

    [Test]
    public async Task A_preview_tool_is_not_a_read_tool()
    {
        var http = Owners(_ => null);
        var error = await Expect.ThrowsBusinessAsync(() =>
            Client(http)
                .ReadToolAsync(
                    "preview_lesson_rescheduling",
                    Rescheduling(Guid.NewGuid(), "enrollmentId", Guid.NewGuid()),
                    SchoolId,
                    actor,
                    default
                )
        );
        Assert.That(error.Reason.Code, Is.EqualTo("TOOL_NOT_ALLOWED"));
        Assert.That(http.Calls, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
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
        Assert.That(preview.Kind, Is.EqualTo("Booking"));
        Assert.That(preview.Arguments.GetProperty("schoolId").GetGuid(), Is.EqualTo(SchoolId));
        var call = Call(http, "/api/v1/lessons/booking-previews");
        var body = call.Json();
        Assert.That(call.Method, Is.EqualTo("POST"));
        Assert.That(call.Bearer, Is.EqualTo("delegated:https://localhost:7300/:mcp.preview_lesson_booking"));
        Assert.That(body.GetProperty("schoolId").GetGuid(), Is.EqualTo(SchoolId));
        Assert.That(body.GetProperty("branchId").GetGuid(), Is.EqualTo(branch));
        Assert.That(body.GetProperty("teacherId").GetGuid(), Is.EqualTo(teacher));
        Assert.That(
            body.GetProperty("startsAt").GetDateTimeOffset(),
            Is.EqualTo(new DateTimeOffset(2030, 1, 7, 8, 0, 0, TimeSpan.Zero))
        );
        Assert.That(body.GetProperty("endsAt").GetDateTimeOffset().Offset, Is.EqualTo(TimeSpan.Zero));
        Assert.That(body.GetProperty(theory ? "groupId" : "enrollmentId").GetGuid(), Is.EqualTo(subject));
        Assert.That(body.GetProperty(theory ? "vehicleId" : "groupId").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [TestCase("enrollmentId")]
    [TestCase("groupId")]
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
        Assert.That(preview.Kind, Is.EqualTo("Rescheduling"));
        var call = Call(http, "/rescheduling-previews");
        var body = call.Json();
        Assert.That(call.Path, Is.EqualTo($"/api/v1/lessons/{lesson:D}/rescheduling-previews?schoolId={SchoolId:D}"));
        Assert.That(call.Bearer, Is.EqualTo("delegated:https://localhost:7300/:mcp.preview_lesson_rescheduling"));
        Assert.That(body.GetProperty("expectedVersion").GetInt32(), Is.EqualTo(3));
        Assert.That(body.GetProperty("reason").GetString(), Is.EqualTo("Teacher is ill"));
        Assert.That(
            body.GetProperty("startsAt").GetDateTimeOffset(),
            Is.EqualTo(new DateTimeOffset(2030, 1, 8, 9, 0, 0, TimeSpan.Zero))
        );
    }

    [TestCase("other")]
    [TestCase("absent")]
    [TestCase("notText")]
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
        var error = await Expect.ThrowsBusinessAsync(() =>
            Client(http)
                .PreviewAsync(
                    "preview_lesson_rescheduling",
                    Rescheduling(Guid.NewGuid(), "enrollmentId", asked),
                    SchoolId,
                    actor,
                    default
                )
        );
        Assert.That(error.HttpStatus(), Is.EqualTo(404));
        Assert.That(error.Reason.Code, Is.EqualTo("RESOURCE_NOT_AVAILABLE"));
    }

    [Test]
    public async Task A_preview_the_owner_prepared_for_another_school_is_refused()
    {
        var owner = Guid.NewGuid();
        var http = Owners(call =>
            call.Path.Contains("/rescheduling-previews", StringComparison.Ordinal)
                ? Preview("Rescheduling", Guid.NewGuid(), "enrollmentId", owner)
                : null
        );
        var error = await Expect.ThrowsBusinessAsync(() =>
            Client(http)
                .PreviewAsync(
                    "preview_lesson_rescheduling",
                    Rescheduling(Guid.NewGuid(), "enrollmentId", owner),
                    SchoolId,
                    actor,
                    default
                )
        );
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_PREVIEW_INVALID"));
    }

    [Test]
    public async Task A_read_tool_is_not_a_preview_tool()
    {
        var http = Owners(_ => null);
        var arguments = Wire.Element(new { from = "2030-01-07T00:00:00Z", to = "2030-01-08T00:00:00Z" });
        var error = await Expect.ThrowsBusinessAsync(() =>
            Client(http).PreviewAsync("get_my_lessons", arguments, SchoolId, actor, default)
        );
        Assert.That(error.HttpStatus(), Is.EqualTo(400));
        Assert.That(error.Reason.Code, Is.EqualTo("TOOL_NOT_ALLOWED"));
        Assert.That(http.Calls.Any(call => call.Path != "/connect/token"), Is.False);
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
    private static OwnerHttp Owners(Func<OwnerCall, HttpResponseMessage?> answer)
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

    private static OwnerCall Call(OwnerHttp http, string pathPart)
    {
        return Expect.Single(http.Calls, call => call.Path.Contains(pathPart, StringComparison.Ordinal));
    }

    private McpOwners Client(OwnerHttp http)
    {
        var options = new DependencyOptions { ClientSecret = "synthetic-secret" };
        var transport = new OwnerTransport(http.Client(), WorkloadTokenMocks.Fixed(), new HttpContextAccessor());
        var delegated = new DelegatedTokens(http.Client(), options);
        return new(transport, options, delegated, new SchoolResourcesReader(transport, options, delegated), clock);
    }
}
