using System.Globalization;
using System.Text;

namespace K7.Server.Domain.Helpers;

/// <summary>
/// Form of a stored sort title: without accents, first letter in upper case. The database
/// orders it as is (ordinal on Postgres "C" and Sqlite), so "Ete" must not land after "Z"
/// and "aventures" after "Zorro".
/// </summary>
public static class SortTitleText
{
    public static string? Normalize(string? sortTitle)
    {
        if (string.IsNullOrWhiteSpace(sortTitle))
            return null;

        return CapitalizeFirstLetter(RemoveDiacritics(sortTitle.Trim()));
    }

    public static string RemoveDiacritics(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(ch);
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string CapitalizeFirstLetter(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (!char.IsLetter(value[i]))
                continue;

            if (char.IsUpper(value[i]))
                return value;

            return value[..i] + char.ToUpperInvariant(value[i]) + value[(i + 1)..];
        }

        return value;
    }
}
