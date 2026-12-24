using System.Globalization;
using System.Text.RegularExpressions;
using System.Text;

namespace HeritageTrail.Web.Application.Common;

public static class Slug
{
    /// <summary>Converts a title into a URL-safe ASCII slug.</summary>
    public static string Create(string value)
    {
        // Step 1: split accented letters into the base letter and the accent, then drop the accents.
        var text = value.Trim().Normalize(NormalizationForm.FormD);
        var letters = new StringBuilder();
        foreach (var character in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                letters.Append(PlainLetter(character) ?? character.ToString());
            }
        }

        // Step 2: lower case, replace everything that is not a letter or a digit with a hyphen, trim the ends.
        var ascii = letters.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        var slug = Regex.Replace(ascii, "[^a-z0-9]+", "-").Trim('-');

        // Step 3: a name written entirely in non-Latin letters would give an empty slug; a short unique code
        // keeps the address valid in that case.
        return slug.Length > 0 ? slug : Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>
    /// The usual spelling of letters that are not a base letter plus an accent, such as "đ" in "Đền Ngọc Sơn".
    /// Null for every other character.
    /// </summary>
    public static string? PlainLetter(int character) => character switch
    {
        'đ' or 'Đ' => "d", 'ı' => "i", 'ß' or 'ẞ' => "ss", 'ø' or 'Ø' => "o", 'ł' or 'Ł' => "l",
        'æ' or 'Æ' => "ae", 'œ' or 'Œ' => "oe", _ => null
    };
}
