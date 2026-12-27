namespace Vairas.McpServer.Business.Exceptions;

/// <summary>Something the tool depends on did not do its part; nothing was changed.</summary>
public sealed class ServiceUnavailableException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
