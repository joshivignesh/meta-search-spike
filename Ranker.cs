using System.Globalization;
using System.Text.RegularExpressions;

namespace MetaSearch;

public static class Ranker
{
    // Reciprocal-rank fusion + lexical evidence + recency + per-user domain weights.
    public static List<SearchHit> Merge(
        string query,
        IEnumerable<(string name, double weight, List<SearchHit> hits)> sources,
        IReadOnlyList<PrefRule> rules)
    {
        var byCanonicalUrl = new Dictionary<string, SearchHit>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, weight, hits) in sources)
        {
            foreach (var hit in hits)
            {
                hit.Source = name;
                hit.Domain = DomainOf(hit.Url);
                hit.Parts.Source = weight * (1.0 / (hit.SourceRank + 1));

                if (!hit.SeenIn.Contains(name, StringComparer.OrdinalIgnoreCase))
                    hit.SeenIn.Add(name);

                var key = Canonical(hit.Url);
                if (!byCanonicalUrl.TryGetValue(key, out var existing))
                {
                    byCanonicalUrl[key] = hit;
                    continue;
                }

                // Same page from another source: keep the best rank evidence and richest text.
                foreach (var source in hit.SeenIn)
                    if (!existing.SeenIn.Contains(source, StringComparer.OrdinalIgnoreCase))
                        existing.SeenIn.Add(source);

                if (hit.Parts.Source > existing.Parts.Source)
                {
                    existing.Parts.Source = hit.Parts.Source;
                    existing.Source = hit.Source;
                    existing.SourceRank = hit.SourceRank;
                }
                if (existing.Snippet.Length < hit.Snippet.Length)
                    existing.Snippet = hit.Snippet;
                if (string.IsNullOrWhiteSpace(existing.Date))
                    existing.Date = hit.Date;
            }
        }

        var tokens = Regex.Matches(query.ToLowerInvariant(), @"[a-z0-9]{2,}")
            .Select(m => m.Value)
            .Distinct()
            .ToList();

        var merged = new List<SearchHit>();
        foreach (var hit in byCanonicalUrl.Values)
        {
            var rule = rules.FirstOrDefault(r => MatchesDomain(r.Domain, hit.Domain));
            if (string.Equals(rule?.Action, "block", StringComparison.OrdinalIgnoreCase))
                continue;

            hit.Parts.Text = TextScore(tokens, hit.Title, hit.Snippet);
            hit.Parts.Recency = RecencyBonus(hit.Date);
            hit.Parts.Preference = PreferenceDelta(rule);
            hit.Score = Math.Round(
                hit.Parts.Source + hit.Parts.Text + hit.Parts.Recency + hit.Parts.Preference, 4);
            merged.Add(hit);
        }

        return merged
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static double PreferenceDelta(PrefRule? rule)
    {
        if (rule is null) return 0;
        var weight = rule.Weight <= 0 ? 1.0 : rule.Weight;
        return rule.Action.ToLowerInvariant() switch
        {
            "pin" => 2.0 * weight,
            "boost" => 0.5 * weight,
            "demote" => -0.5 * weight,
            _ => 0
        };
    }

    private static double TextScore(List<string> tokens, string title, string snippet)
    {
        if (tokens.Count == 0) return 0;
        var lowerTitle = title.ToLowerInvariant();
        var lowerSnippet = snippet.ToLowerInvariant();
        double total = 0;

        foreach (var token in tokens)
        {
            if (lowerTitle.Contains(token, StringComparison.Ordinal)) total += 3;
            var count = 0;
            var index = 0;
            while (count < 3 &&
                   (index = lowerSnippet.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += token.Length;
            }
            total += count;
        }
        return Math.Min(1.2, total * 0.12 / tokens.Count);
    }

    private static double RecencyBonus(string? date)
    {
        if (string.IsNullOrWhiteSpace(date)) return 0;
        if (!DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsed))
            return 0;
        var years = (DateTime.UtcNow - parsed).TotalDays / 365.25;
        if (years <= 1) return 0.25;
        if (years <= 3) return 0.12;
        return 0;
    }

    private static bool MatchesDomain(string ruleDomain, string host)
    {
        if (string.IsNullOrWhiteSpace(ruleDomain)) return false;
        var rule = NormaliseHost(ruleDomain);
        return host.Equals(rule, StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith("." + rule, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormaliseHost(string host)
    {
        var value = host.Trim().ToLowerInvariant();
        if (value.Contains("://") && Uri.TryCreate(value, UriKind.Absolute, out var uri))
            value = uri.Host.ToLowerInvariant();
        return value.StartsWith("www.") ? value[4..] : value;
    }

    private static string DomainOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "";
        return NormaliseHost(uri.Host);
    }

    private static string Canonical(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return url.Trim().ToLowerInvariant();
        var path = uri.AbsolutePath.TrimEnd('/');
        return $"{NormaliseHost(uri.Host)}{path}".ToLowerInvariant();
    }
}
