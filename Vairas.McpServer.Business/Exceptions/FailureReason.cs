namespace Vairas.McpServer.Business.Exceptions;

/// <summary>
/// Why a tool call was refused: a stable code the caller of the tool reads, and a sentence for a person who reads
/// the log. The vocabulary is <see cref="FailureReasons"/>.
/// </summary>
public sealed record FailureReason(string Code, string Message);
