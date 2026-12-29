using System.Globalization;
using System.Text;

namespace Handshakes.Api.Features;

/// <summary>The name and description that someone typed, checked and without spaces around them.</summary>
public record PersonText(string Name, string? Description, Dictionary<string, string[]> Problems)
{
    public static PersonText Read(string name, string? description)
    {
        var problems = new Dictionary<string, string[]>();
        name = name.Trim();
        description = description?.Trim();

        if (!IsPlainLine(name))
        {
            problems["name"] = ["The name has characters that cannot be saved, such as a line break."];
        }
        else if (!name.EnumerateRunes().Any(Rune.IsLetterOrDigit))
        {
            problems["name"] = ["A name needs at least one letter or digit."];
        }
        else if (name.Length > EditEndpoints.MaxNameLength)
        {
            problems["name"] = [$"The name is longer than {EditEndpoints.MaxNameLength} characters."];
        }

        if (description is not null && !IsPlainLine(description))
        {
            problems["description"] = ["The description has characters that cannot be saved, such as a line break."];
        }
        else if (description?.Length > EditEndpoints.MaxDescriptionLength)
        {
            problems["description"] = [$"The description is longer than {EditEndpoints.MaxDescriptionLength} characters."];
        }

        return new PersonText(name, string.IsNullOrEmpty(description) ? null : description, problems);
    }

    public static bool IsPlainLine(string text) => IsPlain(text, severalLines: false);

    /// <summary>
    /// Only real, visible characters. No control characters except, if allowed, the line break \n. No halves of an
    /// emoji. No formatting characters, which are invisible: this covers the ones that force a direction on the text
    /// after them (left-to-right and right-to-left marks, overrides and isolates), the zero-width space, the soft
    /// hyphen and the byte-order mark. The two exceptions are the zero-width joiner and non-joiner, which emoji
    /// sequences (such as 👩‍🚀) and scripts such as Persian need between characters. A name that renders blank, or one
    /// made to look like another by hiding characters in it, is refused.
    /// </summary>
    public static bool IsPlain(string text, bool severalLines)
    {
        for (var i = 0; i < text.Length;)
        {
            if (severalLines && text[i] == '\n')
            {
                i++;
                continue;
            }

            var category = Rune.TryGetRuneAt(text, i, out var rune) ? Rune.GetUnicodeCategory(rune) : UnicodeCategory.Control;
            if (category is UnicodeCategory.Control or UnicodeCategory.LineSeparator
                    or UnicodeCategory.ParagraphSeparator or UnicodeCategory.OtherNotAssigned
                // Invisible formatting, except the zero-width joiner (U+200D) and non-joiner (U+200C), which real
                // names and emoji need. The rest includes every direction-forcing mark, so it must not be relaxed.
                || (category is UnicodeCategory.Format && rune.Value is not (0x200C or 0x200D))
                // A few "letters" that count as letters but render as nothing (the Hangul fillers), so a name of them
                // alone would pass the "needs a letter" rule yet show nothing.
                || rune.Value is 0x115F or 0x1160 or 0x3164 or 0xFFA0)
            {
                return false;
            }

            i += rune.Utf16SequenceLength;
        }

        return true;
    }
}
