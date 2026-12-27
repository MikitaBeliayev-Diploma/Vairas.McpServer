namespace Vairas.McpServer.Integrations;

/// <summary>Where a confirmed lesson action is sent and the token it is sent with.</summary>
internal sealed record LessonActionDestination(string Origin, string Path, string Token);
