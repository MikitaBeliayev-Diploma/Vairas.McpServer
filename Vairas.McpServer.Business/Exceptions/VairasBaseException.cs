namespace Vairas.McpServer.Business.Exceptions;

/// <summary>
/// An expected refusal. The type says what kind of refusal it is; the reason says why. The reason is kept on the
/// exception because here it is data: its code is the answer of a failed tool call, and the chat service stores it
/// and explains it to the person.
/// </summary>
public abstract class VairasBaseException(FailureReason reason, Exception? innerException = null)
    : Exception(reason.Message, innerException)
{
    public FailureReason Reason { get; } = reason;

    /// <summary>
    /// The code the service that owns the data gave for its refusal, when it gave one. It is passed on beside the
    /// reason so that the assistant can tell the person what exactly was refused.
    /// </summary>
    public string? OwnerCode { get; init; }
}
