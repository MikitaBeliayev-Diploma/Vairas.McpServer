namespace Vairas.McpServer.Business.Exceptions;

/// <summary>The call itself is wrong: an unknown tool, a missing or malformed argument.</summary>
public sealed class BadRequestException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
