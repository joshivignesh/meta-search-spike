namespace MetaSearch;

public sealed class SearchHit
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string Snippet { get; set; } = "";
    public string? Date { get; set; }
    public string Domain { get; set; } = "";
    public string Source { get; set; } = "";
    public List<string> SeenIn { get; set; } = new();
    public int SourceRank { get; set; }
    public double Score { get; set; }
    public ScoreParts Parts { get; set; } = new();
}

public sealed class ScoreParts
{
    public double Source { get; set; }
    public double Text { get; set; }
    public double Recency { get; set; }
    public double Preference { get; set; }
}

public sealed class ProviderTiming
{
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public long Ms { get; set; }
    public string Error { get; set; } = "";
}

public sealed class SearchResponse
{
    public string Query { get; set; } = "";
    public string Mode { get; set; } = "";
    public long ElapsedMs { get; set; }
    public List<SearchHit> Results { get; set; } = new();
    public List<ProviderTiming> Providers { get; set; } = new();
}

public sealed class PrefRule
{
    public string Domain { get; set; } = "";
    // boost | demote | pin | block
    public string Action { get; set; } = "boost";
    public double Weight { get; set; } = 1.0;
}
