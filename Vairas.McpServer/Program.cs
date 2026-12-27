var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddJsonLogging();
builder.WebHost.AddHardenedKestrel();
builder.Services.AddBusiness().AddApi(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<RequestBoundaryMiddleware>();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapMcp(ApiConstants.McpPath).RequireAuthorization().RequireRateLimiting(ApiConstants.RateLimitPolicy);
app.MapServiceHealthChecks();

await app.RunAsync();

public partial class Program;
