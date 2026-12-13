using EScooterSharing.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Auth;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.AddEScooterSharingObservability("escootersharing-api", Modules.ActivitySourceAndMeterNames);
builder.Services.AddEScooterSharingApiDefaults();
// JWT validation for every module's endpoints; Identity also reads the same options to issue tokens.
builder.Services.AddEScooterSharingAuthentication();

var postgres = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");
var redis = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Connection string 'Redis' is missing.");

builder.Services.AddHealthChecks()
    .AddNpgSql(postgres, name: "postgres")
    .AddRedis(redis, name: "redis");

// RabbitMQ via MassTransit; modules pass their assemblies so their consumers are registered.
builder.AddEScooterSharingMessaging(Modules.Assemblies);
builder.AddModules();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Order matters: find out who the caller is, then decide what they may do.
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "EScooterSharing API v1"));

app.MapEScooterSharingHealthChecks();
app.MapModules();

await app.RunAsync();

/// <summary>Entry point; public so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
