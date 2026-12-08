using System.Globalization;
using System.Security;
using System.Text;

namespace GHStats;

// Values from @primer/primitives 11.10.1 (light.css and dark.css).
public record Theme(string Name, string Fg, string Muted, string Accent, string Border, string[] Levels)
{
    public static readonly Theme Light = new("light", "#1f2328", "#59636e", "#0969da", "#d1d9e0",
        ["#eff2f5", "#aceebb", "#4ac26b", "#2da44e", "#116329"]);
    public static readonly Theme Dark = new("dark", "#f0f6fc", "#9198a1", "#4493f8", "#3d444d",
        ["#151b23", "#033a16", "#196c2e", "#2ea043", "#56d364"]);
}

// Every card has the same size, so GitHub can wrap them two per row or one per row.
public static class Cards
{
    public const int Width = 410, Height = 200;

    public static readonly (string Id, string Title, Func<Stats, Theme, string> Body)[] All =
    [
        ("overview", "Overview", Overview),
        ("streaks", "Streaks", StreakCard),
        ("activity", "Last 26 weeks", Activity),
        ("impact", "Monthly contributions", Impact),
        ("history", "Yearly contributions", History),
        ("languages", "Languages", (s, t) => Bars(s.Languages, t, useShareColor: true)),
        ("focus", "Recent focus", (s, t) => Bars(s.Focus, t, useShareColor: false)),
    ];

    public static string Render(string title, string body, Theme theme, bool sample) => $"""
        <svg xmlns="http://www.w3.org/2000/svg" width="{Width}" height="{Height}" viewBox="0 0 {Width} {Height}" role="img" aria-label="{Esc(title)}">
        <style>text{"{"}font-family:-apple-system,BlinkMacSystemFont,"Segoe UI","Noto Sans",Helvetica,Arial,sans-serif;font-size:12px{"}"}</style>
        <rect x="0.5" y="0.5" width="{Width - 1}" height="{Height - 1}" rx="6" fill="none" stroke="{theme.Border}"/>
        {Text(16, 28, title, theme.Fg, 14, weight: 600)}
        {(sample ? Text(Width - 16, 28, "SAMPLE DATA", theme.Muted, anchor: "end") : "")}
        {body}
        </svg>
        """;

    static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    static string Esc(string value) => SecurityElement.Escape(value)!;

    static string Text(double x, double y, string value, string fill, int size = 12, string anchor = "start", int weight = 400) =>
        $"""<text x="{N(x)}" y="{N(y)}" fill="{fill}" text-anchor="{anchor}" font-weight="{weight}" style="font-size:{size}px">{Esc(value)}</text>""";

    static string Rect(double x, double y, double w, double h, string fill, int radius = 2) =>
        $"""<rect x="{N(x)}" y="{N(y)}" width="{N(w)}" height="{N(h)}" rx="{radius}" fill="{fill}"/>""";

    static string Overview(Stats s, Theme t)
    {
        (string Label, int Value)[] items =
        [
            ("Commits", s.Commits), ("Pull requests", s.PullRequests), ("Issues", s.Issues),
            ("Stars earned", s.Stars), ("Public repos", s.Repos), ("Followers", s.Followers),
        ];
        return string.Concat(items.Select((item, i) =>
        {
            var x = 16 + i % 3 * 132;
            var y = 80 + i / 3 * 66;
            return Text(x, y, item.Value.ToString("N0", CultureInfo.InvariantCulture), t.Fg, 24, weight: 600)
                 + Text(x, y + 20, item.Label, t.Muted);
        }));
    }

    static string StreakCard(Stats s, Theme t)
    {
        var (current, longest) = Streaks.From(s.Days);
        string Range(Streak k) => k.Start is { } a && k.End is { } b
            ? $"{a.ToString("MMM d", CultureInfo.InvariantCulture)} – {b.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}"
            : "No active streak";
        string Column(int x, string label, Streak k, string color) =>
            Text(x, 105, k.Length.ToString(), color, 44, "middle", 600)
            + Text(x, 130, label, t.Fg, 13, "middle")
            + Text(x, 152, Range(k), t.Muted, 11, "middle");
        return Column(108, "Current streak (days)", current, t.Accent)
             + Column(302, "Longest streak (days)", longest, t.Fg);
    }

    static string Activity(Stats s, Theme t)
    {
        if (s.Days.Count == 0) return Text(16, 100, "No contributions yet", t.Muted);
        var last = s.Days[^1].Date;
        var first = last.AddDays(-(int)last.DayOfWeek - 25 * 7);
        var shown = s.Days.Where(d => d.Date >= first).ToList();
        var cells = string.Concat(shown.Select(d =>
            Rect(16 + (d.Date.DayNumber - first.DayNumber) / 7 * 14.6, 50 + (int)d.Date.DayOfWeek * 15, 12, 12, t.Levels[d.Level])));
        return cells + Text(16, 180, $"{shown.Sum(d => d.Count):N0} contributions", t.Muted);
    }

    static string Impact(Stats s, Theme t)
    {
        if (s.Days.Count == 0) return Text(16, 100, "No contributions yet", t.Muted);
        var end = s.Days[^1].Date;
        var months = Enumerable.Range(0, 6).Select(i => end.AddMonths(i - 5)).Select(m => (
            Label: m.ToString("MMM", CultureInfo.InvariantCulture),
            Total: s.Days.Where(d => d.Date.Year == m.Year && d.Date.Month == m.Month).Sum(d => d.Count))).ToList();
        var max = Math.Max(1, months.Max(m => m.Total));
        return string.Concat(months.Select((m, i) =>
        {
            var height = 100.0 * m.Total / max;
            var x = 28 + i * 62;
            return Rect(x, 164 - height, 44, height, t.Levels[3], 3)
                 + Text(x + 22, 157 - height, m.Total.ToString(), t.Muted, 11, "middle")
                 + Text(x + 22, 182, m.Label, t.Muted, 11, "middle");
        }));
    }

    static string History(Stats s, Theme t)
    {
        // The ten most recent years fit; the last bar is the year still in progress.
        var years = s.Days.GroupBy(d => d.Date.Year)
            .Select(g => (Year: g.Key, Total: g.Sum(d => d.Count)))
            .SkipWhile(y => y.Total == 0)
            .TakeLast(10).ToList();
        if (years.Count == 0) return Text(16, 100, "No contributions yet", t.Muted);
        var max = Math.Max(1, years.Max(y => y.Total));
        var slot = 378.0 / years.Count;
        var width = Math.Min(44, slot * 0.7);
        return string.Concat(years.Select((y, i) =>
        {
            var height = 100.0 * y.Total / max;
            var middle = 16 + slot * i + slot / 2;
            return Rect(middle - width / 2, 164 - height, width, height, t.Levels[3], 3)
                 + Text(middle, 157 - height, y.Total.ToString("N0", CultureInfo.InvariantCulture), t.Muted, 11, "middle")
                 + Text(middle, 182, y.Year.ToString(), t.Muted, 11, "middle");
        }));
    }

    static string Bars(IReadOnlyList<Share> shares, Theme t, bool useShareColor)
    {
        var total = shares.Sum(s => s.Value);
        if (total <= 0) return Text(16, 100, "No public data yet", t.Muted);
        var rows = shares.Take(5).ToList();
        if (shares.Count > 5)
        {
            // Fold the tail into one row, merging with an existing "Other".
            rows = shares.Where(s => s.Name != "Other").Take(4).ToList();
            rows.Add(new Share("Other", total - rows.Sum(s => s.Value)));
        }
        var body = new StringBuilder();
        for (var i = 0; i < rows.Count; i++)
        {
            var y = 58 + i * 27;
            var part = rows[i].Value / total;
            var color = useShareColor ? rows[i].Color ?? t.Muted : t.Accent;
            body.Append(Text(16, y, rows[i].Name, t.Fg))
                .Append(Rect(130, y - 9, 218, 8, t.Levels[0], 4))
                .Append(Rect(130, y - 9, Math.Max(2, 218 * part), 8, color, 4))
                .Append(Text(394, y, $"{N(Math.Round(part * 100))}%", t.Muted, anchor: "end"));
        }
        return body.ToString();
    }
}
