namespace Vairas.McpServer.Business;

public static class DependencyInjection
{
    public static IServiceCollection AddBusiness(this IServiceCollection services)
    {
        services.AddScoped<IToolExecutor, ToolExecutor>();
        return services;
    }
}
