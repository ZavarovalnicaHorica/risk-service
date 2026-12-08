using Microsoft.EntityFrameworkCore;
using RiskService.Assessment;
using RiskService.Persistence;

var builder = WebApplication.CreateBuilder(args);
var riskDbConnection = builder.Configuration.GetConnectionString("RiskDb");
if (string.IsNullOrWhiteSpace(riskDbConnection))
{
    throw new InvalidOperationException("Configure ConnectionStrings:RiskDb to access PostgreSQL.");
}

builder.Services.AddDbContext<RiskDbContext>(options => options.UseNpgsql(riskDbConnection));
builder.Services.AddGrpc()
    .AddServiceOptions<RiskAssessmentEndpoint>(options =>
        options.Interceptors.Add<AgentAccessInterceptor>());

var app = builder.Build();

app.MapGet("/", () => "Hello World!");
app.MapGrpcService<RiskAssessmentEndpoint>();

app.Run();
