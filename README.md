# Meta Search Spike — vertical slice

Spike question: can a Kagi-style results layer (multi-source fan-out, fusion, personal domain rules) be built and run locally in a weekend, with Serper and Perplexity as swappable sources?

## Verdict: VALIDATED (with one live-API caveat)

- The full pipeline runs end to end in .NET 10 with no NuGet packages beyond the SDK.
- Fan-out, URL dedupe, reciprocal-rank fusion, lexical scoring, recency and user boost/demote/pin/block rules were all exercised with real HTTP calls against the running server.
- Serper and Perplexity adapters are implemented against their documented endpoints, but **no successful live-API response was captured**: no usable key was available in this environment (the Perplexity key present at runtime returned HTTP 401). The demo fixtures prove the pipeline; the live adapters still need a valid key to confirm end to end.

## Architecture

```
Browser (wwwroot/index.html)
   |  GET /api/search?q=...        GET/POST/DELETE /api/preferences
   v
ASP.NET Core minimal API (Program.cs)
   |
   +-- ISearchProvider .......... SerperProvider  -> POST https://google.serper.dev/search
   |                               PerplexityProvider -> POST https://api.perplexity.ai/search
   |                               DemoProvider x2 (deterministic fixtures, clearly labelled)
   |
   +-- Ranker.Merge ............. normalise URL -> dedupe -> rank fusion
   |                               + lexical overlap + recency + per-user domain rule
   |
   +-- PreferencesStore ......... JSON file (PREF_STORE or bin/.../preferences.json)
```

Every response carries `mode` (`demo` or `live`), per-provider hit counts, latency and error text, plus a per-result score breakdown. Demo data is never presented as live.

## Run it

```bash
cd ~/Documents/My-All-Code/Github/meta-search-spike
DOTNET=/home/vignesh/.dotnet/dotnet

# Demo (no keys): both sources are labelled fixtures
env -u SERPER_API_KEY -u PERPLEXITY_API_KEY \
  ASPNETCORE_URLS=http://127.0.0.1:5081 $DOTNET bin/Release/net10.0/meta-search-spike.dll

# Live: add keys (Perplexity fast mode is the cheap default)
SERPER_API_KEY=... PERPLEXITY_API_KEY=... PERPLEXITY_SEARCH_TYPE=fast \
  ASPNETCORE_URLS=http://127.0.0.1:5080 $DOTNET bin/Release/net10.0/meta-search-spike.dll
```

Open `http://127.0.0.1:5081`. Rebuild with `$DOTNET build -c Release`.

## Verified behaviour (real output from the running server)

- `/api/health` in forced-demo mode: `{"ok":true,"mode":"demo","providers":["demo-serper","demo-perplexity"]}`
- 8 fixture rows from two sources collapsed to 5 unique URLs; overlapping pages record both source tags.
- Rank fusion moved `github.com` (rank 1 in one source, rank 3 in the other) to the top with score `1.100` = source `0.55` + text `0.30` + date `0.25` + preference `0`.
- `boost kagi.com weight=2` moved it from last to first (`preference` component `1.00`).
- `block github.com` removed it from results entirely; invalid domain input returned HTTP 400.
- Live attempt with the runtime-provided Perplexity key: adapter sent a real `POST /search`, got `401 Unauthorized`, surfaced the error in the provider timing and kept the other source usable.
- Build: `0 Warning(s), 0 Error(s)`.

## Perplexity vs Serper (research behind the adapter choice)

- Perplexity Search API: `POST /search`, ranked `results[]` with `title`, `url`, `snippet` (query-relevant extracted page text), optional `date`/`last_updated`. No model, no generated answer. `$5` per 1,000 requests, `$1` with `search_type: "fast"`; up to five queries in one request billed once; 50 query units/sec. Docs: https://docs.perplexity.ai/docs/search/quickstart and https://docs.perplexity.ai/docs/getting-started/pricing
- Serper: Google SERP as JSON (title/link/snippet), `$0.30–1.00` per 1,000, 2,500 free queries to start. Page text needs a second fetch. Docs: https://serper.dev/
- One third-party agent benchmark found Perplexity Search faster (0.70 s vs 1.53 s mean) and with better citation support (91% vs 54%), but Serper cheaper per request; cost per correct answer favoured Perplexity there because fewer retries were needed. Treat as directional, not definitive: https://amplifying.ai/research/state-of-web-search/compare/serper-vs-perplexity
- Generated answers with citations come from Perplexity's separate Agent API, not Search API. Sonar Chat Completions support ended 27 Sept 2026 — ignore older tutorials.
- Terms caveat: the Search Addendum says Perplexity may retain/use Search Data for its own product development, that the customer does not own Search API Output, and display is limited to your own application; it also allows termination of competitive apps. Fine for a personal/internal project, but get legal review before shipping a public search product on it: https://www.perplexity.ai/hub/legal/perplexity-api-terms-of-service-search

## Recommendation for the real build

Keep the provider interface; add Brave (independent index) and one semantic source (Exa/Tavily) for genuine source diversity. Move preferences to SQLite/Postgres and add household profiles with parental controls. Replace fixture tests with recorded real responses once keys are available. Ranking quality, not plumbing, is where the next months of work belong.
