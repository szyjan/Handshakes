using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Handshakes.Api.Features;
using Handshakes.Api.Preview;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Handshakes.Api.Tests;

/// <summary>Previews of pages from a made-up website that runs inside the test.</summary>
public sealed class PreviewTests : IAsyncLifetime
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private static readonly byte[] Png = [0x89, .. "PNG"u8, 13, 10, 26, 10, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 40, 0, 0, 0, 30, 8, 2];

    private readonly Dictionary<string, Func<IResult>> _answers = [];
    private readonly WebApplication _site = CreateSite();
    private ArticlePreviews _previews = null!;
    private string _address = "";

    /// <summary>Allows this computer, but only the made-up website on it.</summary>
    private sealed class TestWeb : PublicWeb
    {
        protected override bool MayAsk(Uri address) => address.Port != 443 && address.Host == "127.0.0.1";

        protected override bool MayConnect(IPAddress address) => true;
    }

    private static WebApplication CreateSite()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        // Otherwise it reads the settings of the app, which answers only to "localhost".
        builder.Configuration["AllowedHosts"] = "*";
        return builder.Build();
    }

    public async ValueTask InitializeAsync()
    {
        _previews = new ArticlePreviews(new TestWeb());
        _site.Run(context => (_answers.TryGetValue(context.Request.Path + context.Request.QueryString, out var answer)
            ? answer() : Results.NotFound()).ExecuteAsync(context));
        await _site.StartAsync(Cancel);
        _address = _site.Urls.Single();
    }

    public async ValueTask DisposeAsync()
    {
        _previews.Dispose();
        await _site.DisposeAsync();
    }

    private Task<ArticlePreview?> GetAsync(string path) => _previews.GetAsync(new Uri(_address + path), Cancel);

    private void Answer(string path, Func<IResult> answer) => _answers[path] = answer;

    private void Page(string path, string html, string type = "text/html; charset=utf-8", Encoding? encoding = null) =>
        Answer(path, () => Results.Bytes((encoding ?? Encoding.UTF8).GetBytes(html), type));

    [Fact]
    public async Task A_page_gives_its_title_site_summary_and_picture()
    {
        Page("/a", """
            <!DOCTYPE html><html><head><!-- <title>Not this</title> --><script>var x = "<title>Nor this</title>";</script>
            <title>Page</title><META content='Łódź &amp; "friends"' property=og:title><meta name="description" content="Short
              text"><meta property="og:site_name" content="The Paper"/><meta property="og:image" content="/p.png?a=1&amp;b=2">
            </head><body><meta property="og:title" content="Too late"></body></html>
            """);
        Answer("/p.png?a=1&b=2", () => Results.Bytes(Png, "image/png"));

        var preview = await GetAsync("/a");
        Assert.Equal(("Łódź & \"friends\"", "The Paper", "Short text"), (preview!.Title, preview.SiteName, preview.Summary));
        Assert.Equal(Png, preview.Picture);
    }

    [Theory]
    [InlineData("iso-8859-2", "text/html; charset=iso-8859-2", "")]
    [InlineData("windows-1250", "text/html", "<meta charset=windows-1250>")]
    [InlineData("utf-8", "text/html; charset=nonsense", "")]
    [InlineData("utf-8", "text/html", "")]
    public async Task Pages_in_other_encodings_can_be_read(string encoding, string type, string meta)
    {
        Page("/a", $"{meta}<title>Zażółć gęślą jaźń</title>", type, (CodePagesEncodingProvider.Instance.GetEncoding(encoding) ?? Encoding.UTF8));
        Assert.Equal("Zażółć gęślą jaźń", (await GetAsync("/a"))!.Title);
    }

    [Fact]
    public async Task Redirects_are_followed_but_not_forever_and_not_to_other_places()
    {
        Page("/end", "<title>Here</title>");
        Answer("/one", () => Results.Redirect("/two"));
        Answer("/two", () => Results.Redirect("end"));
        Answer("/round", () => Results.Redirect("/round"));
        Answer("/file", () => Results.Redirect("file:///etc/passwd"));
        Answer("/away", () => Results.Redirect("https://192.168.0.1/"));
        Assert.Equal("Here", (await GetAsync("/one"))!.Title);
        Assert.Null(await GetAsync("/round"));
        Assert.Null(await GetAsync("/file"));
        Assert.Null(await GetAsync("/away"));
        Assert.Null(await GetAsync("/missing"));
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'/>", "image/png")]
    [InlineData("", "image/png")]
    public async Task Without_a_usable_picture_the_rest_of_the_preview_stays(string picture, string type)
    {
        Page("/a", "<title>T</title><meta property=og:image content=/p>");
        Page("/p", picture, type);
        var preview = await GetAsync("/a");
        Assert.Equal(("T", null), (preview!.Title, preview.Picture));
    }

    [Fact]
    public async Task A_picture_that_unpacks_to_a_huge_one_is_left_out()
    {
        Page("/a", "<title>T</title><meta property=og:image content=/p>");
        Answer("/p", () => Results.Bytes([.. Png[..16], 0, 0, 0x4E, 0x20, 0, 0, 0x4E, 0x20, 8, 2]));
        Assert.Null((await GetAsync("/a"))!.Picture);
    }

    [Fact]
    public void The_size_of_every_usual_kind_of_picture_can_be_read()
    {
        byte[] Webp(string kind, params byte[] rest) => [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8, .. Encoding.ASCII.GetBytes(kind), 0, 0, 0, 0, .. rest];
        byte[][] files =
        [
            [.. Png[..16], 0, 0, 1, 44, 0, 0, 0, 200, 8, 2],
            TestEvidence.Jpeg(300, 200, extra: [0xFF, 0xE1, 0, 8, .. "Exif\0\0"u8]),
            Webp("VP8X", 0, 0, 0, 0, 43, 1, 0, 199, 0, 0),
            // 14 bits of width minus 1, then 14 bits of height minus 1.
            Webp("VP8L", 0x2F, 43, 0xC1, 49, 0, 0, 0, 0, 0, 0),
            Webp("VP8 ", 0, 0, 0, 0x9D, 1, 0x2A, 44, 1, 200, 0),
        ];
        foreach (var file in files)
        {
            Assert.Equal((300, 200), PictureSize.Read(file));
            for (var length = 0; length < file.Length; length++)
            {
                // A part of a file may still have a size, but must never be a fault.
                Assert.True(PictureSize.Read(file.AsSpan(0, length)) is null or (300, 200));
            }
        }
    }

    [Fact]
    public void A_gif_is_left_out_because_it_can_hide_a_larger_picture() =>
        Assert.Null(PictureSize.Read([.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0, 0x2C, 0, 0, 0, 0, 0x20, 0x4E, 0x20, 0x4E, 0]));

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x01)]
    [InlineData(0xD0)]
    [InlineData(0xD7)]
    [InlineData(0xD8)]
    [InlineData(0xDA)]
    public void A_jpeg_cannot_hide_its_size_behind_a_part_without_a_length(byte kind) => Assert.Null(PictureSize.Read(
    [
        // A browser goes on right after the first part, and finds a size of 20000 by 20000. The last part says 1 by 1.
        0xFF, 0xD8, 0xFF, kind, 0, 25,
        0xFF, 0xC0, 0, 17, 8, 0x4E, 0x20, 0x4E, 0x20, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1,
        0xFF, 0xFE, 0, 11, 0xFF, 0xC0, 0, 11, 8, 0, 1, 0, 1,
    ]));

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task An_answer_that_is_not_packed_as_it_says_gives_no_preview(string packing)
    {
        _answers["/a"] = () => new Packed(packing);
        Assert.Null(await GetAsync("/a"));
    }

    private sealed class Packed(string packing) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            context.Response.Headers.ContentEncoding = packing;
            return context.Response.Body.WriteAsync(Enumerable.Repeat((byte)0xA7, 500).ToArray()).AsTask();
        }
    }

    [Theory]
    [InlineData("<div>")]
    [InlineData("<template>")]
    [InlineData("<meta property=x content=y>")]
    [InlineData("<a b=\"")]
    [InlineData("<!--")]
    [InlineData("<")]
    [InlineData("<title>")]
    [InlineData("<a b")]
    [InlineData("&amp;")]
    public void A_page_made_to_be_slow_is_read_quickly(string part)
    {
        var html = string.Concat(Enumerable.Repeat(part, 1024 * 1024 / part.Length));
        var time = Stopwatch.StartNew();
        PageFacts.Read(html);
        PageFacts.Read("<title>" + html);
        PageFacts.Read($"<meta property=og:title content='{html}'>");
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(3), $"It took {time.Elapsed}.");
    }

    [Fact]
    public void Texts_are_cleaned_and_cut()
    {
        var facts = PageFacts.Read($"<title>a\u202Eb &#0; \n c</title><meta name=description content='{string.Concat(Enumerable.Repeat("😀", 600))}'>");
        Assert.Equal("a b c", facts.Title);
        Assert.Equal(1000, facts.Summary!.Length);
        Assert.Empty(EvidenceRules.Read(Data.EvidenceType.Article, TestEvidence.Facts(url: "https://example.com", title: facts.Title, summary: facts.Summary), new(2026, 1, 1)).Problems);
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("172.15.0.1", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("2606:4700::1", false)]
    public void Only_ordinary_addresses_on_the_internet_are_public(string address, bool isPublic) =>
        Assert.Equal(isPublic, PublicWeb.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("http://127.0.0.1")]
    [InlineData("http://localhost")]
    [InlineData("http://2130706433")]
    [InlineData("http://0x7f.1")]
    [InlineData("http://[::1]")]
    [InlineData("http://[::ffff:127.0.0.1]")]
    [InlineData("http://192.168.0.1")]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("https://a:b@example.com")]
    [InlineData("ftp://example.com")]
    public async Task The_real_app_never_connects_to_this_computer_or_the_home_network(string address)
    {
        using var web = new PublicWeb();
        var error = await Assert.ThrowsAnyAsync<Exception>(() => web.GetAsync(new Uri(address), "text/html", 1000, Cancel));
        Assert.Matches("not on the public internet|not an ordinary web address", error.Message + error.InnerException?.Message);
    }

    [Fact]
    public async Task The_page_hears_whether_there_is_a_preview_and_nothing_is_saved()
    {
        Page("/a", "<title>T</title>");
        await using var app = new TestApp();
        await using var withWeb = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.Replace(ServiceDescriptor.Singleton<PublicWeb>(new TestWeb()))));
        using var client = withWeb.CreateClient();

        var answer = await client.PostAsJsonAsync("/api/article-preview", new ArticleAddress(_address + "/a"), Cancel);
        Assert.Equal("T", (await answer.Content.ReadFromJsonAsync<ArticlePreview>(Cancel))!.Title);
        foreach (var wrong in new[] { _address + "/missing", "javascript:alert(1)", "" })
        {
            answer = await client.PostAsJsonAsync("/api/article-preview", new ArticleAddress(wrong), Cancel);
            Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
            Assert.Equal("url", Assert.Single((await answer.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(Cancel))!.Errors).Key);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/article-preview") { Headers = { { "Sec-Fetch-Site", "cross-site" } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request, Cancel)).StatusCode);
    }
}
