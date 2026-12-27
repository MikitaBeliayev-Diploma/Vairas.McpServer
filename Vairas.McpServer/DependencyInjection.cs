namespace Vairas.McpServer;

public static class DependencyInjection
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        return services
            .AddMcpOptions(configuration)
            .AddIntegrations()
            .AddBearerAuthentication()
            .AddToolRateLimiting()
            .AddMcpTools()
            .AddServiceTelemetry(configuration);
    }
}
