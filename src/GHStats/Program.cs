using System.Text;
using GHStats;

var sample = args.Contains("--sample");
var login = Environment.GetEnvironmentVariable("GH_LOGIN") ?? "rishi-singh26";
var output = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "stats";

Stats stats;
if (sample)
{
    stats = Sample.Create(login);
}
else
{
    var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
    if (string.IsNullOrWhiteSpace(token))
    {
        Console.Error.WriteLine("Set GITHUB_TOKEN, or pass --sample to preview with made-up data.");
        return 1;
    }
    using var client = new GitHubClient(token);
    stats = await client.FetchAsync(login);
}

Directory.CreateDirectory(output);
foreach (var theme in new[] { Theme.Light, Theme.Dark })
    foreach (var card in Cards.All)
        File.WriteAllText(
            Path.Combine(output, $"{card.Id}-{theme.Name}.svg"),
            Cards.Render(card.Title, card.Body(stats, theme), theme, sample),
            new UTF8Encoding(false));

Console.WriteLine($"Wrote {Cards.All.Length * 2} cards to {output}/");
return 0;
