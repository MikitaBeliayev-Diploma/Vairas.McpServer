namespace Vairas.McpServer.Configuration;

public static class McpToolsConfiguration
{
    /// <summary>
    /// The tool protocol over HTTP without sessions: every request is complete in itself, so any instance of the
    /// server can answer it. The list of tools and each call are answered by the two handlers.
    /// </summary>
    public static IServiceCollection AddMcpTools(this IServiceCollection services)
    {
        services.AddScoped<ToolListHandler>();
        services.AddScoped<ToolCallHandler>();
        services
            .AddMcpServer()
            .WithHttpTransport(transport => transport.SessionMode = HttpServerSessionMode.Stateless)
            .WithListToolsHandler(
                (request, _) =>
                    ValueTask.FromResult(request.Services!.GetRequiredService<ToolListHandler>().ListTools())
            )
            .WithCallToolHandler(
                async (request, ct) =>
                    await request.Services!.GetRequiredService<ToolCallHandler>().CallAsync(request.Params, ct)
            );
        return services;
    }
}
