using System.Net.Sockets;
using System.Text;
using Handshakes.Api.Features;

namespace Handshakes.Api.Preview;

/// <param name="Picture">As the website sent it. The page makes a small JPEG of it before it is saved.</param>
public record ArticlePreview(string? Title, string? SiteName, string? Summary, byte[]? Picture);

/// <summary>Reads the title, summary and picture of an article from its web page. Nothing is saved here.</summary>
public sealed class ArticlePreviews(PublicWeb web) : IDisposable
{
    private const int MaxPageBytes = 1024 * 1024;
    private const int MaxPictureBytes = 5 * 1024 * 1024;

    /// <summary>More would take the browser hundreds of megabytes to open.</summary>
    private const long MaxPixels = 40_000_000;

    private readonly SemaphoreSlim _turn = new(1, 1);

    static ArticlePreviews() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <returns>Null if the page could not be read or says nothing about itself.</returns>
    public async Task<ArticlePreview?> GetAsync(Uri address, CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            var page = await TryAsync(() => web.GetAsync(address, "text/html, application/xhtml+xml", MaxPageBytes, limit.Token), cancel);
            if (page is null)
            {
                return null;
            }

            var facts = PageFacts.Read(TextOf(page));
            byte[]? picture = null;
            if (facts.Picture is not null && Uri.TryCreate(page.Address, facts.Picture, out var pictureAddress))
            {
                var file = await TryAsync(() => web.GetAsync(pictureAddress, "image/jpeg, image/png, image/webp", MaxPictureBytes, limit.Token), cancel);
                if (file is { Complete: true } && PictureSize.Read(file.Content) is var (width, height) && (long)width * height <= MaxPixels)
                {
                    picture = file.Content;
                }
            }

            return facts.Title is null && facts.Summary is null && picture is null
                ? null
                : new ArticlePreview(facts.Title, facts.SiteName, facts.Summary, picture);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Websites fail in many ways, and none of them is a fault in the app.</summary>
    private static async Task<WebFile?> TryAsync(Func<Task<WebFile>> get, CancellationToken cancel)
    {
        try
        {
            return await get();
        }
        catch (Exception error) when (
            // An answer that is not packed as it says gives an InvalidOperationException.
            error is HttpRequestException or InvalidOperationException or IOException or SocketException or InvalidDataException or UriFormatException or NotSupportedException
            || error is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Not every page uses UTF-8. The website says which it is, or the page itself does near its start.</summary>
    private static string TextOf(WebFile page)
    {
        var start = Encoding.Latin1.GetString(page.Content.AsSpan(0, Math.Min(page.Content.Length, 4096)));
        var name = page.Charset;
        if (name is null && start.IndexOf("charset=", StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
        {
            name = new string([.. start[(at + 8)..].TrimStart('"', '\'').TakeWhile(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')]);
        }

        var encoding = Encoding.UTF8;
        try
        {
            encoding = Encoding.GetEncoding(name ?? "utf-8");
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            // An unknown name. UTF-8 is the best guess.
        }

        using var text = new StreamReader(new MemoryStream(page.Content), encoding, detectEncodingFromByteOrderMarks: true);
        return text.ReadToEnd();
    }

    public void Dispose() => _turn.Dispose();
}
