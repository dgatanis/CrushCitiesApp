using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using CrushCitiesFFL;
using Radzen;
using Shared.Services;
using CrushCitiesFFL.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => 
    new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) }
);
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);


builder.Services.AddHttpClient<IMatchupsFunctionsAPI, MatchupsFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<IStatsFunctionsAPI, StatsFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<IRostersFunctionsAPI, RostersFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<IUsersFunctionsAPI, UsersFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<IDraftsFunctionsAPI, DraftsFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<ILeaguesFunctionsAPI, LeaguesFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<IPlayersFunctionsAPI, PlayersFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddHttpClient<ITransactionsFunctionsAPI, TransactionsFunctionsAPI>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["SleeperFunctionsUrl"]!);
});

builder.Services.AddScoped<PlayersLookups>();
builder.Services.AddScoped<TransactionsLookups>();
builder.Services.AddScoped<DataLookups>();
builder.Services.AddScoped<INormalizer, Normalizer>();
builder.Services.AddBlazorBootstrap();
builder.Services.AddRadzenComponents();

var host = builder.Build();
//Set initial state for models 
var playersLookups = host.Services.GetRequiredService<PlayersLookups>();
await playersLookups.EnsureLoadedAsync();


await host.RunAsync();
