using RiskService.Assessment;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc()
    .AddServiceOptions<RiskAssessmentEndpoint>(options =>
        options.Interceptors.Add<AgentAccessInterceptor>());

var app = builder.Build();

app.MapGet("/", () => "Hello World!");
app.MapGrpcService<RiskAssessmentEndpoint>();

app.Run();
