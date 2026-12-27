namespace Vairas.McpServer.Business.Exceptions;

/// <summary>The caller is known but may not do this.</summary>
public sealed class ForbiddenException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
