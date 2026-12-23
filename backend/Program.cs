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

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendDev", policy =>
    {
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddSingleton<Krono.Api.Services.AnalysisStore>();
builder.Services.AddSingleton<Krono.Api.Services.GoogleAuthService>();
builder.Services.AddHttpClient<Krono.Api.Services.AsaasPaymentService>();
builder.Services.AddSingleton<Krono.Api.Services.ResumePdfService>();

var neonConnectionString = builder.Configuration.GetConnectionString("Neon")
    ?? throw new InvalidOperationException("ConnectionStrings:Neon não configurada no User Secrets.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(neonConnectionString));


var app = builder.Build();

app.UseCors("FrontendDev");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
