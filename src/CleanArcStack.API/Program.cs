using CleanArcStack.API;
using CleanArcStack.API.Middleware;
using CleanArcStack.Application;
using CleanArcStack.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;
var builder = WebApplication.CreateBuilder(args);
var secretsPath = Path.Combine(Directory.GetCurrentDirectory(), ".secrets");
if (Directory.Exists(secretsPath))
    builder.Configuration.AddKeyPerFile(secretsPath, optional: true);
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddApi(builder.Configuration);
var app = builder.Build();
app.UseExceptionHandler();
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
app.UseCors(CleanArcStack.API.DependencyInjection.CorsPolicyName);
app.UseMiddleware<CorrelationIdMiddleware>();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    ctx.Response.Headers.Append("X-Frame-Options", "DENY");
    ctx.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});
app.UseMiddleware<ApiKeyMiddleware>();
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
    app.MapScalarApiReference();
    app.MapOpenApi();
}
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health/live", new()
{
    Predicate = check => check.Tags.Contains("live")
});
app.MapHealthChecks("/health/ready", new()
{
    Predicate = check => check.Tags.Contains("ready")
});
await app.RunAsync();
public partial class Program;
