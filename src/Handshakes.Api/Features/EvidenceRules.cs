using System.Globalization;
using Handshakes.Api.Data;

namespace Handshakes.Api.Features;

/// <summary>The facts of an evidence item, apart from its type and picture.</summary>
/// <param name="Text">The note, the quote, the caption of the photo, or a quote from the article.</param>
/// <param name="QuotedPerson">Who said the quote.</param>
/// <param name="EventDate">When the documented event happened: 2015, 2015-06 or 2015-06-14.</param>
public record EvidenceFacts(
    string? Text,
    string? QuotedPerson,
    string? EventDate,
    string? Url,
    string? Title,
    string? SiteName,
    string? Summary)
{
    public static readonly EvidenceFacts None = new(null, null, null, null, null, null, null);
}

/// <summary>What evidence of each type must and may have.</summary>
public static class EvidenceRules
{
    // A backup that breaks one of these is refused, so a lower number would refuse backups that people already have.
    public const int MaxTextLength = 4000;
    public const int MaxNameLength = 200;
    public const int MaxUrlLength = 2000;
    public const int MaxTitleLength = 300;
    public const int MaxSummaryLength = 1000;

    private static readonly (string Name, Func<EvidenceFacts, string?> Get, int MaxLength, EvidenceType[] Types)[] Fields =
    [
        ("text", f => f.Text, MaxTextLength, Enum.GetValues<EvidenceType>()),
        ("quotedPerson", f => f.QuotedPerson, MaxNameLength, [EvidenceType.Quote]),
        ("url", f => f.Url, MaxUrlLength, [EvidenceType.Quote, EvidenceType.Photo, EvidenceType.Article]),
        ("title", f => f.Title, MaxTitleLength, [EvidenceType.Article]),
        ("siteName", f => f.SiteName, MaxNameLength, [EvidenceType.Article]),
        ("summary", f => f.Summary, MaxSummaryLength, [EvidenceType.Article]),
    ];

    /// <summary>Tidies what someone typed, and says what is wrong with it.</summary>
    public static (EvidenceFacts Facts, Dictionary<string, string[]> Problems) Read(
        EvidenceType type, EvidenceFacts typed, DateOnly today)
    {
        var facts = new EvidenceFacts(
            Tidy(typed.Text?.ReplaceLineEndings("\n").Replace('\t', ' ')),
            Tidy(typed.QuotedPerson),
            Tidy(typed.EventDate),
            Tidy(typed.Url),
            Tidy(typed.Title),
            Tidy(typed.SiteName),
            Tidy(typed.Summary));
        var problems = new Dictionary<string, string[]>();
        if (facts.Url is { } url)
        {
            if (PersonText.IsPlainLine(url) && WebAddress(url) is { } address)
            {
                // The way it is written here can be longer than what was typed, so its length is checked after this.
                facts = facts with { Url = address.AbsoluteUri };
            }
            else
            {
                problems["url"] = ["This is not a full web address. It has to start with https:// or http://."];
            }
        }

        if (facts.EventDate is { } date && (FirstDay(date) is not { } day || day > today))
        {
            problems["eventDate"] = ["The date has to be a year, a month or a day that exists and is not in the future, such as 2015, 2015-06 or 2015-06-14."];
        }

        foreach (var field in Fields.Where(f => !problems.ContainsKey(f.Name)))
        {
            if (field.Get(facts) is not { } value)
            {
                continue;
            }

            if (!field.Types.Contains(type))
            {
                problems[field.Name] = ["This does not belong to this type of evidence."];
            }
            else if (!PersonText.IsPlain(value, severalLines: field.Name == "text"))
            {
                problems[field.Name] = ["The text has characters that cannot be saved."];
            }
            else if (value.Length > field.MaxLength)
            {
                problems[field.Name] = [$"The text is longer than {field.MaxLength} characters."];
            }
        }

        if (type is EvidenceType.Note or EvidenceType.Quote && facts.Text is null)
        {
            problems["text"] = ["Some text is needed."];
        }

        if (type is EvidenceType.Article && facts.Url is null)
        {
            problems["url"] = ["The web address of the article is needed."];
        }

        return (facts, problems);
    }

    /// <summary>
    /// Whether an item from a backup is safe to keep. This may only become less strict, or backups that people already have
    /// would be refused. So it does not look at today's date, or at how an address would be written today.
    /// </summary>
    public static bool MayBeRestored(EvidenceType type, EvidenceFacts facts) =>
        (facts.EventDate is null || FirstDay(facts.EventDate) is not null)
        && (facts.Url is null || WebAddress(facts.Url) is not null)
        && (type is not (EvidenceType.Note or EvidenceType.Quote) || facts.Text is not null)
        && (type is not EvidenceType.Article || facts.Url is not null)
        && Fields.All(field => field.Get(facts) is not { } value
            || value != "" && value.Length <= field.MaxLength && field.Types.Contains(type)
            && PersonText.IsPlain(value, severalLines: field.Name == "text"));

    private static string? Tidy(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static Uri? WebAddress(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
        && address.UserInfo == "" ? address : null;

    /// <summary>The first day of a year or month, or the day itself. Null if there is no such date.</summary>
    private static DateOnly? FirstDay(string date) => DateOnly.TryParseExact(
        date.Length switch { 4 => date + "-01-01", 7 => date + "-01", _ => date },
        "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
