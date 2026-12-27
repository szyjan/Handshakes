using System.Globalization;
using System.Text;

namespace Handshakes.Api.Data;

public static class SearchName
{
    /// <summary>Turns "Łódź" into "lodz", so a search works with or without accents.</summary>
    public static string From(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            // These letters are not a base letter plus an accent, so removing accents does not change them.
            result.Append(char.ToLowerInvariant(c) switch
            {
                'ł' => "l",
                'ø' => "o",
                'đ' => "d",
                'ß' => "ss",
                'æ' => "ae",
                'œ' => "oe",
                var other => other.ToString(),
            });
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }
}
