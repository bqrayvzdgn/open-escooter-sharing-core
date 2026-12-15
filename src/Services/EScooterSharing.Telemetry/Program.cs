using EScooterSharing.BuildingBlocks.Infrastructure.Api;
using EScooterSharing.BuildingBlocks.Infrastructure.Messaging;
using EScooterSharing.BuildingBlocks.Infrastructure.Observability;
using EScooterSharing.Telemetry;

// The Telemetry service: the only component that talks MQTT to the scooters (ARCHITECTURE.md §3).
// 2.1: broker access control and device provisioning; 2.2: the device list the simulator reads.
var builder = WebApplication.CreateBuilder(args);

builder.AddEScooterSharingObservability("escootersharing-telemetry", [TelemetryService.Name, MessagingTelemetry.Name]);
builder.Services.AddEScooterSharingApiDefaults();
builder.AddTelemetryService();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "EScooterSharing Telemetry v1"));

app.MapEScooterSharingHealthChecks();
app.MapEndpointsFromAssembly(typeof(Program).Assembly);

await app.RunAsync();
