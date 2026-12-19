using System.Net;
using System.Text.RegularExpressions;
using CyberManagement.API;
using CyberManagement.API.Realtime;
using CyberManagement.API.Services;
using CyberManagement.Application;
using CyberManagement.Application.DTOs.Tournaments;
using CyberManagement.Application.Interfaces.Services;
using CyberManagement.Application.Services;
using CyberManagement.Infrastructure;
using CyberManagement.Infrastructure.Payments;
using CyberManagement.Infrastructure.TeamBalancing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;

// Separate test executable: never activates fixture models in the ordinary API.
internal static class CounterSyntheticMlHost
{
    public static async Task RunAsync()
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? throw new InvalidOperationException("Thiếu kết nối SQL cho bản demo.");
        ValidateEnvironment(connection, Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"));

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ApplicationName = typeof(CyberManagement.API.Program).Assembly.FullName
        });
        if (builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any())
            throw new InvalidOperationException("Không được cấu hình thêm endpoint cho host model giả.");
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 5094));
        builder.Services.AddApplicationServices();
        builder.Services.AddApiServices(builder.Configuration);
        builder.Services.AddInfrastructureServices(builder.Configuration);
        builder.Services.AddSingleton<ITeamBalancingService>(_ => new SyntheticTeamBalancingService());
        builder.Services.AddHostedService<SessionBillingWorker>();
        builder.Services.AddHostedService<OrderCheckoutWorker>();
        builder.Services.AddHostedService<OrderGatewayRecoveryWorker>();
        builder.Services.AddZaloPayGateway(builder.Configuration, builder.Environment.EnvironmentName);
        builder.Services.AddControllers();
        builder.Services.AddOpenApi();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
                Description = "Dán accessToken nhận được sau khi đăng nhập."
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
        });
        var app = builder.Build();
        app.Logger.LogWarning("DEMO ONLY: model được huấn luyện bằng dữ liệu giả, không dùng để dự đoán kết quả thật.");
        app.MapOpenApi();
        app.UseSwagger();
        app.UseSwaggerUI();
        app.UseExceptionHandler();
        app.UseHttpsRedirection();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health", () => Results.Ok(new { status = "ok", syntheticMlDemo = true })).AllowAnonymous();
        app.MapControllers();
        app.MapHub<RealtimeHub>(RealtimeHub.Endpoint, options => options.CloseOnAuthenticationExpiration = true);
        await app.RunAsync();
    }

    internal static void ValidateEnvironment(string connection, string? environment)
    {
        var settings = new SqlConnectionStringBuilder(connection);
        if (!Regex.IsMatch(settings.InitialCatalog, @"\ACyberManagement_CounterDemo_[a-f0-9]{32}\z")
            || !Regex.IsMatch(settings.DataSource, @"\A(?:\.|localhost|127\.0\.0\.1)(?:\\[A-Za-z0-9_]+)?\z", RegexOptions.IgnoreCase)
            || !settings.IntegratedSecurity
            || environment != "Development")
            throw new InvalidOperationException("Model giả chỉ được dùng với SQL demo local và môi trường Development.");
    }
}

internal sealed class SyntheticTeamBalancingService : ITeamBalancingService
{
    private readonly TeamBalancingService inner = new(new CounterSyntheticScorer());

    public TeamBalanceProposal Propose(TeamBalanceInput input)
    {
        var result = inner.Propose(input);
        return result.Method == "ml"
            ? result with { Warnings = result.Warnings.Append("SYNTHETIC_TRAINING_DATA").ToArray() }
            : result;
    }

    public void ValidateArtifact(TeamBalanceProposal proposal) => inner.ValidateArtifact(proposal);
}

internal sealed class CounterSyntheticScorer : ITeamBalanceScorer
{
    public const string Version = "synthetic-demo-ml-v1";
    private readonly TeamBalanceMlModel model;

    public CounterSyntheticScorer()
    {
        model = TeamBalanceMlModel.Fit(Enumerable.Range(0, 100).Select(i =>
        {
            var features = new double[10];
            features[0] = i - 50;
            return (i >= 50, features);
        }), .1f, false);
        using var stream = new MemoryStream();
        model.Save(stream);
        ModelSha256 = TeamBalanceModelArtifact.Hash(stream.ToArray());
    }

    public string ModelVersion => Version;
    public string ModelSha256 { get; }
    public string DatasetVersion => "generated-fixture";
    public IReadOnlyList<double> TrainingMedians { get; } = Array.AsReadOnly(new double[] { 50, 20, 120, 1 });
    public bool Supports(string scope) => !string.IsNullOrWhiteSpace(scope);
    public double[] Predict(IReadOnlyList<double[]> differences) => model.Predict(differences);
}
