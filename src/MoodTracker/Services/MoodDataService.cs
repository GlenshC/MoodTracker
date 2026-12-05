using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MoodTracker.Models;

namespace MoodTracker.Services;

public class MoodDataService
{
    private readonly HttpClient _http;
    private readonly SupabaseAuthService _auth;
    private readonly SupabaseOptions _options;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static readonly string[] DefaultTags = ["Sleep", "Stress", "Exercise", "Social", "Work", "Health", "Family", "Weather"];

    public MoodDataService(HttpClient http, SupabaseAuthService auth, SupabaseOptions options)
    {
        _http = http;
        _auth = auth;
        _options = options;
    }

    private Guid Uid => _auth.UserId ?? throw new InvalidOperationException("Not authenticated.");

    // ---------- Meds ----------
    public async Task<List<Med>> GetMedsAsync(bool activeOnly = false)
    {
        var filter = activeOnly ? "&active=eq.true" : "";
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/meds?user_id=eq.{Uid}&select=*&order=sort_order.asc,name.asc{filter}");
        return await SendAsync<List<Med>>(req) ?? [];
    }

    public async Task<Med?> SaveMedAsync(Med med)
    {
        med.UserId = Uid;
        med.UpdatedAt = DateTimeOffset.UtcNow;
        med.CreatedAt ??= DateTimeOffset.UtcNow;
        var isNew = med.CreatedAt == med.UpdatedAt && med.Id != Guid.Empty; // heuristic not reliable; use upsert-like post/patch by id presence
        // Try to detect by checking if it was loaded: safer to PATCH when it exists by id via upsert on id
        using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/meds?on_conflict=id");
        req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
        req.Content = JsonContent.Create(new[] { med }, options: _json);
        var list = await SendAsync<List<Med>>(req);
        return list?.FirstOrDefault();
    }

    public async Task ArchiveMedAsync(Med med)
    {
        med.Active = false;
        await SaveMedAsync(med);
    }

    // ---------- Tags ----------
    public async Task<List<Tag>> GetTagsAsync(bool activeOnly = false)
    {
        var filter = activeOnly ? "&active=eq.true" : "";
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/tags?user_id=eq.{Uid}&select=*&order=is_default.desc,name.asc{filter}");
        return await SendAsync<List<Tag>>(req) ?? [];
    }

    public async Task EnsureDefaultTagsAsync()
    {
        List<Tag> existing;
        try
        {
            existing = await GetTagsAsync(activeOnly: false);
        }
        catch
        {
            // Tags table may not exist yet on older deployments.
            return;
        }

        var names = existing.Select(t => t.Name.Trim().ToLowerInvariant()).ToHashSet();
        var missing = DefaultTags.Where(n => !names.Contains(n.ToLowerInvariant())).ToList();
        if (missing.Count == 0) return;

        foreach (var name in missing)
        {
            try
            {
                var row = new Tag
                {
                    Id = Guid.NewGuid(),
                    UserId = Uid,
                    Name = name,
                    IsDefault = true,
                    Active = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                };
                using var one = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/tags");
                one.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
                one.Content = JsonContent.Create(row, options: _json);
                await _http.SendAsync(one); // ignore conflicts/duplicates
            }
            catch { /* best effort */ }
        }
    }

    public async Task<Tag?> SaveTagAsync(Tag tag)
    {
        tag.UserId = Uid;
        tag.UpdatedAt = DateTimeOffset.UtcNow;
        tag.CreatedAt ??= DateTimeOffset.UtcNow;
        using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/tags?on_conflict=id");
        req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
        req.Content = JsonContent.Create(new[] { tag }, options: _json);
        var list = await SendAsync<List<Tag>>(req);
        return list?.FirstOrDefault();
    }

    // ---------- Entries ----------
    public async Task<List<string>> GetAllEntryDatesAsync()
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entries?user_id=eq.{Uid}&select=entry_date&order=entry_date.asc");
        var rows = await SendAsync<List<Dictionary<string, string>>>(req) ?? [];
        return rows.Select(r => r.TryGetValue("entry_date", out var d) ? d : null)
                   .Where(d => !string.IsNullOrWhiteSpace(d))
                   .Select(d => d!)
                   .Distinct()
                   .ToList();
    }

    public async Task<List<MoodEntry>> GetEntriesAsync(int year)
    {
        var start = $"{year}-01-01";
        var end = $"{year}-12-31";
        return await GetEntriesByRangeAsync(start, end);
    }

    public async Task<List<MoodEntry>> GetEntriesByRangeAsync(string startDate, string endDate)
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entries?user_id=eq.{Uid}&entry_date=gte.{startDate}&entry_date=lte.{endDate}&select=*&order=entry_date.asc");
        var entries = await SendAsync<List<MoodEntry>>(req) ?? [];
        await AttachLinksAsync(entries);
        return entries;
    }

    public async Task<List<MoodEntry>> GetRecentEntriesAsync(int count = 7)
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entries?user_id=eq.{Uid}&select=*&order=entry_date.desc&limit={count}");
        var entries = await SendAsync<List<MoodEntry>>(req) ?? [];
        await AttachLinksAsync(entries);
        return entries;
    }

    public async Task<MoodEntry?> GetEntryByDateAsync(string date)
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entries?user_id=eq.{Uid}&entry_date=eq.{date}&select=*&limit=1");
        var entries = await SendAsync<List<MoodEntry>>(req) ?? [];
        var entry = entries.FirstOrDefault();
        if (entry == null) return null;
        await AttachLinksAsync([entry]);
        return entry;
    }

    private async Task AttachLinksAsync(List<MoodEntry> entries)
    {
        if (entries.Count == 0) return;
        var ids = string.Join(",", entries.Select(e => $"\"{e.Id}\""));

        using var mreq = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entry_meds?user_id=eq.{Uid}&entry_id=in.({ids})&select=entry_id,med_id,user_id");
        var medLinks = await SendAsync<List<EntryMed>>(mreq) ?? [];
        var medsByEntry = medLinks.GroupBy(l => l.EntryId).ToDictionary(g => g.Key, g => g.Select(x => x.MedId).Distinct().ToList());

        Dictionary<Guid, List<Guid>> tagsByEntry = new();
        try
        {
            using var treq = _auth.CreateRequest(HttpMethod.Get,
                $"/rest/v1/entry_tags?user_id=eq.{Uid}&entry_id=in.({ids})&select=entry_id,tag_id,user_id");
            var tagLinks = await SendAsync<List<EntryTag>>(treq) ?? [];
            tagsByEntry = tagLinks.GroupBy(l => l.EntryId).ToDictionary(g => g.Key, g => g.Select(x => x.TagId).Distinct().ToList());
        }
        catch
        {
            // tags table may not exist yet on older DB; keep graceful.
        }

        foreach (var e in entries)
        {
            e.MedIdsTaken = medsByEntry.TryGetValue(e.Id, out var ml) ? ml : [];
            e.TagIds = tagsByEntry.TryGetValue(e.Id, out var tl) ? tl : [];
        }
    }

    public Task<MoodEntry?> UpsertEntryAsync(MoodEntry entry, List<Guid> medIds) => UpsertEntryAsync(entry, medIds, entry.TagIds ?? []);

    public async Task<MoodEntry?> UpsertEntryAsync(MoodEntry entry, List<Guid> medIds, List<Guid> tagIds)
    {
        entry.UserId = Uid;
        entry.UpdatedAt = DateTimeOffset.UtcNow;
        entry.CreatedAt ??= DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(entry.Note)) entry.Note = null;
        if (string.IsNullOrWhiteSpace(entry.UpdatedSource)) entry.UpdatedSource = "app";

        using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entries?on_conflict=user_id,entry_date");
        req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
        req.Content = JsonContent.Create(new[] { entry }, options: _json);
        var saved = (await SendAsync<List<MoodEntry>>(req))?.FirstOrDefault();
        if (saved == null) return null;

        // Replace med links
        using (var del = _auth.CreateRequest(HttpMethod.Delete, $"/rest/v1/entry_meds?user_id=eq.{Uid}&entry_id=eq.{saved.Id}"))
            await SendNoContentAsync(del);

        medIds = medIds.Distinct().ToList();
        if (medIds.Count > 0)
        {
            var links = medIds.Select(mid => new EntryMed { EntryId = saved.Id, MedId = mid, UserId = Uid }).ToList();
            using var ireq = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entry_meds");
            ireq.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
            ireq.Content = JsonContent.Create(links, options: _json);
            await SendNoContentAsync(ireq);
        }

        // Replace tag links (best-effort if table exists)
        tagIds = tagIds.Distinct().ToList();
        try
        {
            using (var del = _auth.CreateRequest(HttpMethod.Delete, $"/rest/v1/entry_tags?user_id=eq.{Uid}&entry_id=eq.{saved.Id}"))
                await SendNoContentAsync(del);
            if (tagIds.Count > 0)
            {
                var links = tagIds.Select(tid => new EntryTag { EntryId = saved.Id, TagId = tid, UserId = Uid }).ToList();
                using var ireq = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entry_tags");
                ireq.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
                ireq.Content = JsonContent.Create(links, options: _json);
                await SendNoContentAsync(ireq);
            }
        }
        catch { /* tags may not be migrated yet */ }

        saved.MedIdsTaken = medIds;
        saved.TagIds = tagIds;
        return saved;
    }

    // ---------- Settings ----------
    public async Task<UserSettings> GetSettingsAsync()
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/settings?user_id=eq.{Uid}&select=*&limit=1");
        var list = await SendAsync<List<UserSettings>>(req) ?? [];
        return list.FirstOrDefault() ?? new UserSettings { UserId = Uid, Theme = "system" };
    }

    public async Task<UserSettings?> SaveSettingsAsync(UserSettings settings)
    {
        settings.UserId = Uid;
        settings.UpdatedAt = DateTimeOffset.UtcNow;
        settings.CreatedAt ??= DateTimeOffset.UtcNow;
        using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/settings?on_conflict=user_id");
        req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
        req.Content = JsonContent.Create(new[] { settings }, options: _json);
        var list = await SendAsync<List<UserSettings>>(req);
        return list?.FirstOrDefault() ?? settings;
    }

    // ---------- Export / Import / Delete ----------
    public async Task<object> ExportAsync()
    {
        var meds = await GetMedsAsync(activeOnly: false);
        var tags = await SafeGetTagsAsync();
        var all = new List<MoodEntry>();
        var year = DateTime.Today.Year;
        for (int y = year - 5; y <= year; y++)
            all.AddRange(await GetEntriesAsync(y));
        var settings = await GetSettingsAsync();
        return new { schemaVersion = 2, exportedAt = DateTimeOffset.UtcNow, settings, meds, tags, entries = all };
    }

    public async Task<string> ExportCsvAsync()
    {
        var meds = await GetMedsAsync(activeOnly: false);
        var tags = await SafeGetTagsAsync();
        var entries = new List<MoodEntry>();
        var year = DateTime.Today.Year;
        for (int y = year - 5; y <= year; y++) entries.AddRange(await GetEntriesAsync(y));
        var medsById = meds.ToDictionary(m => m.Id, m => m.Name);
        var tagsById = tags.ToDictionary(t => t.Id, t => t.Name);

        var sb = new StringBuilder();
        sb.AppendLine("date,mood,mood_label,note,tags,meds_taken_count,meds_taken");
        foreach (var e in entries.OrderBy(e => e.EntryDate))
        {
            var mood = MoodLevel.Get(e.Mood);
            var tagNames = string.Join("|", e.TagIds.Select(id => tagsById.TryGetValue(id, out var n) ? n : id.ToString()));
            var medNames = string.Join("|", e.MedIdsTaken.Select(id => medsById.TryGetValue(id, out var n) ? n : id.ToString()));
            sb.Append(Csv(e.EntryDate)).Append(',');
            sb.Append(e.Mood).Append(',');
            sb.Append(Csv(mood.Label)).Append(',');
            sb.Append(Csv(e.Note ?? "")).Append(',');
            sb.Append(Csv(tagNames)).Append(',');
            sb.Append(e.MedIdsTaken.Count).Append(',');
            sb.Append(Csv(medNames)).AppendLine();
        }
        return sb.ToString();
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    public Task<ImportPreview> ValidateImportAsync(string json)
    {
        var preview = new ImportPreview();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                preview.Errors.Add("Import file must be a JSON object.");
                return Task.FromResult(preview);
            }
            if (root.TryGetProperty("meds", out var medsEl) && medsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in medsEl.EnumerateArray())
                {
                    preview.MedsFound++;
                    var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name)) preview.Errors.Add($"Med #{preview.MedsFound} is missing a name.");
                }
            }
            if (root.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in entriesEl.EnumerateArray())
                {
                    preview.EntriesFound++;
                    var date = item.TryGetProperty("entryDate", out var d) ? d.GetString() : (item.TryGetProperty("entry_date", out var d2) ? d2.GetString() : null);
                    if (!DateOnly.TryParse(date, out _)) preview.Errors.Add($"Entry #{preview.EntriesFound} has an invalid date.");
                    var mood = item.TryGetProperty("mood", out var m) && m.TryGetInt32(out var mv) ? mv : 0;
                    if (mood < 1 || mood > 5) preview.Errors.Add($"Entry #{preview.EntriesFound} has an invalid mood (must be 1-5).");
                }
            }
            if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
                preview.TagsFound = tagsEl.GetArrayLength();
            if (preview.MedsFound == 0 && preview.EntriesFound == 0)
                preview.Errors.Add("No meds or entries found in the file.");
        }
        catch (JsonException ex)
        {
            preview.Errors.Add($"Invalid JSON: {ex.Message}");
        }
        return Task.FromResult(preview);
    }

    public async Task<(int meds, int entries)> ImportAsync(string json)
    {
        var preview = await ValidateImportAsync(json);
        if (preview.Errors.Count > 0)
            throw new InvalidOperationException("Import validation failed: " + string.Join(" ", preview.Errors.Take(5)));

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var medsImported = 0;
        var entriesImported = 0;

        if (root.TryGetProperty("meds", out var medsEl) && medsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in medsEl.EnumerateArray())
            {
                var med = item.Deserialize<Med>(_json);
                if (med == null || string.IsNullOrWhiteSpace(med.Name)) continue;
                med.UserId = Uid;
                if (med.Id == Guid.Empty) med.Id = Guid.NewGuid();
                med.CreatedAt ??= DateTimeOffset.UtcNow;
                med.UpdatedAt = DateTimeOffset.UtcNow;
                using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/meds?on_conflict=id");
                req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");
                req.Content = JsonContent.Create(new[] { med }, options: _json);
                var res = await _http.SendAsync(req);
                if (res.IsSuccessStatusCode) medsImported++;
            }
        }

        // tags (optional)
        if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in tagsEl.EnumerateArray())
            {
                var tag = item.Deserialize<Tag>(_json);
                if (tag == null || string.IsNullOrWhiteSpace(tag.Name)) continue;
                tag.UserId = Uid;
                if (tag.Id == Guid.Empty) tag.Id = Guid.NewGuid();
                tag.CreatedAt ??= DateTimeOffset.UtcNow;
                tag.UpdatedAt = DateTimeOffset.UtcNow;
                using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/tags?on_conflict=id");
                req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");
                req.Content = JsonContent.Create(new[] { tag }, options: _json);
                await _http.SendAsync(req);
            }
        }

        if (root.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in entriesEl.EnumerateArray())
            {
                var entry = item.Deserialize<MoodEntry>(_json);
                if (entry == null || string.IsNullOrWhiteSpace(entry.EntryDate)) continue;
                if (entry.Mood < 1 || entry.Mood > 5) continue;
                entry.UserId = Uid;
                if (entry.Id == Guid.Empty) entry.Id = Guid.NewGuid();
                entry.CreatedAt ??= DateTimeOffset.UtcNow;
                entry.UpdatedAt = DateTimeOffset.UtcNow;
                if (string.IsNullOrWhiteSpace(entry.Note)) entry.Note = null;

                using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entries?on_conflict=user_id,entry_date");
                req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
                req.Content = JsonContent.Create(new[] { entry }, options: _json);
                var saved = await SendAsync<List<MoodEntry>>(req);
                var savedEntry = saved?.FirstOrDefault();
                if (savedEntry == null) continue;
                entriesImported++;

                if (item.TryGetProperty("medIdsTaken", out var medIdsEl) && medIdsEl.ValueKind == JsonValueKind.Array)
                {
                    var medIds = medIdsEl.EnumerateArray()
                        .Select(x => x.ValueKind == JsonValueKind.String && Guid.TryParse(x.GetString(), out var g) ? g : (Guid?)null)
                        .Where(g => g.HasValue).Select(g => g!.Value).Distinct().ToList();
                    await ReplaceLinksAsync("entry_meds", "med_id", savedEntry.Id, medIds);
                }
                if (item.TryGetProperty("tagIds", out var tagIdsEl) && tagIdsEl.ValueKind == JsonValueKind.Array)
                {
                    var tagIds = tagIdsEl.EnumerateArray()
                        .Select(x => x.ValueKind == JsonValueKind.String && Guid.TryParse(x.GetString(), out var g) ? g : (Guid?)null)
                        .Where(g => g.HasValue).Select(g => g!.Value).Distinct().ToList();
                    try { await ReplaceLinksAsync("entry_tags", "tag_id", savedEntry.Id, tagIds); } catch { }
                }
            }
        }

        return (medsImported, entriesImported);
    }

    private async Task ReplaceLinksAsync(string table, string idField, Guid entryId, List<Guid> ids)
    {
        using (var del = _auth.CreateRequest(HttpMethod.Delete, $"/rest/v1/{table}?user_id=eq.{Uid}&entry_id=eq.{entryId}"))
            await SendNoContentAsync(del);
        if (ids.Count == 0) return;
        var links = ids.Select(id => new Dictionary<string, object>
        {
            ["entry_id"] = entryId,
            [idField] = id,
            ["user_id"] = Uid
        }).ToList();
        using var ireq = _auth.CreateRequest(HttpMethod.Post, $"/rest/v1/{table}");
        ireq.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
        ireq.Content = JsonContent.Create(links, options: _json);
        await SendNoContentAsync(ireq);
    }

    public async Task DeleteAllMyDataAsync()
    {
        // dependency-safe order
        foreach (var table in new[] { "entry_meds", "entry_tags", "entries", "meds", "tags", "settings" })
        {
            try
            {
                using var req = _auth.CreateRequest(HttpMethod.Delete, $"/rest/v1/{table}?user_id=eq.{Uid}");
                await SendNoContentAsync(req);
            }
            catch
            {
                // table may not exist in older DBs (tags/entry_tags) - ignore
                if (table is "tags" or "entry_tags") continue;
                throw;
            }
        }
    }

    private async Task<List<Tag>> SafeGetTagsAsync()
    {
        try { return await GetTagsAsync(false); }
        catch { return []; }
    }

    private async Task<T?> SendAsync<T>(HttpRequestMessage req)
    {
        var res = await _http.SendAsync(req);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Supabase request failed ({(int)res.StatusCode}): {TrimBody(body)}");
        }
        if (res.StatusCode == System.Net.HttpStatusCode.NoContent) return default;
        var text = await res.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;
        return JsonSerializer.Deserialize<T>(text, _json);
    }

    private async Task SendNoContentAsync(HttpRequestMessage req)
    {
        var res = await _http.SendAsync(req);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Supabase request failed ({(int)res.StatusCode}): {TrimBody(body)}");
        }
    }

    private static string TrimBody(string body)
        => string.IsNullOrWhiteSpace(body) ? "" : body.Length > 300 ? body[..300] + "..." : body;
}

public class ImportPreview
{
    public int MedsFound { get; set; }
    public int EntriesFound { get; set; }
    public int TagsFound { get; set; }
    public List<string> Errors { get; set; } = new();
    public bool IsValid => Errors.Count == 0;
}
