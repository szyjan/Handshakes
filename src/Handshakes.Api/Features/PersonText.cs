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

    /// <summary>
    /// One line of real characters. No line breaks or other control characters, no halves of an emoji,
    /// and nothing that forces a direction on the text after it.
    /// </summary>
    private static bool IsPlainLine(string text)
    {
        for (var i = 0; i < text.Length;)
        {
            if (!Rune.TryGetRuneAt(text, i, out var rune)
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.LineSeparator
                    or UnicodeCategory.ParagraphSeparator or UnicodeCategory.OtherNotAssigned
                || rune.Value is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069))
            {
                return false;
            }

            i += rune.Utf16SequenceLength;
        }

        return true;
    }
}
