using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Handshakes.Api.Preview;

/// <param name="Content">The first part, if there was more than asked for.</param>
/// <param name="Address">Where it came from in the end.</param>
public record WebFile(Uri Address, string? Charset, byte[] Content, bool Complete);

/// <summary>
/// Gets files from public websites only. The address comes from outside, and a website can send the app on to another one,
/// so without this a website could make the app talk to the owner's own computer or home network. One gap is left: some
/// routers answer from inside the home on their public address, which the app does not know.
/// </summary>
public class PublicWeb : IDisposable
{
    private const int MaxRedirects = 5;

    /// <summary>Everything in IPv4 that is not an ordinary address on the internet.</summary>
    private static readonly IPNetwork[] NotPublic =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24",
            "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24",
            "224.0.0.0/4", "240.0.0.0/4",
        }.Select(IPNetwork.Parse),
    ];

    private readonly HttpClient _client;

    public PublicWeb()
    {
        // Made here and not by the app's factory, which would write every address to the log.
        _client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            MaxResponseHeadersLength = 64,
            ConnectCallback = ConnectAsync,
        })
        {
            // The caller sets one limit for everything together.
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; ArticlePreview/1.0)");
    }

    /// <summary>Gets a file, or its first part. Fails with an <see cref="HttpRequestException"/>.</summary>
    public async Task<WebFile> GetAsync(Uri address, string accept, int maxBytes, CancellationToken cancel)
    {
        for (var redirects = 0; redirects <= MaxRedirects; redirects++)
        {
            if (!MayAsk(address))
            {
                throw new HttpRequestException("This is not an ordinary web address.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Accept.ParseAdd(accept);
            using var answer = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            if ((int)answer.StatusCode is 301 or 302 or 303 or 307 or 308 && answer.Headers.Location is { } next)
            {
                address = new Uri(address, next);
                continue;
            }

            answer.EnsureSuccessStatusCode();
            var buffer = new byte[maxBytes + 1];
            await using var content = await answer.Content.ReadAsStreamAsync(cancel);
            // Counted after unpacking, because a small answer can unpack to a huge one.
            var length = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancel);
            return new WebFile(
                address,
                answer.Content.Headers.ContentType?.CharSet?.Trim('"'),
                buffer[..Math.Min(length, maxBytes)],
                length <= maxBytes);
        }

        throw new HttpRequestException("This address keeps sending the app on to another one.");
    }

    protected virtual bool MayAsk(Uri address) =>
        (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps) && address.IsDefaultPort && address.UserInfo == "";

    protected virtual bool MayConnect(IPAddress address) => IsPublic(address) && !IsNearby(address);

    public static bool IsPublic(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork && !NotPublic.Any(network => network.Contains(address));

    /// <summary>Whether this computer has this address, or one in the same network. A few computers have public ones.</summary>
    private static bool IsNearby(IPAddress address) => NetworkInterface.GetAllNetworkInterfaces()
        .SelectMany(network => network.GetIPProperties().UnicastAddresses)
        .Where(own => own.Address.AddressFamily == AddressFamily.InterNetwork)
        // Some programs, such as those for a VPN, say that the whole internet is in their network.
        .Any(own => own.Address.Equals(address) || own.PrefixLength >= 8 && NetworkOf(own.Address, own.PrefixLength).Contains(address));

    private static IPNetwork NetworkOf(IPAddress address, int prefix)
    {
        var bytes = address.GetAddressBytes();
        for (var bit = prefix; bit < 32; bit++)
        {
            bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
        }

        return new IPNetwork(new IPAddress(bytes), prefix);
    }

    /// <summary>
    /// Looks the name up once, checks the answer, and connects to that same answer. A second look could give another one.
    /// Only IPv4, because devices at home often have IPv6 addresses that look like any other on the internet.
    /// </summary>
    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancel)
    {
        var found = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, AddressFamily.InterNetwork, cancel);
        if (found.Length == 0 || !found.All(MayConnect))
        {
            throw new HttpRequestException("This address is not on the public internet.");
        }

        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(found, context.DnsEndPoint.Port, cancel);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        GC.SuppressFinalize(this);
    }
}
