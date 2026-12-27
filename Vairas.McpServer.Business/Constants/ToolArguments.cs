namespace Vairas.McpServer.Business.Constants;

/// <summary>The names of the arguments the tools take, and the values of the ones that are a choice.</summary>
public static class ToolArguments
{
    public const string SchoolId = "schoolId";
    public const string BranchId = "branchId";
    public const string EnrollmentId = "enrollmentId";
    public const string StudentId = "studentId";
    public const string GroupId = "groupId";
    public const string TeacherId = "teacherId";
    public const string VehicleId = "vehicleId";
    public const string LessonId = "lessonId";
    public const string Category = "category";
    public const string From = "from";
    public const string To = "to";
    public const string StartsAt = "startsAt";
    public const string EndsAt = "endsAt";
    public const string DurationMinutes = "durationMinutes";
    public const string ExpectedVersion = "expectedVersion";
    public const string Reason = "reason";
    public const string Scope = "scope";

    /// <summary>The scope of a reading tool: what belongs to the caller.</summary>
    public const string OwnScope = "mine";

    /// <summary>The scope of a reading tool: what the caller may see in the school as a member of its staff.</summary>
    public const string SchoolScope = "school";

    /// <summary>Every argument whose name ends so is an identifier.</summary>
    public const string IdSuffix = "Id";
}
