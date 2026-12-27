namespace Vairas.McpServer.Business.Constants;

/// <summary>
/// Every reason a tool call is refused or fails for. The code is what the caller of the tool receives and what the
/// chat service stores and audits, so it never changes; the sentence is what a person reads.
/// </summary>
public static class FailureReasons
{
    // The call itself is wrong.
    public static readonly FailureReason ValidationFailed = new("VALIDATION_FAILED", "The request is not valid.");
    public static readonly FailureReason DuplicateProperty = new(
        "DUPLICATE_PROPERTY",
        "A JSON object names the same property twice."
    );
    public static readonly FailureReason UnsafeNumber = new(
        "UNSAFE_NUMBER",
        "A number is not a whole number that every client reads the same way."
    );
    public static readonly FailureReason InvalidUnicode = new(
        "INVALID_UNICODE",
        "The text contains a broken Unicode character."
    );
    public static readonly FailureReason MessageSizeInvalid = new(
        "MESSAGE_SIZE_INVALID",
        "The message is empty or longer than 16 KB."
    );
    public static readonly FailureReason ToolNotAllowed = new("TOOL_NOT_ALLOWED", "The server has no such tool.");
    public static readonly FailureReason InvalidToolArguments = new(
        "INVALID_TOOL_ARGUMENTS",
        "The arguments of the tool call are not valid."
    );
    public static readonly FailureReason MissingToolArgument = new(
        "MISSING_TOOL_ARGUMENT",
        "A required argument of the tool call is missing."
    );
    public static readonly FailureReason QueryWindowExceeded = new(
        "QUERY_WINDOW_EXCEEDED",
        "The period asked for is empty or longer than 31 days."
    );

    // The caller may not do this.
    public static readonly FailureReason SessionInvalid = new("SESSION_INVALID", "The session is no longer valid.");
    public static readonly FailureReason ProfileInactive = new("PROFILE_INACTIVE", "The user profile is not active.");
    public static readonly FailureReason ToolScopeRequired = new(
        "TOOL_SCOPE_REQUIRED",
        "The token does not carry the scope of this tool."
    );
    public static readonly FailureReason RecoveryDenied = new(
        "RECOVERY_DENIED",
        "Only the chat service may ask what became of a lesson action."
    );
    public static readonly FailureReason ActionBindingMismatch = new(
        "ACTION_BINDING_MISMATCH",
        "The action is not the one the token was issued for."
    );
    public static readonly FailureReason ResourceNotAvailable = new(
        "RESOURCE_NOT_AVAILABLE",
        "The resource does not exist or is not available to you."
    );

    // The service that owns the data refused the call.
    public static readonly FailureReason OwnerConflict = new(
        "OWNER_CONFLICT",
        "The service that owns the data refused the action because of its current state."
    );
    public static readonly FailureReason OwnerInputRejected = new(
        "OWNER_INPUT_REJECTED",
        "The service that owns the data did not accept the values."
    );

    // Something the tool depends on did not do its part.
    public static readonly FailureReason DependencyUnavailable = new(
        "DEPENDENCY_UNAVAILABLE",
        "A service the tool depends on is unavailable."
    );
    public static readonly FailureReason AdmissionExpired = new(
        "ADMISSION_EXPIRED",
        "The check of the session and of the school access is out of date."
    );
    public static readonly FailureReason IdentityBindingInvalid = new(
        "IDENTITY_BINDING_INVALID",
        "The session does not belong to this user."
    );
    public static readonly FailureReason InvalidAuthority = new(
        "INVALID_AUTHORITY",
        "The answer about the school access does not match the question."
    );
    public static readonly FailureReason WorkloadTokenRejected = new(
        "WORKLOAD_TOKEN_REJECTED",
        "The service could not obtain its own access token."
    );
    public static readonly FailureReason DelegationRejected = new(
        "DELEGATION_REJECTED",
        "The delegated token for the call to the owning service was refused."
    );
    public static readonly FailureReason OwnerUnavailable = new(
        "OWNER_UNAVAILABLE",
        "The service that owns the data is unavailable."
    );
    public static readonly FailureReason OwnerTimeout = new(
        "OWNER_TIMEOUT",
        "The service that owns the data did not answer in time."
    );
    public static readonly FailureReason OwnerResponseInvalid = new(
        "OWNER_RESPONSE_INVALID",
        "The service that owns the data returned an answer that cannot be read."
    );
    public static readonly FailureReason OwnerResponseTooLarge = new(
        "OWNER_RESPONSE_TOO_LARGE",
        "The service that owns the data returned more data than allowed."
    );
    public static readonly FailureReason OwnerPreviewInvalid = new(
        "OWNER_PREVIEW_INVALID",
        "The service that owns the data returned a preview that does not match the request."
    );
    public static readonly FailureReason ToolResultInvalid = new(
        "TOOL_RESULT_INVALID",
        "The result of the tool does not match its contract."
    );
    public static readonly FailureReason LessonActionsDisabled = new(
        "LESSON_ACTIONS_DISABLED",
        "Carrying out confirmed lesson actions is switched off."
    );
    public static readonly FailureReason ExecutionOutcomeUnknown = new(
        "EXECUTION_OUTCOME_UNKNOWN",
        "It is not known yet whether the action was carried out."
    );
}
