using System.Net;
using System.Net.Http.Headers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace NarrativeWorkbench.Bethesda.Papyrus;

public enum PapyrusDocumentationMatchStatus
{
    LocalExact,
    ExternalDocumented,
    MissingDocumentation,
    AmbiguousDocumentation,
    SignatureMismatch,
    RuntimeSourceUnverified,
    Rejected,
    Failed,
}

public sealed record PapyrusDocumentationHarvestOptions(
    string InputLibraryPath,
    string OutputLibraryPath,
    string? CacheDirectory = null,
    bool Refresh = false,
    string UserAgent = "NarrativeWorkbench-PapyrusHarvester/1.0 (documentation acquisition)",
    Uri? ApiEndpoint = null,
    TimeSpan? RequestInterval = null,
    int MaximumRetries = 3);

public sealed record PapyrusDocumentationParameter(string Name, string Description);

public sealed record PapyrusDocumentationPage(
    string Title,
    string Owner,
    string Member,
    PapyrusKnowledgeSymbolKind Kind,
    string? Summary,
    string? Classification,
    string? Syntax,
    IReadOnlyList<PapyrusDocumentationParameter> Parameters,
    string? ReturnDescription,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Examples,
    IReadOnlyList<string> SeeAlsoTitles,
    IReadOnlyList<string> Categories,
    long? RevisionId,
    string Url,
    DateTimeOffset RetrievedAtUtc,
    string ContentSha256,
    PapyrusRuntimeSource RuntimeSource);

public sealed record PapyrusDocumentationSymbolResult(
    string Identity,
    string Owner,
    string Member,
    PapyrusKnowledgeSymbolKind Kind,
    PapyrusDocumentationMatchStatus Status,
    string? PageTitle,
    string? Reason,
    bool RetrievedFromCache,
    bool Redirected,
    string? RuntimeSourceLabel = null);

public sealed record PapyrusDocumentationHarvestReport(
    int LocalSymbolsExamined,
    int ExternalDocumentedSymbols,
    int MatchedSymbols,
    int CachedPages,
    int DownloadedPages,
    int MissingDocumentation,
    int AmbiguousMatches,
    int RedirectedPages,
    int SignatureMismatches,
    int RejectedWikiOnlyCandidates,
    int RequestFailures,
    int ThrottledRequests,
    int VanillaSymbols,
    int BethesdaShippedSymbols,
    int SkyrimScriptExtenderSymbols,
    int OtherScriptExtenderSymbols,
    int RuntimeSourceUnverifiedSymbols,
    int ScriptExtenderSymbolsWithoutVersion,
    IReadOnlyDictionary<string, int> DocumentationCoverageByOwner,
    IReadOnlyDictionary<string, int> DocumentationCoverageByKind,
    IReadOnlyList<PapyrusDocumentationSymbolResult> Symbols);

public sealed record PapyrusDocumentationHarvestResult(
    PapyrusKnowledgeLibrary Library,
    PapyrusDocumentationHarvestReport Report);

public sealed class PapyrusDocumentationHarvester
{
    public const string DocumentationPolicy = "ck-wiki-symbol-docs-v1";
    public const int DocumentationPolicyVersion = 1;
    public const string License = "Creative Commons Attribution-ShareAlike 4.0 International (CC BY-SA 4.0)";
    public const string LicenseUrl = "https://creativecommons.org/licenses/by-sa/4.0/";
    private static readonly Uri DefaultApi = new("https://ck.uesp.net/w/api.php");
    private static readonly Regex MemberTitle = new(
        "^(?<member>.+?)\\s+-\\s+(?<owner>[^/]+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly HttpClient _httpClient;
    private readonly PapyrusKnowledgeJsonWriter _writer = new();
    private readonly HtmlParser _htmlParser = new();
    private DateTimeOffset _lastRequestUtc = DateTimeOffset.MinValue;

    public PapyrusDocumentationHarvester(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient();
    }

    public async Task<PapyrusDocumentationHarvestResult> HarvestAsync(
        PapyrusDocumentationHarvestOptions options,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.UserAgent))
            throw new ArgumentException("A descriptive User-Agent is required.", nameof(options));

        var inputPath = Path.GetFullPath(options.InputLibraryPath);
        var outputPath = Path.GetFullPath(options.OutputLibraryPath);
        var sourceBytes = await File.ReadAllBytesAsync(inputPath, cancellationToken);
        var baseHash = Convert.ToHexString(SHA256.HashData(sourceBytes));
        var source = _writer.ReadLibrary(sourceBytes);
        var cache = Path.GetFullPath(options.CacheDirectory ?? DefaultCacheDirectory());
        Directory.CreateDirectory(cache);
        var state = new HarvestState();
        var endpoint = options.ApiEndpoint ?? DefaultApi;
        await ValidateSiteLicenseAsync(endpoint, cache, options, state, cancellationToken);
        var titles = await LoadCategoryTitlesAsync(endpoint, cache, options, state,
            cancellationToken);
        var entries = source.Entries.ToDictionary(value => value.Identity,
            StringComparer.OrdinalIgnoreCase);
        var localIndex = source.Entries.GroupBy(value => Key(value.Owner,
                value.CanonicalName, value.SymbolKind), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Key, value => value.ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var candidates = titles.Where(value => MemberTitle.IsMatch(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value,
                value => new HashSet<string>([value], StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
        var requestedTitles = source.Entries.Select(value =>
                $"{value.CanonicalName} - {value.Owner}")
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        await DiscoverSymbolTitlesAsync(endpoint, requestedTitles, candidates,
            cache, options, state, cancellationToken);
        var results = new List<PapyrusDocumentationSymbolResult>();
        var documentedLocal = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in candidates.OrderBy(value => value.Key,
                     StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var title = candidate.Key;
            progress?.Report($"Documentation: {title}");
            var fetched = await LoadPageAsync(endpoint, title, cache, options, state,
                cancellationToken);
            if (fetched.Page is null)
            {
                results.Add(new("", "", title, PapyrusKnowledgeSymbolKind.Function,
                    PapyrusDocumentationMatchStatus.Failed, title, fetched.Error,
                    fetched.FromCache, fetched.Redirected));
                continue;
            }

            var extracted = await ExtractAsync(fetched.Page.Value, fetched.RetrievedAtUtc,
                cancellationToken);
            if (extracted is null)
            {
                results.Add(new("", "", title, PapyrusKnowledgeSymbolKind.Function,
                    PapyrusDocumentationMatchStatus.Rejected, title,
                    "The page did not identify a Papyrus member declaration.",
                    fetched.FromCache, fetched.Redirected));
                continue;
            }
            var pageVariants = candidate.Value.Select(requested =>
            {
                var match = MemberTitle.Match(requested);
                var page = !match.Success ? extracted : extracted with
                {
                    Owner = match.Groups["owner"].Value.Trim(),
                    Member = match.Groups["member"].Value.Trim(),
                };
                return (Page: page, Redirected: !requested.Equals(title,
                    StringComparison.OrdinalIgnoreCase));
            }).Append((extracted, false)).DistinctBy(value =>
                    Key(value.Item1.Owner, value.Item1.Member, value.Item1.Kind),
                StringComparer.OrdinalIgnoreCase);
            foreach (var variant in pageVariants)
                ReconcilePage(variant.Item1, source, localIndex, entries, documentedLocal,
                    results, fetched with { Redirected = fetched.Redirected || variant.Item2 });
        }

        foreach (var entry in source.Entries.Where(value => !documentedLocal.Contains(value.Identity)))
            results.Add(new(entry.Identity, entry.Owner, entry.CanonicalName, entry.SymbolKind,
                PapyrusDocumentationMatchStatus.MissingDocumentation, null,
                "No validated CK Wiki Papyrus page matched the local declaration.", false, false,
                entry.RuntimeSource.DisplayLabel));

        var finalEntries = entries.Values.OrderBy(value => value.Identity,
            StringComparer.Ordinal).ToArray();
        var header = new PapyrusKnowledgeLibraryHeader(
            source.Header?.LibraryId ?? PapyrusFullKnowledgeBuilder.LibraryId,
            source.Header?.SelectionPolicyVersion ?? PapyrusFullKnowledgeBuilder.SelectionPolicyVersion,
            source.Header?.SourceCatalogSha256 ?? "UNKNOWN",
            finalEntries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Function),
            finalEntries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Event),
            finalEntries.Count(value => value.SymbolKind == PapyrusKnowledgeSymbolKind.Property),
            source.Entries.Count,
            finalEntries.Length - source.Entries.Count,
            DocumentationPolicyVersion,
            finalEntries.Count(value => value.Provenance.Any(IsWiki)),
            baseHash, License, LicenseUrl);
        var library = new PapyrusKnowledgeLibrary(3, source.GameProfile, finalEntries, header);
        var report = BuildReport(source, library, results, state);
        await _writer.WriteLibraryAtomicAsync(outputPath, library, cancellationToken);
        await WriteReportsAsync(outputPath, report, cancellationToken);
        return new(library, report);
    }

    private void ReconcilePage(
        PapyrusDocumentationPage page,
        PapyrusKnowledgeLibrary source,
        IReadOnlyDictionary<string, PapyrusKnowledgeEntry[]> localIndex,
        IDictionary<string, PapyrusKnowledgeEntry> entries,
        ISet<string> documentedLocal,
        ICollection<PapyrusDocumentationSymbolResult> results,
        PageFetch fetched)
    {
        var key = Key(page.Owner, page.Member, page.Kind);
        if (localIndex.TryGetValue(key, out var localCandidates))
        {
            var match = SelectLocalCandidate(localCandidates, page, out var reason);
            if (match is null)
            {
                var status = localCandidates.Length > 1
                    ? PapyrusDocumentationMatchStatus.AmbiguousDocumentation
                    : PapyrusDocumentationMatchStatus.SignatureMismatch;
                if (localCandidates.Length == 1)
                {
                    entries[localCandidates[0].Identity] = Enrich(
                        localCandidates[0], page, source);
                    documentedLocal.Add(localCandidates[0].Identity);
                }
                results.Add(new("", page.Owner, page.Member, page.Kind, status,
                    page.Title, reason, fetched.FromCache, fetched.Redirected,
                    localCandidates.Length == 1
                        ? entries[localCandidates[0].Identity].RuntimeSource.DisplayLabel
                        : page.RuntimeSource.DisplayLabel));
                return;
            }
            entries[match.Identity] = Enrich(match, page, source);
            documentedLocal.Add(match.Identity);
            results.Add(new(match.Identity, page.Owner, page.Member, page.Kind,
                PapyrusDocumentationMatchStatus.LocalExact, page.Title, reason,
                fetched.FromCache, fetched.Redirected,
                entries[match.Identity].RuntimeSource.DisplayLabel));
            return;
        }

        var external = BuildExternal(page, source);
        if (external is null)
        {
            results.Add(new("", page.Owner, page.Member, page.Kind,
                PapyrusDocumentationMatchStatus.Rejected, page.Title,
                "Wiki-only symbol did not contain a strict parseable declaration.",
                fetched.FromCache, fetched.Redirected, page.RuntimeSource.DisplayLabel));
            return;
        }
        if (entries.ContainsKey(external.Identity)) return;
        entries.Add(external.Identity, external);
        results.Add(new(external.Identity, page.Owner, page.Member, page.Kind,
            page.RuntimeSource.Kind == PapyrusRuntimeSourceKind.UnknownOrUnverified
                ? PapyrusDocumentationMatchStatus.RuntimeSourceUnverified
                : PapyrusDocumentationMatchStatus.ExternalDocumented,
            page.Title, null, fetched.FromCache, fetched.Redirected,
            page.RuntimeSource.DisplayLabel));
    }

    public static string DefaultCacheDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Narrative Workbench", "PapyrusDocumentationCache", "ck-uesp");

    private async Task ValidateSiteLicenseAsync(
        Uri endpoint, string cache, PapyrusDocumentationHarvestOptions options,
        HarvestState state, CancellationToken cancellationToken)
    {
        var fetched = await GetJsonAsync(endpoint, new Dictionary<string, string>
        {
            ["action"] = "query", ["format"] = "json", ["formatversion"] = "2",
            ["meta"] = "siteinfo", ["siprop"] = "general|rightsinfo", ["maxlag"] = "5",
        }, cache, options, state, cancellationToken);
        using var document = JsonDocument.Parse(fetched.Content);
        var rights = document.RootElement.GetProperty("query").GetProperty("rightsinfo");
        var text = rights.TryGetProperty("text", out var rightText)
            ? rightText.GetString() ?? "" : "";
        var url = rights.TryGetProperty("url", out var rightUrl)
            ? rightUrl.GetString() ?? "" : "";
        if (!text.Contains("Creative Commons Attribution Share Alike",
                StringComparison.OrdinalIgnoreCase)
            && !url.Contains("creativecommons.org/licenses/by-sa/4.0",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(
                "CK Wiki did not report the expected CC BY-SA 4.0 documentation license.");
    }

    private async Task<IReadOnlyList<string>> LoadCategoryTitlesAsync(
        Uri endpoint, string cache, PapyrusDocumentationHarvestOptions options,
        HarvestState state, CancellationToken cancellationToken)
    {
        var titles = new List<string>();
        string? continuation = null;
        do
        {
            var parameters = new Dictionary<string, string>
            {
                ["action"] = "query", ["format"] = "json", ["formatversion"] = "2",
                ["list"] = "categorymembers", ["cmtitle"] = "Category:Papyrus",
                ["cmlimit"] = "max", ["cmtype"] = "page", ["maxlag"] = "5",
            };
            if (continuation is not null) parameters["cmcontinue"] = continuation;
            var fetched = await GetJsonAsync(endpoint, parameters, cache, options, state,
                cancellationToken);
            using var document = JsonDocument.Parse(fetched.Content);
            foreach (var member in document.RootElement.GetProperty("query")
                         .GetProperty("categorymembers").EnumerateArray())
                titles.Add(member.GetProperty("title").GetString()!);
            continuation = document.RootElement.TryGetProperty("continue", out var next)
                && next.TryGetProperty("cmcontinue", out var token)
                    ? token.GetString() : null;
        } while (continuation is not null);
        return titles;
    }

    private async Task DiscoverSymbolTitlesAsync(
        Uri endpoint,
        IReadOnlyList<string> requestedTitles,
        IDictionary<string, HashSet<string>> candidates,
        string cache,
        PapyrusDocumentationHarvestOptions options,
        HarvestState state,
        CancellationToken cancellationToken)
    {
        const int batchSize = 50;
        for (var offset = 0; offset < requestedTitles.Count; offset += batchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = requestedTitles.Skip(offset).Take(batchSize).ToArray();
            var fetched = await GetJsonAsync(endpoint, new Dictionary<string, string>
            {
                ["action"] = "query", ["format"] = "json", ["formatversion"] = "2",
                ["titles"] = string.Join('|', batch), ["redirects"] = "1", ["maxlag"] = "5",
            }, cache, options, state, cancellationToken);
            using var document = JsonDocument.Parse(fetched.Content);
            var query = document.RootElement.GetProperty("query");
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (query.TryGetProperty("normalized", out var normalized))
                foreach (var value in normalized.EnumerateArray())
                    aliases[value.GetProperty("from").GetString()!] = value.GetProperty("to").GetString()!;
            if (query.TryGetProperty("redirects", out var redirects))
                foreach (var value in redirects.EnumerateArray())
                    aliases[value.GetProperty("from").GetString()!] = value.GetProperty("to").GetString()!;
            var existing = query.GetProperty("pages").EnumerateArray()
                .Where(value => !value.TryGetProperty("missing", out _))
                .Select(value => value.GetProperty("title").GetString()!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var requested in batch)
            {
                var canonical = requested;
                var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while (aliases.TryGetValue(canonical, out var target) && visited.Add(canonical))
                    canonical = target;
                if (!existing.Contains(canonical)) continue;
                if (!candidates.TryGetValue(canonical, out var requests))
                    candidates[canonical] = requests = new(StringComparer.OrdinalIgnoreCase);
                requests.Add(requested);
            }
        }
    }

    private async Task<PageFetch> LoadPageAsync(
        Uri endpoint, string title, string cache, PapyrusDocumentationHarvestOptions options,
        HarvestState state, CancellationToken cancellationToken)
    {
        try
        {
            var fetched = await GetJsonAsync(endpoint, new Dictionary<string, string>
            {
                ["action"] = "parse", ["format"] = "json", ["formatversion"] = "2",
                ["page"] = title, ["prop"] = "text|categories|links|revid|displaytitle",
                ["redirects"] = "1", ["maxlag"] = "5",
            }, cache, options, state, cancellationToken);
            if (fetched.FromCache) state.CachedPages++;
            else state.DownloadedPages++;
            using var document = JsonDocument.Parse(fetched.Content);
            if (document.RootElement.TryGetProperty("error", out var error))
                return new(null, fetched.FromCache, false, fetched.RetrievedAtUtc,
                    error.GetProperty("info").GetString());
            var parse = document.RootElement.GetProperty("parse").Clone();
            var canonical = parse.GetProperty("title").GetString();
            return new(parse, fetched.FromCache,
                canonical is not null && !canonical.Equals(title, StringComparison.OrdinalIgnoreCase),
                fetched.RetrievedAtUtc, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            state.Failures++;
            return new(null, false, false, DateTimeOffset.UtcNow, exception.Message);
        }
    }

    private async Task<CachedResponse> GetJsonAsync(
        Uri endpoint, IReadOnlyDictionary<string, string> parameters,
        string cache, PapyrusDocumentationHarvestOptions options, HarvestState state,
        CancellationToken cancellationToken)
    {
        var query = string.Join('&', parameters.OrderBy(value => value.Key,
            StringComparer.Ordinal).Select(value => $"{Uri.EscapeDataString(value.Key)}={Uri.EscapeDataString(value.Value)}"));
        var uri = new UriBuilder(endpoint) { Query = query }.Uri;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
        var bodyPath = Path.Combine(cache, key + ".json");
        var metaPath = Path.Combine(cache, key + ".meta.json");
        if (!options.Refresh && File.Exists(bodyPath) && File.Exists(metaPath))
        {
            var meta = JsonSerializer.Deserialize<CacheMetadata>(
                await File.ReadAllBytesAsync(metaPath, cancellationToken), JsonOptions())!;
            state.Cached++;
            return new(await File.ReadAllTextAsync(bodyPath, cancellationToken), true,
                meta.RetrievedAtUtc);
        }

        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var interval = options.RequestInterval ?? TimeSpan.FromSeconds(1);
            var remaining = interval - (DateTimeOffset.UtcNow - _lastRequestUtc);
            if (remaining > TimeSpan.Zero) await Task.Delay(remaining, cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd(options.UserAgent);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(request,
                    HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (HttpRequestException) when (attempt < options.MaximumRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt + 2), cancellationToken);
                continue;
            }
            using (response)
            {
            _lastRequestUtc = DateTimeOffset.UtcNow;
            if ((int)response.StatusCode == 429
                || response.StatusCode is HttpStatusCode.InternalServerError
                    or HttpStatusCode.BadGateway
                    or HttpStatusCode.ServiceUnavailable
                    or HttpStatusCode.GatewayTimeout)
            {
                state.Throttled++;
                if (attempt >= options.MaximumRetries)
                {
                    state.Failures++;
                    throw new HttpRequestException($"CK Wiki request throttled after {attempt + 1} attempts.");
                }
                var retry = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(attempt + 2);
                await Task.Delay(retry, cancellationToken);
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                state.Failures++;
                throw new HttpRequestException(
                    $"CK Wiki returned {(int)response.StatusCode} {response.ReasonPhrase} for '{uri}'.");
            }
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            try
            {
                using var payload = JsonDocument.Parse(content);
                if (payload.RootElement.TryGetProperty("error", out var apiError))
                {
                    var code = apiError.TryGetProperty("code", out var codeValue)
                        ? codeValue.GetString() ?? "unknown" : "unknown";
                    var information = apiError.TryGetProperty("info", out var infoValue)
                        ? infoValue.GetString() ?? "MediaWiki API error." : "MediaWiki API error.";
                    if (code.Equals("maxlag", StringComparison.OrdinalIgnoreCase)
                        && attempt < options.MaximumRetries)
                    {
                        state.Throttled++;
                        await Task.Delay(TimeSpan.FromSeconds(attempt + 2), cancellationToken);
                        continue;
                    }
                    state.Failures++;
                    throw new HttpRequestException(
                        $"CK Wiki API returned '{code}': {information}");
                }
            }
            catch (JsonException exception)
            {
                state.Failures++;
                throw new HttpRequestException(
                    "CK Wiki response was not valid MediaWiki JSON; access may be blocked.", exception);
            }
            var retrieved = DateTimeOffset.UtcNow;
            await WriteAtomicAsync(bodyPath, Encoding.UTF8.GetBytes(content), cancellationToken);
            await WriteAtomicAsync(metaPath, JsonSerializer.SerializeToUtf8Bytes(
                new CacheMetadata(uri.AbsoluteUri, retrieved,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))),
                JsonOptions()), cancellationToken);
            state.Downloaded++;
            return new(content, false, retrieved);
            }
        }
    }

    private async Task<PapyrusDocumentationPage?> ExtractAsync(
        JsonElement parse, DateTimeOffset retrievedAtUtc, CancellationToken cancellationToken)
    {
        var title = parse.GetProperty("title").GetString()!;
        var titleMatch = MemberTitle.Match(title);
        if (!titleMatch.Success) return null;
        var html = parse.GetProperty("text").GetString() ?? "";
        var document = await _htmlParser.ParseDocumentAsync(html, cancellationToken);
        var text = Clean(document.Body?.TextContent);
        var syntax = SectionText(document, "syntax");
        var kind = DetectKind(syntax, text);
        if (kind is null) return null;
        var owner = titleMatch.Groups["owner"].Value.Trim();
        var member = titleMatch.Groups["member"].Value.Trim();
        var categories = parse.TryGetProperty("categories", out var categoryValues)
            ? categoryValues.EnumerateArray().Select(value => value.GetProperty("category").GetString()!)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray()
            : [];
        var runtime = ClassifyRuntime(text, categories);
        var url = "https://ck.uesp.net/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_'));
        long? revision = parse.TryGetProperty("revid", out var revid)
            ? revid.GetInt64() : null;
        return new(title, owner, member, kind.Value, LeadSummary(document),
            SectionText(document, "type", "function type"), syntax,
            ExtractParameters(document), SectionText(document, "return value", "returns"),
            SectionItems(document, "notes", "caveats"),
            SectionItems(document, "examples", "example"),
            ExtractSeeAlso(document), categories, revision, url, retrievedAtUtc,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(html))), runtime);
    }

    private static PapyrusKnowledgeSymbolKind? DetectKind(string? syntax, string text)
    {
        var evidence = (syntax ?? "") + " " + text[..Math.Min(text.Length, 1000)];
        if (Regex.IsMatch(evidence, "\\bEvent\\s+\\w+\\s*\\(", RegexOptions.IgnoreCase))
            return PapyrusKnowledgeSymbolKind.Event;
        if (Regex.IsMatch(evidence, "\\bProperty\\s+\\w+", RegexOptions.IgnoreCase))
            return PapyrusKnowledgeSymbolKind.Property;
        if (Regex.IsMatch(evidence, "\\bFunction\\s+\\w+\\s*\\(", RegexOptions.IgnoreCase))
            return PapyrusKnowledgeSymbolKind.Function;
        return null;
    }

    private static PapyrusRuntimeSource ClassifyRuntime(string text,
        IReadOnlyList<string> categories)
    {
        var evidence = new List<string>();
        foreach (var marker in new[] { "SKSE Member of", "SKSE Function", "requires SKSE",
                     "Skyrim Script Extender", "SKSE" })
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase)) evidence.Add(marker);
        evidence.AddRange(categories.Where(value => value.Contains("SKSE",
            StringComparison.OrdinalIgnoreCase) || value.Contains("Script Extender",
            StringComparison.OrdinalIgnoreCase)).Select(value => "Category:" + value));
        if (evidence.Count > 0)
        {
            var version = Regex.Match(text, "(?:SKSE|Skyrim Script Extender)[^\\r\\n]{0,80}?(?<version>\\d+(?:\\.\\d+)+)",
                RegexOptions.IgnoreCase).Groups["version"].Value;
            return new(PapyrusRuntimeSourceKind.SkyrimScriptExtender,
                "Skyrim Script Extender (SKSE)", "SKSE",
                string.IsNullOrWhiteSpace(version) ? null : version,
                evidence.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value,
                    StringComparer.OrdinalIgnoreCase).ToArray());
        }
        var extender = Regex.Match(text,
            "(?<name>[A-Za-z0-9 ._-]+ Script Extender)", RegexOptions.IgnoreCase);
        if (extender.Success)
        {
            var name = extender.Groups["name"].Value.Trim();
            return new(PapyrusRuntimeSourceKind.OtherScriptExtender,
                $"Other Script Extender: {name}", name, null, [extender.Value]);
        }
        return PapyrusRuntimeSource.Unknown;
    }

    private PapyrusKnowledgeEntry? BuildExternal(
        PapyrusDocumentationPage page, PapyrusKnowledgeLibrary library)
    {
        if (string.IsNullOrWhiteSpace(page.Syntax)) return null;
        var declaration = ParseDeclaration(page);
        if (declaration is null) return null;
        var identity = page.Kind == PapyrusKnowledgeSymbolKind.Property
            ? PapyrusKnowledgeIdentity.Property(library.GameProfile, page.Owner, page.Member)
            : PapyrusKnowledgeIdentity.Callable(library.GameProfile, page.Owner, page.Member,
                declaration.Parameters.Select(value => new PapyrusCatalogParameter(
                    value.Name, value.Type, value.DefaultValue)));
        var provenance = WikiProvenance(page);
        return new(identity, library.GameProfile, page.Kind, page.Member, page.Owner,
            [page.Member], PapyrusKnowledgeOrigin.ExternalLibrary, declaration,
            UnknownFacts("controlFlow", "latentStatus", "menuTimeBehavior", "scheduling",
                "timeDomain", "timingPrecision"),
            UnknownFacts("domains", "narrativeRoles", "operation", "persistentStateImpact",
                "queryOrMutation", "sideEffects"),
            declaration.Parameters.Select(parameter => Parameter(page, parameter, provenance.Id)).ToArray(),
            [Fact("returnMeaning", page.ReturnDescription, provenance.Id)],
            SeeAlsoRelationships(page, library, provenance.Id),
            Documentation(page, provenance.Id), [provenance], [], page.RuntimeSource);
    }

    private PapyrusKnowledgeEntry Enrich(PapyrusKnowledgeEntry entry,
        PapyrusDocumentationPage page, PapyrusKnowledgeLibrary library)
    {
        var provenance = WikiProvenance(page);
        var runtime = page.RuntimeSource.Kind is PapyrusRuntimeSourceKind.SkyrimScriptExtender
                or PapyrusRuntimeSourceKind.OtherScriptExtender
            ? page.RuntimeSource : entry.RuntimeSource;
        var incomingDocumentation = Documentation(page, provenance.Id).ToList();
        var documentedDeclaration = ParseDeclaration(page);
        if (documentedDeclaration is not null
            && SignatureMatches(entry.Declaration, documentedDeclaration))
            incomingDocumentation.Add(new("declarationCorroboration",
                ["CK Wiki syntax matches the authoritative local parameter signature."],
                PapyrusKnowledgeEvidenceState.Documented, [provenance.Id]));
        var documentation = MergeFacts(entry.Documentation, incomingDocumentation);
        var returnSemantics = MergeFacts(entry.ReturnSemantics,
            [Fact("returnMeaning", page.ReturnDescription, provenance.Id)]);
        var parameters = entry.ParameterSemantics.Select(value =>
        {
            var documented = page.Parameters.FirstOrDefault(candidate =>
                candidate.Name.Equals(value.ParameterName, StringComparison.OrdinalIgnoreCase));
            return documented is null ? value : new PapyrusKnowledgeParameterSemantics(
                value.ParameterName,
                Prefer(value.Meaning, Fact("parameterMeaning", documented.Description, provenance.Id)),
                value.ValueDomain, value.Constraints, value.Units, value.Polymorphism,
                value.Caveats);
        }).ToArray();
        var unresolved = entry.UnresolvedFields.Where(value =>
            !documentation.Any(fact => fact.Field == value.Field
                && fact.Evidence != PapyrusKnowledgeEvidenceState.Unknown)
            && !returnSemantics.Any(fact => fact.Field == value.Field
                && fact.Evidence != PapyrusKnowledgeEvidenceState.Unknown)
            && !(value.Field == "parameterMeaning" && page.Parameters.Count > 0)).ToArray();
        return new(entry.Identity, entry.GameProfile, entry.SymbolKind,
            entry.CanonicalName, entry.Owner, entry.SourceSpellings, entry.Origin,
            entry.Declaration, entry.Execution, entry.Semantics, parameters,
            returnSemantics,
            entry.Relationships.Concat(SeeAlsoRelationships(page, library, provenance.Id)).ToArray(),
            documentation,
            entry.Provenance.Append(provenance).ToArray(), unresolved, runtime);
    }

    private PapyrusKnowledgeEntry? SelectLocalCandidate(
        IReadOnlyList<PapyrusKnowledgeEntry> candidates,
        PapyrusDocumentationPage page, out string? reason)
    {
        reason = null;
        var documented = ParseDeclaration(page);
        if (documented is null)
        {
            if (candidates.Count == 1)
            {
                reason = "Documentation contained no parseable signature; attached by exact owner/member/kind identity.";
                return candidates[0];
            }
            reason = "Overloaded local symbol requires a parseable documented signature.";
            return null;
        }
        var matching = candidates.Where(candidate => SignatureMatches(
            candidate.Declaration, documented)).ToArray();
        if (matching.Length == 1) return matching[0];
        reason = matching.Length == 0
            ? "Documented signature does not match the authoritative local declaration."
            : "Documented signature matches more than one local overload.";
        return null;
    }

    private PapyrusKnowledgeDeclaration? ParseDeclaration(PapyrusDocumentationPage page)
    {
        if (string.IsNullOrWhiteSpace(page.Syntax)) return null;
        var source = $"Scriptname DocumentationProbe\n{page.Syntax}\n";
        var result = new PapyrusParser().Parse(source);
        var kind = page.Kind switch
        {
            PapyrusKnowledgeSymbolKind.Function => PapyrusSyntaxKind.Function,
            PapyrusKnowledgeSymbolKind.Event => PapyrusSyntaxKind.Event,
            _ => PapyrusSyntaxKind.Property,
        };
        var node = result.Tree.Root.DescendantsAndSelf().FirstOrDefault(value =>
            value.Kind == kind && value.Name?.Equals(page.Member,
                StringComparison.OrdinalIgnoreCase) == true);
        if (node is null) return null;
        var parameters = node.Children.Where(value => value.Kind == PapyrusSyntaxKind.Parameter)
            .Select(value => new PapyrusKnowledgeParameterDeclaration(
                value.Name ?? "parameter", value.Value ?? "var", null)).ToArray();
        var returnType = page.Kind == PapyrusKnowledgeSymbolKind.Property
            ? node.Value : node.Value;
        return new(page.Syntax.Trim(), returnType, parameters,
            node.Modifiers.Contains("native", StringComparer.OrdinalIgnoreCase),
            node.Modifiers.Contains("global", StringComparer.OrdinalIgnoreCase),
            null, "wiki:" + page.ContentSha256,
            PapyrusKnowledgeEvidenceState.Documented);
    }

    private static bool SignatureMatches(PapyrusKnowledgeDeclaration local,
        PapyrusKnowledgeDeclaration documented) =>
        local.Parameters.Count == documented.Parameters.Count
        && local.Parameters.Zip(documented.Parameters).All(pair =>
            pair.First.Type.Equals(pair.Second.Type, StringComparison.OrdinalIgnoreCase));

    private static PapyrusKnowledgeProvenance WikiProvenance(PapyrusDocumentationPage page) =>
        new("ckwiki:" + page.ContentSha256, PapyrusKnowledgeSourceClass.CreationKitWiki,
            page.Url, "CK Wiki documentation material.", page.Title, page.Url,
            page.RevisionId, page.RetrievedAtUtc, page.ContentSha256, License, LicenseUrl);

    private static IReadOnlyList<PapyrusKnowledgeFact> Documentation(
        PapyrusDocumentationPage page, string provenance) =>
    [
        Fact("description", page.Summary, provenance),
        Fact("classification", page.Classification, provenance),
        Fact("documentedSyntax", page.Syntax, provenance),
        new("caveats", page.Notes, page.Notes.Count > 0
            ? PapyrusKnowledgeEvidenceState.Documented : PapyrusKnowledgeEvidenceState.Unknown,
            page.Notes.Count > 0 ? [provenance] : []),
        new("examples", page.Examples, page.Examples.Count > 0
            ? PapyrusKnowledgeEvidenceState.Documented : PapyrusKnowledgeEvidenceState.Unknown,
            page.Examples.Count > 0 ? [provenance] : []),
        new("seeAlso", page.SeeAlsoTitles, page.SeeAlsoTitles.Count > 0
            ? PapyrusKnowledgeEvidenceState.Documented : PapyrusKnowledgeEvidenceState.Unknown,
            page.SeeAlsoTitles.Count > 0 ? [provenance] : []),
    ];

    private static PapyrusKnowledgeParameterSemantics Parameter(
        PapyrusDocumentationPage page, PapyrusKnowledgeParameterDeclaration declaration,
        string provenance)
    {
        var documentation = page.Parameters.FirstOrDefault(value =>
            value.Name.Equals(declaration.Name, StringComparison.OrdinalIgnoreCase));
        return new(declaration.Name,
            Fact("parameterMeaning", documentation?.Description, provenance),
            Unknown("valueDomain"), Unknown("constraints"), Unknown("units"),
            Unknown("polymorphism"), Unknown("parameterCaveats"));
    }

    private static IReadOnlyList<PapyrusKnowledgeRelationship> SeeAlsoRelationships(
        PapyrusDocumentationPage page, PapyrusKnowledgeLibrary library, string provenance)
    {
        var relationships = new List<PapyrusKnowledgeRelationship>();
        foreach (var title in page.SeeAlsoTitles)
        {
            var match = MemberTitle.Match(title);
            if (!match.Success) continue;
            var owner = match.Groups["owner"].Value.Trim();
            var member = match.Groups["member"].Value.Trim();
            var candidates = library.Entries.Where(value =>
                value.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase)
                && value.CanonicalName.Equals(member, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (candidates.Length != 1) continue;
            relationships.Add(new(PapyrusKnowledgeRelationshipKind.SeeAlso,
                candidates[0].Identity, PapyrusKnowledgeEvidenceState.Documented,
                [provenance], $"CK Wiki See Also: {title}"));
        }
        return relationships;
    }

    private static PapyrusKnowledgeFact Fact(string field, string? value, string provenance) =>
        string.IsNullOrWhiteSpace(value) ? Unknown(field)
            : new(field, [value], PapyrusKnowledgeEvidenceState.Documented, [provenance]);

    private static PapyrusKnowledgeFact Unknown(string field) =>
        new(field, [], PapyrusKnowledgeEvidenceState.Unknown);

    private static PapyrusKnowledgeFact[] UnknownFacts(params string[] fields) =>
        fields.Select(Unknown).ToArray();

    private static IReadOnlyList<PapyrusKnowledgeFact> MergeFacts(
        IReadOnlyList<PapyrusKnowledgeFact> existing,
        IReadOnlyList<PapyrusKnowledgeFact> incoming) => existing.Concat(incoming)
        .GroupBy(value => value.Field, StringComparer.Ordinal)
        .Select(group => group.OrderByDescending(value => Strength(value.Evidence)).First())
        .OrderBy(value => value.Field, StringComparer.Ordinal).ToArray();

    private static PapyrusKnowledgeFact Prefer(PapyrusKnowledgeFact current,
        PapyrusKnowledgeFact incoming) => Strength(incoming.Evidence) > Strength(current.Evidence)
        ? incoming : current;

    private static int Strength(PapyrusKnowledgeEvidenceState value) => value switch
    {
        PapyrusKnowledgeEvidenceState.Conflict => 6,
        PapyrusKnowledgeEvidenceState.Exact => 5,
        PapyrusKnowledgeEvidenceState.Curated => 4,
        PapyrusKnowledgeEvidenceState.Documented => 3,
        PapyrusKnowledgeEvidenceState.Observed => 2,
        PapyrusKnowledgeEvidenceState.Derived => 1,
        _ => 0,
    };

    private static string? LeadSummary(IDocument document)
    {
        if (document.Body is null) return null;
        foreach (var element in document.Body.Children)
        {
            if (element.TagName.StartsWith("H", StringComparison.OrdinalIgnoreCase)) break;
            if (element.TagName.Equals("P", StringComparison.OrdinalIgnoreCase))
            {
                var text = Clean(element.TextContent);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
        }
        return null;
    }

    private static string? SectionText(IDocument document, params string[] names)
    {
        var heading = FindHeading(document, names);
        if (heading is null) return null;
        var values = FollowingSection(heading).Select(value => Clean(value.TextContent))
            .Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        return values.Length == 0 ? null : string.Join("\n", values);
    }

    private static IReadOnlyList<string> SectionItems(IDocument document, params string[] names)
    {
        var heading = FindHeading(document, names);
        if (heading is null) return [];
        var section = FollowingSection(heading).ToArray();
        var list = section.SelectMany(value => value.QuerySelectorAll("li"))
            .Select(value => Clean(value.TextContent)).Where(value => value.Length > 0).ToArray();
        return (list.Length > 0 ? list : section.Select(value => Clean(value.TextContent))
            .Where(value => value.Length > 0)).Distinct(StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<PapyrusDocumentationParameter> ExtractParameters(
        IDocument document)
    {
        var values = SectionItems(document, "parameters", "parameter");
        return values.Select(value => Regex.Match(value,
                "^[-*]?\\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)\\s*(?:-|:|–)\\s*(?<text>.+)$"))
            .Where(value => value.Success)
            .Select(value => new PapyrusDocumentationParameter(
                value.Groups["name"].Value, Clean(value.Groups["text"].Value)))
            .ToArray();
    }

    private static IReadOnlyList<string> ExtractSeeAlso(IDocument document)
    {
        var heading = FindHeading(document, "see also", "related functions");
        if (heading is null) return [];
        return FollowingSection(heading).SelectMany(value => value.QuerySelectorAll("a"))
            .Select(value => value.GetAttribute("title") ?? Clean(value.TextContent))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static IElement? FindHeading(IDocument document, params string[] names) =>
        document.QuerySelectorAll("h1,h2,h3,h4,h5,h6").FirstOrDefault(value =>
            names.Any(name => Clean(value.TextContent).TrimEnd('[').StartsWith(name,
                StringComparison.OrdinalIgnoreCase)));

    private static IEnumerable<IElement> FollowingSection(IElement heading)
    {
        var level = int.Parse(heading.TagName[1..]);
        for (var element = heading.NextElementSibling; element is not null;
             element = element.NextElementSibling)
        {
            if (element.TagName.Length == 2 && element.TagName[0] == 'H'
                && int.TryParse(element.TagName[1..], out var other) && other <= level)
                yield break;
            yield return element;
        }
    }

    private static string Clean(string? value) => Regex.Replace(value ?? "", "\\s+", " ").Trim();
    private static string Key(string owner, string member, PapyrusKnowledgeSymbolKind kind) =>
        $"{owner.Trim()}|{member.Trim()}|{kind}";
    private static bool IsWiki(PapyrusKnowledgeProvenance value) =>
        value.SourceClass == PapyrusKnowledgeSourceClass.CreationKitWiki;

    private static PapyrusDocumentationHarvestReport BuildReport(
        PapyrusKnowledgeLibrary source, PapyrusKnowledgeLibrary output,
        IReadOnlyList<PapyrusDocumentationSymbolResult> results, HarvestState state)
    {
        var runtime = output.Entries.Select(value => value.RuntimeSource).ToArray();
        return new(source.Entries.Count,
            output.Entries.Count - source.Entries.Count,
            results.Count(value => value.Status is PapyrusDocumentationMatchStatus.LocalExact
                or PapyrusDocumentationMatchStatus.ExternalDocumented
                or PapyrusDocumentationMatchStatus.RuntimeSourceUnverified),
            state.CachedPages, state.DownloadedPages,
            results.Count(value => value.Status == PapyrusDocumentationMatchStatus.MissingDocumentation),
            results.Count(value => value.Status == PapyrusDocumentationMatchStatus.AmbiguousDocumentation),
            results.Count(value => value.Redirected),
            results.Count(value => value.Status == PapyrusDocumentationMatchStatus.SignatureMismatch),
            results.Count(value => value.Status == PapyrusDocumentationMatchStatus.Rejected),
            state.Failures, state.Throttled,
            runtime.Count(value => value.Kind == PapyrusRuntimeSourceKind.VanillaSkyrim),
            runtime.Count(value => value.Kind == PapyrusRuntimeSourceKind.BethesdaShippedScript),
            runtime.Count(value => value.Kind == PapyrusRuntimeSourceKind.SkyrimScriptExtender),
            runtime.Count(value => value.Kind == PapyrusRuntimeSourceKind.OtherScriptExtender),
            runtime.Count(value => value.Kind == PapyrusRuntimeSourceKind.UnknownOrUnverified),
            runtime.Count(value => value.Kind is PapyrusRuntimeSourceKind.SkyrimScriptExtender
                    or PapyrusRuntimeSourceKind.OtherScriptExtender
                && string.IsNullOrWhiteSpace(value.VersionRequirement)),
            output.Entries.Where(value => value.Provenance.Any(IsWiki))
                .GroupBy(value => value.Owner, StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(value => value.Key, value => value.Count(),
                    StringComparer.OrdinalIgnoreCase),
            output.Entries.Where(value => value.Provenance.Any(IsWiki))
                .GroupBy(value => value.SymbolKind.ToString())
                .OrderBy(value => value.Key, StringComparer.Ordinal)
                .ToDictionary(value => value.Key, value => value.Count()),
            results.OrderBy(value => value.Identity, StringComparer.Ordinal)
                .ThenBy(value => value.PageTitle, StringComparer.Ordinal).ToArray());
    }

    private static async Task WriteReportsAsync(string outputPath,
        PapyrusDocumentationHarvestReport report, CancellationToken cancellationToken)
    {
        var stem = outputPath.EndsWith(".json.gz", StringComparison.OrdinalIgnoreCase)
            ? outputPath[..^8] : Path.ChangeExtension(outputPath, null);
        var json = stem + ".documentation-report.json.gz";
        var markdown = stem + ".documentation-report.md";
        var unmatched = stem + ".documentation-report.unmatched.json.gz";
        await WriteAtomicAsync(json, Compress(JsonSerializer.SerializeToUtf8Bytes(
            report, JsonOptions())), cancellationToken);
        await WriteAtomicAsync(unmatched, Compress(JsonSerializer.SerializeToUtf8Bytes(
            report.Symbols.Where(value => value.Status == PapyrusDocumentationMatchStatus.MissingDocumentation),
            JsonOptions())), cancellationToken);
        var text = new StringBuilder("# Papyrus Documentation Harvest\n\n")
            .AppendLine($"Local symbols examined: {report.LocalSymbolsExamined}")
            .AppendLine($"External documented symbols: {report.ExternalDocumentedSymbols}")
            .AppendLine($"Matched symbols: {report.MatchedSymbols}")
            .AppendLine($"Cached pages: {report.CachedPages}")
            .AppendLine($"Downloaded pages: {report.DownloadedPages}")
            .AppendLine($"Missing documentation: {report.MissingDocumentation}")
            .AppendLine($"Ambiguous matches: {report.AmbiguousMatches}")
            .AppendLine($"Redirected pages: {report.RedirectedPages}")
            .AppendLine($"Signature mismatches: {report.SignatureMismatches}")
            .AppendLine($"Rejected wiki-only candidates: {report.RejectedWikiOnlyCandidates}")
            .AppendLine($"Request failures: {report.RequestFailures}")
            .AppendLine($"Throttled requests: {report.ThrottledRequests}")
            .AppendLine($"Vanilla Skyrim: {report.VanillaSymbols}")
            .AppendLine($"Bethesda-shipped script: {report.BethesdaShippedSymbols}")
            .AppendLine($"Skyrim Script Extender (SKSE): {report.SkyrimScriptExtenderSymbols}")
            .AppendLine($"Other Script Extender: {report.OtherScriptExtenderSymbols}")
            .AppendLine($"Runtime source unverified: {report.RuntimeSourceUnverifiedSymbols}")
            .AppendLine($"Script Extender entries without documented version: {report.ScriptExtenderSymbolsWithoutVersion}")
            .AppendLine("\n## Documentation coverage by kind\n");
        foreach (var value in report.DocumentationCoverageByKind)
            text.AppendLine($"- {value.Key}: {value.Value}");
        text.AppendLine("\n## Documentation coverage by owner\n");
        foreach (var value in report.DocumentationCoverageByOwner)
            text.AppendLine($"- {value.Key}: {value.Value}");
        text.AppendLine("\nCK Wiki documentation is attributed under CC BY-SA 4.0.");
        await WriteAtomicAsync(markdown, Encoding.UTF8.GetBytes(text.ToString()), cancellationToken);
    }

    private static byte[] Compress(byte[] content)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            gzip.Write(content);
        return output.ToArray();
    }

    private static JsonSerializerOptions JsonOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    private static async Task WriteAtomicAsync(string path, byte[] bytes,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, cancellationToken);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private sealed record CachedResponse(string Content, bool FromCache,
        DateTimeOffset RetrievedAtUtc);
    private sealed record CacheMetadata(string RequestUri, DateTimeOffset RetrievedAtUtc,
        string ContentSha256);
    private sealed record PageFetch(JsonElement? Page, bool FromCache, bool Redirected,
        DateTimeOffset RetrievedAtUtc, string? Error);
    private sealed class HarvestState
    {
        public int Cached;
        public int Downloaded;
        public int CachedPages;
        public int DownloadedPages;
        public int Failures;
        public int Throttled;
    }
}
