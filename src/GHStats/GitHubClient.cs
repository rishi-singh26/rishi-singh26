using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace GHStats;

public sealed class GitHubClient : IDisposable
{
    readonly HttpClient _http = new() { BaseAddress = new Uri("https://api.github.com/") };

    public GitHubClient(string token)
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GHStats");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public void Dispose() => _http.Dispose();

    async Task<JsonElement> QueryAsync(string query, object variables)
    {
        var response = await _http.PostAsJsonAsync("graphql", new { query, variables });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (body.TryGetProperty("errors", out var errors))
            throw new InvalidOperationException($"GitHub GraphQL error: {errors}");
        return body.GetProperty("data").GetProperty("user");
    }

    public async Task<Stats> FetchAsync(string login)
    {
        var user = await QueryAsync("""
            query($login: String!) {
              user(login: $login) {
                createdAt
                followers { totalCount }
                pullRequests { totalCount }
                issues { totalCount }
              }
            }
            """, new { login });

        int stars = 0, repos = 0;
        var languages = new Dictionary<string, (double Size, string? Color)>();
        string? cursor = null;
        do
        {
            var page = (await QueryAsync("""
                query($login: String!, $cursor: String) {
                  user(login: $login) {
                    repositories(first: 50, after: $cursor, ownerAffiliations: OWNER, privacy: PUBLIC, isFork: false) {
                      totalCount
                      pageInfo { hasNextPage endCursor }
                      nodes {
                        stargazerCount
                        languages(first: 20) { edges { size node { name color } } }
                      }
                    }
                  }
                }
                """, new { login, cursor })).GetProperty("repositories");

            repos = page.GetProperty("totalCount").GetInt32();
            foreach (var repo in page.GetProperty("nodes").EnumerateArray())
            {
                stars += repo.GetProperty("stargazerCount").GetInt32();
                foreach (var edge in repo.GetProperty("languages").GetProperty("edges").EnumerateArray())
                {
                    var node = edge.GetProperty("node");
                    var name = node.GetProperty("name").GetString()!;
                    var size = languages.GetValueOrDefault(name).Size + edge.GetProperty("size").GetDouble();
                    languages[name] = (size, node.GetProperty("color").GetString());
                }
            }
            var info = page.GetProperty("pageInfo");
            cursor = info.GetProperty("hasNextPage").GetBoolean() ? info.GetProperty("endCursor").GetString() : null;
        } while (cursor is not null);

        // contributionsCollection spans at most one year, so walk year by year.
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var days = new SortedDictionary<DateOnly, Day>();
        var commits = 0;
        for (var year = user.GetProperty("createdAt").GetDateTime().Year; year <= now.Year; year++)
        {
            var collection = (await QueryAsync("""
                query($login: String!, $from: DateTime!, $to: DateTime!) {
                  user(login: $login) {
                    contributionsCollection(from: $from, to: $to) {
                      totalCommitContributions
                      contributionCalendar { weeks { contributionDays { date contributionCount contributionLevel } } }
                    }
                  }
                }
                """, new { login, from = $"{year}-01-01T00:00:00Z", to = $"{year}-12-31T23:59:59Z" }))
                .GetProperty("contributionsCollection");

            commits += collection.GetProperty("totalCommitContributions").GetInt32();
            foreach (var week in collection.GetProperty("contributionCalendar").GetProperty("weeks").EnumerateArray())
                foreach (var d in week.GetProperty("contributionDays").EnumerateArray())
                {
                    var date = DateOnly.Parse(d.GetProperty("date").GetString()!);
                    if (date > today) continue;
                    var level = d.GetProperty("contributionLevel").GetString() switch
                    {
                        "FIRST_QUARTILE" => 1, "SECOND_QUARTILE" => 2,
                        "THIRD_QUARTILE" => 3, "FOURTH_QUARTILE" => 4, _ => 0,
                    };
                    days[date] = new Day(date, d.GetProperty("contributionCount").GetInt32(), level);
                }
        }

        var recent = (await QueryAsync("""
            query($login: String!) {
              user(login: $login) {
                contributionsCollection {
                  commitContributionsByRepository(maxRepositories: 100) {
                    contributions { totalCount }
                    repository {
                      isPrivate
                      primaryLanguage { name }
                      repositoryTopics(first: 10) { nodes { topic { name } } }
                    }
                  }
                }
              }
            }
            """, new { login })).GetProperty("contributionsCollection").GetProperty("commitContributionsByRepository");

        var focus = new Dictionary<string, double>();
        foreach (var item in recent.EnumerateArray())
        {
            var repo = item.GetProperty("repository");
            // The output is public, so private repositories never feed it, whatever the token can see.
            if (repo.GetProperty("isPrivate").GetBoolean()) continue;
            var language = repo.GetProperty("primaryLanguage") is { ValueKind: JsonValueKind.Object } l
                ? l.GetProperty("name").GetString() : null;
            var topics = repo.GetProperty("repositoryTopics").GetProperty("nodes").EnumerateArray()
                .Select(n => n.GetProperty("topic").GetProperty("name").GetString()!);
            var area = Focus.Classify(language, topics);
            focus[area] = focus.GetValueOrDefault(area) + item.GetProperty("contributions").GetProperty("totalCount").GetInt32();
        }

        int Total(string name) => user.GetProperty(name).GetProperty("totalCount").GetInt32();
        return new Stats(
            login, commits, Total("pullRequests"), Total("issues"), stars, repos, Total("followers"),
            days.Values.ToList(),
            languages.Select(p => new Share(p.Key, p.Value.Size, p.Value.Color)).OrderByDescending(s => s.Value).ToList(),
            focus.Select(p => new Share(p.Key, p.Value)).OrderByDescending(s => s.Value).ToList());
    }
}
