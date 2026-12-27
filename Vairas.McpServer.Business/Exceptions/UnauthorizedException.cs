namespace Vairas.McpServer.Business.Exceptions;

/// <summary>The session the call is made for is no longer valid.</summary>
public sealed class UnauthorizedException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
