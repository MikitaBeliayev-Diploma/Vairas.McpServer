namespace Vairas.McpServer.Configuration;

/// <summary>Liveness and configuration readiness; owner connectivity is deliberately not probed.</summary>
public static class HealthChecksConfiguration
{
    public static WebApplication MapServiceHealthChecks(this WebApplication app)
    {
        app.MapGet(ApiConstants.HealthLivePath, () => Results.Ok(new { status = "live" }));
        app.MapGet(ApiConstants.HealthReadyPath, () =>
            Results.Ok(new { status = "configured", ownerConnectivity = "not-probed" })
        );
        return app;
    }
}
