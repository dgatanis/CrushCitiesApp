using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SleeperFunctions.Application;

var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

builder.UseMiddleware<CacheInvalidationMiddleware>();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ICacheService, CacheService>();

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();

builder.Services.AddHttpClient("SleeperClient", client =>
    client.BaseAddress = new Uri("https://api.sleeper.app/v1/"));

builder.Services.AddScoped<PlayerSyncService>();
builder.Services.AddScoped<UserSyncService>();
builder.Services.AddScoped<TransactionsSyncService>();
builder.Services.AddScoped<RosterSyncService>();
builder.Services.AddScoped<MatchupsSyncService>();
builder.Services.AddScoped<PlayoffBracketsSyncService>();
builder.Services.AddScoped<DraftsSyncService>();
builder.Services.AddScoped<LeagueSyncService>();
builder.Services.AddScoped<NFLStateSyncService>();
builder.Services.AddScoped<StatsSyncService>();

builder.Build().Run();
