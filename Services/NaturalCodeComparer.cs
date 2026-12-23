namespace ErbWeb.Services;

/// <summary>Sorts LogFrame codes so that "1.2" comes before "1.10".</summary>
public sealed class NaturalCodeComparer : IComparer<string>
{
    public static readonly NaturalCodeComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        x ??= string.Empty;
        y ??= string.Empty;
        int i = 0, j = 0;

        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                int startX = i, startY = j;
                while (i < x.Length && char.IsAsciiDigit(x[i])) i++;
                while (j < y.Length && char.IsAsciiDigit(y[j])) j++;

                var a = x[startX..i].TrimStart('0');
                var b = y[startY..j].TrimStart('0');

                var result = a.Length != b.Length
                    ? a.Length.CompareTo(b.Length)
                    : string.CompareOrdinal(a, b);
                if (result != 0) return result;
            }
            else
            {
                var result = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (result != 0) return result;
                i++;
                j++;
            }
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }
}
