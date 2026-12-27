using System.Reflection;
using System.Text.Json.Serialization;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Sample;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHandshakesDb();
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
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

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

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles(pageFiles);
app.MapPeople();
app.Map("/api/{**rest}", () => TypedResults.NotFound()).ExcludeFromDescription();
app.MapFallbackToFile("index.html", pageFiles);

// The build starts the app once to write the API description. There is no database then.
if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
{
    await Storage.PrepareAsync(app.Services);
    if (app.Configuration.GetValue<bool>(SampleData.Setting))
    {
        await using var scope = app.Services.CreateAsyncScope();
        await SampleData.AddAsync(scope.ServiceProvider.GetRequiredService<HandshakesDb>());
    }
}

app.Run();

public partial class Program;
