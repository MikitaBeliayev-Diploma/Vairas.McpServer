namespace Vairas.McpServer.Business.Tests.Infrastructure;

/// <summary>Arguments every tool accepts, for tests that are not about the arguments themselves.</summary>
internal static class ToolSamples
{
    public static JsonElement Arguments(string name)
    {
        var id = Guid.NewGuid();
        var starts = DateTimeOffset.UtcNow.AddDays(1);
        return name switch
        {
            "get_my_enrollments" or "get_school_resources" => Wire.Element(new { }),
            "get_my_lessons" => Wire.Element(new { from = starts, to = starts.AddDays(1) }),
            "get_student_training_progress" => Wire.Element(new { enrollmentId = id }),
            "find_available_lessons" => Wire.Element(
                new
                {
                    branchId = id,
                    teacherId = id,
                    category = "B",
                    from = starts,
                    to = starts.AddHours(1),
                    durationMinutes = 45,
                }
            ),
            "preview_lesson_booking" => Wire.Element(
                new
                {
                    branchId = id,
                    enrollmentId = id,
                    studentId = id,
                    teacherId = id,
                    vehicleId = id,
                    category = "B",
                    startsAt = starts,
                    endsAt = starts.AddMinutes(45),
                }
            ),
            _ => Wire.Element(
                new
                {
                    lessonId = id,
                    enrollmentId = id,
                    expectedVersion = 1,
                    startsAt = starts,
                    endsAt = starts.AddMinutes(45),
                    reason = "Synthetic advisory move",
                }
            ),
        };
    }
}
