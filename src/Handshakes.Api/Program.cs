using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Handshakes.Api;
using Handshakes.Api.Backup;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Graph;
using Handshakes.Api.Preview;
using Handshakes.Api.Sample;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOptions<HandshakesOptions>()
    .BindConfiguration(HandshakesOptions.Section)
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.DataFolder),
        "Set Handshakes:DataFolder to the folder that holds the database. The start command does this for you.");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHandshakesDb();
builder.Services.AddSingleton<GraphStore>();
builder.Services.AddSingleton<BackupStore>();
builder.Services.AddSingleton(new EvidenceEndpoints.PictureLimit());
builder.Services.AddSingleton(new ContentLimit());
builder.Services.AddSingleton<PublicWeb>();
builder.Services.AddSingleton<ArticlePreviews>();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
// During development, a value that cannot be read would otherwise be reported as a fault in the app (500 instead of 400).
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    // The address differs per computer, and would change the generated file on every build.
    document.Servers = [];
    return Task.CompletedTask;
}));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // A missing, misspelled or empty field is a mistake to report, and must not quietly erase or change something.
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
});

var app = builder.Build();

// The page names its scripts, and those names change with every build. So the browser must always ask for the newest page.
var pageFiles = new StaticFileOptions
{
    OnPrepareResponse = file =>
    {
        if (file.File.Name == "index.html")
        {
            file.Context.Response.Headers.CacheControl = "no-cache";
        }
    },
};

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // A request that is too large or breaks off is not a fault in the app.
    StatusCodeSelector = error => error is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
app.UseWebsiteGuard();
app.UseDefaultFiles();
app.UseStaticFiles(pageFiles);
app.MapPeople();
app.MapEditing();
app.MapMerging();
app.MapEvidence();
app.MapGraph();
app.MapBackups();
app.Map("/api/{**rest}", () => TypedResults.NotFound()).ExcludeFromDescription();
app.MapFallbackToFile("index.html", pageFiles);

// The build starts the app once to write the API description. There is no database then.
if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
{
    try
    {
        await StartAsync(app.Services);
    }
    catch (Exception error) when (
        error is SqliteException or FormatException or ArgumentException or InvalidOperationException or InvalidCastException)
    {
        throw new InvalidOperationException($"The database could not be opened, upgraded or read. {Storage.Recovery}", error);
    }
}

app.Run();

static async Task StartAsync(IServiceProvider services)
{
    await Storage.PrepareAsync(services);
    if (services.GetRequiredService<IOptions<HandshakesOptions>>().Value.SampleData)
    {
        await using var scope = services.CreateAsyncScope();
        await SampleData.AddAsync(
            scope.ServiceProvider.GetRequiredService<HandshakesDb>(),
            scope.ServiceProvider.GetRequiredService<TimeProvider>());
    }

    await services.GetRequiredService<GraphStore>().LoadAsync();
}

public partial class Program;
