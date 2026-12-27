namespace Vairas.McpServer.Business.Exceptions;

/// <summary>The service that owns the data refuses the call because of its current state.</summary>
public sealed class ConflictException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
