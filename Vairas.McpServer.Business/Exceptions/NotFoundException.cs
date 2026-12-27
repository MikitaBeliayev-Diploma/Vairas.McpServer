namespace Vairas.McpServer.Business.Exceptions;

/// <summary>The resource does not exist, or the caller may not know that it does.</summary>
public sealed class NotFoundException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
