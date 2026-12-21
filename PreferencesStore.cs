using System.Text.Json;
using System.Text.RegularExpressions;

namespace MetaSearch;

public sealed class PreferencesStore
{
    private readonly string _path;
    private readonly object _lock = new();
    private List<PrefRule> _rules = new();

    public PreferencesStore()
    {
        _path = Environment.GetEnvironmentVariable("PREF_STORE")
                ?? Path.Combine(AppContext.BaseDirectory, "preferences.json");
        Load();
    }

    public IReadOnlyList<PrefRule> GetAll()
    {
        lock (_lock) return _rules.Select(r => new PrefRule
        {
            Domain = r.Domain, Action = r.Action, Weight = r.Weight
        }).ToList();
    }

    public PrefRule Upsert(PrefRule incoming)
    {
        var domain = Normalise(incoming.Domain);
        if (!Regex.IsMatch(domain, @"^(?!-)[a-z0-9-]+(\.[a-z0-9-]+)+$", RegexOptions.IgnoreCase))
            throw new ArgumentException("Invalid domain", nameof(incoming));

        var allowed = new[] { "boost", "demote", "pin", "block" };
        var action = incoming.Action.ToLowerInvariant();
        if (!allowed.Contains(action))
            throw new ArgumentException("Action must be boost, demote, pin or block", nameof(incoming));

        var rule = new PrefRule
        {
            Domain = domain,
            Action = action,
            Weight = incoming.Weight <= 0 ? 1.0 : Math.Min(3.0, incoming.Weight)
        };

        lock (_lock)
        {
            _rules.RemoveAll(r => string.Equals(r.Domain, domain, StringComparison.OrdinalIgnoreCase));
            _rules.Add(rule);
            Save();
        }
        return rule;
    }

    public bool Remove(string domain)
    {
        domain = Normalise(domain);
        lock (_lock)
        {
            var removed = _rules.RemoveAll(r => string.Equals(r.Domain, domain, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) Save();
            return removed > 0;
        }
    }

    private static string Normalise(string value)
    {
        var domain = value.Trim().ToLowerInvariant();
        if (domain.Contains("://") && Uri.TryCreate(domain, UriKind.Absolute, out var uri))
            domain = uri.Host.ToLowerInvariant();
        if (domain.Contains('/')) domain = domain[..domain.IndexOf('/')];
        return domain.StartsWith("www.") ? domain[4..] : domain;
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            var json = File.ReadAllText(_path);
            _rules = JsonSerializer.Deserialize<List<PrefRule>>(json) ?? new List<PrefRule>();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not read preferences: {ex.Message}");
            _rules = new List<PrefRule>();
        }
    }

    private void Save()
    {
        var json = JsonSerializer.Serialize(_rules, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_path, json);
    }
}
