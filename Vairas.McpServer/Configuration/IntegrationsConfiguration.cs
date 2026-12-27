namespace Vairas.McpServer.Configuration;

public static class IntegrationsConfiguration
{
    /// <summary>
    /// Registers what the server reaches outside itself: Authentication, School Management and the gateway. The
    /// typed clients share one named HTTP client, so the timeout and the ban on redirects are set once.
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IWorkloadTokens, WorkloadTokens>();
        services
            .AddHttpClient(IntegrationConstants.OwnersClientName, client =>
                client.Timeout = IntegrationConstants.OwnerTimeout
            )
            // A redirect would send the bearer token to an address the server did not choose.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .AddTypedClient<OwnerTransport>()
            .AddTypedClient<DelegatedTokens>()
            .AddTypedClient<ConfirmedLessonTransport>();
        services.AddScoped<SchoolResourcesReader>();
        services.AddScoped<IMcpOwners, McpOwners>();
        return services;
    }
}
