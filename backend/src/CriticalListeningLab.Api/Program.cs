using System.Text.Json;
using System.Text.Json.Serialization;
using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Data.Seed;
using CriticalListeningLab.Api.Domain.Evaluation;
using CriticalListeningLab.Api.Domain.Questions;
using CriticalListeningLab.Api.Features.Admin;
using CriticalListeningLab.Api.Features.Audio;
using CriticalListeningLab.Api.Features.Errors;
using CriticalListeningLab.Api.Features.Feedback;
using CriticalListeningLab.Api.Features.Modules;
using CriticalListeningLab.Api.Features.Progress;
using CriticalListeningLab.Api.Features.Scoring;
using CriticalListeningLab.Api.Features.TestSessions;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options
        .UseNpgsql(builder.Configuration.GetConnectionString("Database"))
        .UseSnakeCaseNamingConvention());

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IProgressionService, ProgressionService>();
builder.Services.AddScoped<IModuleAccessService, ModuleAccessService>();
builder.Services.AddSingleton<IQuestionGenerator, EqFrequencyGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, EqFrequencyAndDirectionGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, CompressionChoiceGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, EqBoostFrequencyGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, EqCutFrequencyGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, StereoPanGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, GainDifferenceGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, EqMatchGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, DelayTimeGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, CompressionMatchGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, RoughMixGenerator>();
builder.Services.AddSingleton<IQuestionGenerator, AdaptiveEqGenerator>();
builder.Services.AddSingleton<QuestionGeneratorResolver>();
builder.Services.AddSingleton<IAnswerEvaluator, EqFrequencyEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, EqFrequencyAndDirectionEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, CompressionChoiceEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, DelayTimeChoiceEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, EqBoostFrequencyEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, EqCutFrequencyEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, StereoPanEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, GainDifferenceEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, EqMatchEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, CompressionMatchEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, RoughMixEvaluator>();
builder.Services.AddSingleton<IAnswerEvaluator, AdaptiveEqEvaluator>();
builder.Services.AddSingleton<AnswerEvaluatorResolver>();
builder.Services.AddScoped<ITestSessionService, TestSessionService>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<ICourseScoringService, CourseScoringService>();
builder.Services.AddScoped<IFeedbackService, FeedbackService>();
builder.Services.AddScoped<IAdminService, AdminService>();

builder.Services.Configure<AudioStorageOptions>(builder.Configuration.GetSection(AudioStorageOptions.SectionName));
var audioStorage = builder.Configuration.GetSection(AudioStorageOptions.SectionName).Get<AudioStorageOptions>()
                   ?? new AudioStorageOptions();
if (!string.Equals(audioStorage.Provider, "Local", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException(
        $"AudioStorage provider '{audioStorage.Provider}' nije podrzan. Trenutno je implementiran samo Local.");
}

builder.Services.AddSingleton<IAudioStorage, LocalFileAudioStorage>();

builder.Services.AddAppAuthentication(builder.Configuration, builder.Environment);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        // Enumi kao stringovi: klijentu je "Student" jasnije od 0, i dodavanje
        // novog clana ne mijenja znacenje postojecih vrijednosti u API-ju.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()));
// Bez AllowCredentials - koristimo Bearer tokene, ne cookieje.

builder.Services.Configure<RouteOptions>(options => options.LowercaseUrls = true);

var app = builder.Build();

await SeedCatalogAsync(app);

// Neobradene greske kao ProblemDetails, bez internih detalja prema klijentu.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    var forwarded = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarded);
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

static async Task SeedCatalogAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Seed");

    try
    {
        if (app.Environment.IsDevelopment() && db.Database.IsRelational())
        {
            await db.Database.MigrateAsync();
        }

        await CatalogSeeder.EnsureAsync(db);
        logger.LogInformation("Katalog je uskladjen.");
    }
    catch (Exception ex) when (app.Environment.IsDevelopment())
    {
        logger.LogWarning(ex, "Seed preskocen - baza nije dostupna ili migracija nije uspjela.");
    }
}

// Potrebno za WebApplicationFactory u testovima.
public partial class Program;
