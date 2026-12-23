using QuestPDF.Infrastructure;
using Npgsql;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddSingleton<Krono.Api.Services.PdfExtractorService>();
builder.Services.AddHttpClient<Krono.Api.Services.GeminiAnalysisService>();

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>();

if (allowedOrigins is null || allowedOrigins.Length == 0)
{
    allowedOrigins =
    [
        "https://krono.tec.br",
        "https://www.krono.tec.br",
        "http://localhost:5173"
    ];
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("KronoFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddSingleton<Krono.Api.Services.AnalysisStore>();
builder.Services.AddSingleton<Krono.Api.Services.GoogleAuthService>();
builder.Services.AddHttpClient<Krono.Api.Services.AsaasPaymentService>();
builder.Services.AddSingleton<Krono.Api.Services.ResumePdfService>();

var neonConnectionString = builder.Configuration.GetConnectionString("Neon")
    ?? throw new InvalidOperationException("ConnectionStrings:Neon não configurada.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(neonConnectionString));

var app = builder.Build();

app.UseCors("KronoFrontend");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();