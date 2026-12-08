namespace GHStats;

public record Day(DateOnly Date, int Count, int Level);
public record Share(string Name, double Value, string? Color = null);

public record Stats(
    string Login, int Commits, int PullRequests, int Issues, int Stars, int Repos, int Followers,
    IReadOnlyList<Day> Days, IReadOnlyList<Share> Languages, IReadOnlyList<Share> Focus);

public record Streak(int Length, DateOnly? Start, DateOnly? End);

public static class Streaks
{
    // Days must be sorted and contiguous. A quiet "today" does not break the current streak yet.
    public static (Streak Current, Streak Longest) From(IReadOnlyList<Day> days)
    {
        var run = new Streak(0, null, null);
        var longest = run;
        var beforeLast = run;
        foreach (var day in days)
        {
            beforeLast = run;
            run = day.Count > 0
                ? new Streak(run.Length + 1, run.Start ?? day.Date, day.Date)
                : new Streak(0, null, null);
            if (run.Length > longest.Length) longest = run;
        }
        return (run.Length > 0 ? run : beforeLast, longest);
    }
}

// Edit these rules to change how "Recent focus" is grouped.
public static class Focus
{
    static readonly (string Name, string[] Keys)[] Rules =
    [
        ("Mobile", ["swift", "kotlin", "dart", "objective-c", "ios", "android", "flutter", "swiftui"]),
        ("Frontend", ["typescript", "javascript", "html", "css", "vue", "svelte", "react"]),
        ("Backend", ["c#", "go", "java", "python", "php", "ruby", "api", "server", "backend"]),
        ("Systems", ["c", "c++", "rust", "assembly", "zig"]),
        ("DevOps", ["shell", "dockerfile", "hcl", "docker", "devops"]),
    ];

    // Topics win over the primary language, so a TypeScript repo tagged "backend" counts as Backend.
    public static string Classify(string? language, IEnumerable<string> topics)
    {
        foreach (var key in topics.Append(language ?? ""))
            foreach (var rule in Rules)
                if (rule.Keys.Contains(key.ToLowerInvariant())) return rule.Name;
        return "Other";
    }
}
