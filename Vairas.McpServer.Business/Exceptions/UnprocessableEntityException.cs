namespace Vairas.McpServer.Business.Exceptions;

/// <summary>The call is well formed but a rule of the owning service refuses it.</summary>
public sealed class UnprocessableEntityException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
