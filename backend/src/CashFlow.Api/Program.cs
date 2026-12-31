using CashFlow.Api;
using CashFlow.Application;
using CashFlow.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
   .AddApplication()
   .AddInfrastructure(builder.Configuration)
   .AddApi(builder.Configuration, builder.Environment);

var app = builder.Build();

await app.InitializeDatabaseAsync();
app.UseApi();
app.Run();

/// <summary>Exposed to the integration tests.</summary>
public partial class Program;
