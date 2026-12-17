using System.Globalization;
using System.Text.RegularExpressions;

namespace ClipShot.Services;

/// <summary>
/// Numbering styles for step markers: plain digits, letters, or outline (1.1 / 1a).
/// </summary>
internal enum NumberingStyle
{
    /// <summary>1, 2, 3…</summary>
    Decimal = 0,
    /// <summary>a, b, c…</summary>
    Alpha = 1,
    /// <summary>1, 1.1, 1.2, 2…</summary>
    OutlineDot = 2,
    /// <summary>1, 1a, 1b, 2…</summary>
    OutlineLetter = 3
}

/// <summary>
/// Pure helpers for allocating the next step label with gap reuse.
/// Nest (Shift / Sub) only applies to outline styles.
/// </summary>
internal static class StepNumbering
{
    private static readonly Regex OutlineLetterPattern = new(@"^(\d+)([a-z]+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string DisplayName(NumberingStyle style) => style switch
    {
        NumberingStyle.Decimal => "1",
        NumberingStyle.Alpha => "a",
        NumberingStyle.OutlineDot => "1.1",
        NumberingStyle.OutlineLetter => "1a",
        _ => "1"
    };

    public static string ToolTip(NumberingStyle style) => style switch
    {
        NumberingStyle.Decimal => "Numbers: 1, 2, 3…",
        NumberingStyle.Alpha => "Letters: a, b, c…",
        NumberingStyle.OutlineDot => "Outline: 1, 1.1, 1.2… (Shift or Sub nests)",
        NumberingStyle.OutlineLetter => "Outline: 1, 1a, 1b… (Shift or Sub nests)",
        _ => "Numbers"
    };

    public static bool SupportsNesting(NumberingStyle style) =>
        style is NumberingStyle.OutlineDot or NumberingStyle.OutlineLetter;

    public static bool MatchesStyle(string text, NumberingStyle style)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        return style switch
        {
            NumberingStyle.Decimal =>
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0
                && text.All(char.IsDigit),
            NumberingStyle.Alpha => text.Length > 0 && text.All(c => c is >= 'a' and <= 'z'),
            NumberingStyle.OutlineDot =>
                text.All(c => char.IsDigit(c) || c == '.') &&
                text.Split('.', StringSplitOptions.RemoveEmptyEntries).All(part =>
                    int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0),
            NumberingStyle.OutlineLetter =>
                OutlineLetterPattern.IsMatch(text) ||
                (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var top) && top > 0 && text.All(char.IsDigit)),
            _ => false
        };
    }

    /// <summary>
    /// Next label for the style. When <paramref name="nest"/> is true (outline only),
    /// places the next child under <paramref name="lastPlaced"/> (or its top-level root).
    /// </summary>
    public static string NextLabel(
        NumberingStyle style,
        IEnumerable<string> existingLabels,
        bool nest,
        string? lastPlaced)
    {
        var used = existingLabels
            .Where(label => MatchesStyle(label, style))
            .ToHashSet(StringComparer.Ordinal);

        return style switch
        {
            NumberingStyle.Decimal => NextDecimal(used),
            NumberingStyle.Alpha => NextAlpha(used),
            NumberingStyle.OutlineDot => nest
                ? NextOutlineDotChild(used, lastPlaced)
                : NextOutlineDotTop(used),
            NumberingStyle.OutlineLetter => nest
                ? NextOutlineLetterChild(used, lastPlaced)
                : NextOutlineLetterTop(used),
            _ => NextDecimal(used)
        };
    }

    private static string NextDecimal(HashSet<string> used)
    {
        var numbers = used
            .Select(label => int.TryParse(label, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(n => n > 0)
            .ToHashSet();
        var next = 1;
        while (numbers.Contains(next))
            next++;
        return next.ToString(CultureInfo.InvariantCulture);
    }

    private static string NextAlpha(HashSet<string> used)
    {
        var next = 1;
        while (used.Contains(ToAlpha(next)))
            next++;
        return ToAlpha(next);
    }

    private static string NextOutlineDotTop(HashSet<string> used)
    {
        var tops = used
            .Select(TopLevelNumber)
            .Where(n => n > 0)
            .ToHashSet();
        // Also treat bare "1", "2" as top-level occupancy.
        foreach (var label in used)
        {
            if (int.TryParse(label, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0)
                tops.Add(n);
        }

        var next = 1;
        while (tops.Contains(next) || used.Contains(next.ToString(CultureInfo.InvariantCulture)))
            next++;
        return next.ToString(CultureInfo.InvariantCulture);
    }

    private static string NextOutlineDotChild(HashSet<string> used, string? lastPlaced)
    {
        var parent = ResolveDotParent(used, lastPlaced);
        if (parent is null)
            return NextOutlineDotTop(used);

        var prefix = parent + ".";
        var children = new HashSet<int>();
        foreach (var label in used)
        {
            if (!label.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            var rest = label[prefix.Length..];
            // Direct child only: "1.2" under "1", not "1.2.3" counted as child index of "1" via multi-segment.
            if (rest.Contains('.', StringComparison.Ordinal))
            {
                var first = rest.Split('.', 2)[0];
                if (int.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out var multi) && multi > 0)
                    children.Add(multi);
                continue;
            }

            if (int.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx) && idx > 0)
                children.Add(idx);
        }

        var next = 1;
        while (children.Contains(next))
            next++;
        return prefix + next.ToString(CultureInfo.InvariantCulture);
    }

    private static string? ResolveDotParent(HashSet<string> used, string? lastPlaced)
    {
        // Nest = children of a top-level marker (1 → 1.1, 1.2). If the last label is
        // already a child (1.1), keep adding siblings under the same parent (1.2).
        if (!string.IsNullOrWhiteSpace(lastPlaced) &&
            MatchesStyle(lastPlaced, NumberingStyle.OutlineDot) &&
            used.Contains(lastPlaced))
        {
            var lastDot = lastPlaced.LastIndexOf('.');
            return lastDot > 0 ? lastPlaced[..lastDot] : lastPlaced;
        }

        // Fall back to the highest top-level number still on the canvas.
        var bestTop = used.Select(TopLevelNumber).Where(n => n > 0).DefaultIfEmpty(0).Max();
        if (bestTop <= 0)
            return null;

        var bare = bestTop.ToString(CultureInfo.InvariantCulture);
        return bare;
    }

    private static string NextOutlineLetterTop(HashSet<string> used) => NextOutlineDotTop(used);

    private static string NextOutlineLetterChild(HashSet<string> used, string? lastPlaced)
    {
        var parentNum = ResolveLetterParentNumber(used, lastPlaced);
        if (parentNum is null)
            return NextOutlineLetterTop(used);

        var parent = parentNum.Value.ToString(CultureInfo.InvariantCulture);
        var children = new HashSet<int>();
        foreach (var label in used)
        {
            var match = OutlineLetterPattern.Match(label);
            if (!match.Success)
                continue;
            if (!string.Equals(match.Groups[1].Value, parent, StringComparison.Ordinal))
                continue;
            children.Add(FromAlpha(match.Groups[2].Value.ToLowerInvariant()));
        }

        var next = 1;
        while (children.Contains(next))
            next++;
        return parent + ToAlpha(next);
    }

    private static int? ResolveLetterParentNumber(HashSet<string> used, string? lastPlaced)
    {
        if (!string.IsNullOrWhiteSpace(lastPlaced))
        {
            if (int.TryParse(lastPlaced, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bare) &&
                bare > 0 && used.Contains(lastPlaced))
                return bare;

            var match = OutlineLetterPattern.Match(lastPlaced);
            if (match.Success &&
                int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromChild) &&
                used.Contains(lastPlaced))
                return fromChild;
        }

        var tops = used
            .Select(TopLevelNumber)
            .Where(n => n > 0)
            .DefaultIfEmpty(0)
            .Max();
        return tops > 0 ? tops : null;
    }

    private static int TopLevelNumber(string label)
    {
        var head = label.Split('.', 2)[0];
        var letters = OutlineLetterPattern.Match(label);
        if (letters.Success)
            head = letters.Groups[1].Value;
        return int.TryParse(head, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0;
    }

    /// <summary>1 → a, 26 → z, 27 → aa.</summary>
    internal static string ToAlpha(int index)
    {
        if (index <= 0)
            return "a";

        var value = index;
        var chars = new Stack<char>();
        while (value > 0)
        {
            value--;
            chars.Push((char)('a' + value % 26));
            value /= 26;
        }

        return new string(chars.ToArray());
    }

    internal static int FromAlpha(string alpha)
    {
        var n = 0;
        foreach (var c in alpha)
        {
            if (c is < 'a' or > 'z')
                return 0;
            n = n * 26 + (c - 'a' + 1);
        }

        return n;
    }
}
