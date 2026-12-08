namespace GHStats;

// Made-up numbers for previewing the layout without a token. Cards are labelled SAMPLE DATA.
public static class Sample
{
    public static Stats Create(string login)
    {
        var random = new Random(26);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var days = Enumerable.Range(0, 2800).Select(i =>
        {
            var level = random.Next(0, 5);
            return new Day(today.AddDays(i - 2799), level * 2, level);
        }).ToList();
        return new Stats(login, 1234, 56, 12, 34, 40, 8, days,
            [new("Swift", 50, "#F05138"), new("C", 15, "#555555"), new("TypeScript", 13, "#3178c6"),
             new("Dart", 8, "#00B4AB"), new("HTML", 6, "#e34c26"), new("CSS", 4, "#663399")],
            [new("Frontend", 40), new("Mobile", 30), new("Backend", 15), new("Systems", 10), new("DevOps", 5)]);
    }
}
