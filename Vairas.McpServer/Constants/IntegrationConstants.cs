namespace Vairas.McpServer.Constants;

/// <summary>
/// Outgoing calls: the HTTP client, the services that own the data, the routes that are called and the fixed values
/// sent or expected in those calls.
/// </summary>
public static class IntegrationConstants
{
    /// <summary>
    /// The client of Authentication, School Management and the gateway. The name does not change: tests, here and
    /// in the chat service, put their own handler under it.
    /// </summary>
    public const string OwnersClientName = "owners";

    public static readonly TimeSpan OwnerTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The largest reply read from a service that owns data.</summary>
    public const int MaxResponseBytes = 512 * 1024;

    /// <summary>The largest receipt of a confirmed lesson action.</summary>
    public const int MaxReceiptBytes = 32 * 1024;

    /// <summary>The largest refusal an owner's code is read from.</summary>
    public const int MaxProblemLength = 4096;

    public const int MaxJsonDepth = 32;

    /// <summary>For how long, in seconds, a checked session is trusted; never longer than the session itself.</summary>
    public const int ActorTrustSeconds = 30;

    // The services a delegated token can be issued for, as they are named in the settings and in the policy.
    public const string UserManagement = "user-management";
    public const string SchoolManagement = "school-management";
    public const string Scheduling = "scheduling";
    public const string LearningTracking = "learning-tracking";
    public const string VehicleManagement = "vehicle-management";

    /// <summary>How many services the settings name an address for.</summary>
    public const int ResourceCount = 5;

    // Authentication
    public const string TokenPath = "connect/token";
    public const string SessionValidationPath = "internal/v1/sessions/validate";
    public const string ClientCredentialsGrant = "client_credentials";

    // School Management
    public const string AssistantAccessPath = "internal/v1/assistant/access";

    // Scheduling, called as this service itself
    public const string LessonActionResolutionPath = "internal/v1/lesson-actions/resolve";

    // The public API, called through the gateway for the user
    public const string SelfProfilePath = "api/v1/users/me";
    public const string OwnEnrollmentsPath = "api/v1/users/me/enrollments";
    public const string OwnLessonsPath = "api/v1/users/me/lessons";
    public const string BookingPreviewsPath = "api/v1/lessons/booking-previews";
    public const string ConfirmedBookingsPath = "api/v1/lessons/confirmed-bookings";
    public const string ConfirmedReschedulingsPath = "api/v1/lessons/confirmed-reschedulings";

    public const string ActiveUserStatus = "Active";
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>How many items of one list a reading tool returns.</summary>
    public const int ListLimit = 50;

    /// <summary>How many items of each part the school resources tool returns.</summary>
    public const int ResourceListLimit = 40;

    /// <summary>The tool the chat service asks with what became of a lesson action it started.</summary>
    public const string ResolveLessonActionTool = "resolve_lesson_action";

    public const string BookingKind = "Booking";
}
