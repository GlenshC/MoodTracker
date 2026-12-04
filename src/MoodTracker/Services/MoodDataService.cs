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
            $"/rest/v1/meds?user_id=eq.{Uid}&select=*&order=created_at.asc{filter}");
        return await SendAsync<List<Med>>(req) ?? [];
    }

    public async Task<Med?> SaveMedAsync(Med med)
    {
        med.UserId = Uid;
        med.UpdatedAt = DateTimeOffset.UtcNow;
        var isNew = med.CreatedAt == null;
        if (isNew) med.CreatedAt = DateTimeOffset.UtcNow;

        using var req = _auth.CreateRequest(isNew ? HttpMethod.Post : HttpMethod.Patch,
            isNew ? "/rest/v1/meds" : $"/rest/v1/meds?id=eq.{med.Id}&user_id=eq.{Uid}");
        req.Headers.TryAddWithoutValidation("Prefer", "return=representation");
        req.Content = JsonContent.Create(med, options: _json);
        var list = await SendAsync<List<Med>>(req);
        return list?.FirstOrDefault();
    }

    public async Task ArchiveMedAsync(Med med)
    {
        med.Active = false;
        await SaveMedAsync(med);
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
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entries?user_id=eq.{Uid}&entry_date=gte.{start}&entry_date=lte.{end}&select=*&order=entry_date.asc");
        var entries = await SendAsync<List<MoodEntry>>(req) ?? [];
        if (entries.Count == 0) return entries;

        // load entry_meds for these entries
        var ids = string.Join(",", entries.Select(e => $"\"{e.Id}\""));
        using var mreq = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entry_meds?user_id=eq.{Uid}&entry_id=in.({ids})&select=entry_id,med_id,user_id");
        var links = await SendAsync<List<EntryMed>>(mreq) ?? [];
        var byEntry = links.GroupBy(l => l.EntryId).ToDictionary(g => g.Key, g => g.Select(x => x.MedId).ToList());
        foreach (var e in entries)
            e.MedIdsTaken = byEntry.TryGetValue(e.Id, out var list) ? list : [];
        return entries;
    }

    public async Task<MoodEntry?> GetEntryByDateAsync(string date)
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entries?user_id=eq.{Uid}&entry_date=eq.{date}&select=*&limit=1");
        var entries = await SendAsync<List<MoodEntry>>(req) ?? [];
        var entry = entries.FirstOrDefault();
        if (entry == null) return null;
        using var mreq = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/entry_meds?user_id=eq.{Uid}&entry_id=eq.{entry.Id}&select=entry_id,med_id,user_id");
        var links = await SendAsync<List<EntryMed>>(mreq) ?? [];
        entry.MedIdsTaken = links.Select(l => l.MedId).ToList();
        return entry;
    }

    public async Task<MoodEntry?> UpsertEntryAsync(MoodEntry entry, List<Guid> medIds)
    {
        entry.UserId = Uid;
        entry.UpdatedAt = DateTimeOffset.UtcNow;
        entry.CreatedAt ??= DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(entry.Note)) entry.Note = null;

        // Upsert by (user_id, entry_date)
        using var req = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entries?on_conflict=user_id,entry_date");
        req.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=representation");
        req.Content = JsonContent.Create(new[] { entry }, options: _json);
        var saved = (await SendAsync<List<MoodEntry>>(req))?.FirstOrDefault();
        if (saved == null) return null;

        // Replace med links
        using var del = _auth.CreateRequest(HttpMethod.Delete,
            $"/rest/v1/entry_meds?user_id=eq.{Uid}&entry_id=eq.{saved.Id}");
        await _http.SendAsync(del);

        if (medIds.Count > 0)
        {
            var links = medIds.Distinct().Select(mid => new EntryMed { EntryId = saved.Id, MedId = mid, UserId = Uid }).ToList();
            using var ireq = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entry_meds");
            ireq.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
            ireq.Content = JsonContent.Create(links, options: _json);
            await _http.SendAsync(ireq);
        }

        saved.MedIdsTaken = medIds.Distinct().ToList();
        return saved;
    }

    // ---------- Settings ----------
    public async Task<UserSettings> GetSettingsAsync()
    {
        using var req = _auth.CreateRequest(HttpMethod.Get,
            $"/rest/v1/settings?user_id=eq.{Uid}&select=*&limit=1");
        var list = await SendAsync<List<UserSettings>>(req) ?? [];
        return list.FirstOrDefault() ?? new UserSettings { UserId = Uid };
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

    // ---------- Export / Import ----------
    public async Task<object> ExportAsync()
    {
        var meds = await GetMedsAsync(activeOnly: false);
        // export recent years (simple v1)
        var all = new List<MoodEntry>();
        var year = DateTime.Today.Year;
        for (int y = year - 5; y <= year; y++)
            all.AddRange(await GetEntriesAsync(y));
        var settings = await GetSettingsAsync();
        return new { exportedAt = DateTimeOffset.UtcNow, settings, meds, entries = all };
    }

    public async Task<(int meds, int entries)> ImportAsync(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Import file must be a JSON object.");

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

                // Restore med links if present
                if (item.TryGetProperty("medIdsTaken", out var medIdsEl) && medIdsEl.ValueKind == JsonValueKind.Array)
                {
                    var medIds = medIdsEl.EnumerateArray()
                        .Select(x => Guid.TryParse(x.GetString(), out var g) ? g : (Guid?)null)
                        .Where(g => g.HasValue).Select(g => g!.Value).Distinct().ToList();

                    using var del = _auth.CreateRequest(HttpMethod.Delete, $"/rest/v1/entry_meds?user_id=eq.{Uid}&entry_id=eq.{savedEntry.Id}");
                    await _http.SendAsync(del);
                    if (medIds.Count > 0)
                    {
                        var links = medIds.Select(mid => new EntryMed { EntryId = savedEntry.Id, MedId = mid, UserId = Uid }).ToList();
                        using var ireq = _auth.CreateRequest(HttpMethod.Post, "/rest/v1/entry_meds");
                        ireq.Headers.TryAddWithoutValidation("Prefer", "return=minimal");
                        ireq.Content = JsonContent.Create(links, options: _json);
                        await _http.SendAsync(ireq);
                    }
                }
            }
        }

        return (medsImported, entriesImported);
    }

    private async Task<T?> SendAsync<T>(HttpRequestMessage req)
    {
        var res = await _http.SendAsync(req);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Supabase request failed ({(int)res.StatusCode}): {body}");
        }
        if (res.StatusCode == System.Net.HttpStatusCode.NoContent) return default;
        var text = await res.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default;
        return JsonSerializer.Deserialize<T>(text, _json);
    }
}
