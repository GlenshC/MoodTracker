using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.JSInterop;
using MoodTracker.Models;

namespace MoodTracker.Services;

public class SupabaseAuthService
{
    private const string SessionKey = "moodtracker.session";
    private readonly HttpClient _http;
    private readonly SupabaseOptions _options;
    private readonly IJSRuntime _js;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public AuthSession? Session { get; private set; }
    public bool IsAuthenticated => Session?.User != null && !string.IsNullOrWhiteSpace(Session.AccessToken);
    public Guid? UserId => Session?.User?.Id;
    public string? Email => Session?.User?.Email;
    public event Action? OnChange;

    public SupabaseAuthService(HttpClient http, SupabaseOptions options, IJSRuntime js)
    {
        _http = http;
        _options = options;
        _js = js;
    }

    public async Task RestoreAsync()
    {
        try
        {
            var raw = await _js.InvokeAsync<string?>("moodApp.get", SessionKey);
            if (string.IsNullOrWhiteSpace(raw)) return;
            Session = JsonSerializer.Deserialize<AuthSession>(raw, _json);
            if (Session != null && !string.IsNullOrWhiteSpace(Session.AccessToken))
            {
                // Validate token / refresh user
                var user = await GetUserAsync(Session.AccessToken);
                if (user != null)
                {
                    Session.User = user;
                    await PersistAsync();
                }
                else
                {
                    // token invalid; clear
                    await SignOutAsync();
                }
            }
        }
        catch
        {
            Session = null;
        }
        Notify();
    }

    public async Task<(bool ok, string? error)> SignInAsync(string email, string password)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_options.Url}/auth/v1/token?grant_type=password");
        ApplyAuth(req);
        req.Content = JsonContent.Create(new { email, password }, options: _json);
        var res = await _http.SendAsync(req);
        return await HandleSessionResponse(res);
    }

    public async Task<(bool ok, string? error)> SignUpAsync(string email, string password)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_options.Url}/auth/v1/signup");
        ApplyAuth(req);
        req.Content = JsonContent.Create(new { email, password }, options: _json);
        var res = await _http.SendAsync(req);
        return await HandleSessionResponse(res);
    }

    public async Task SignOutAsync()
    {
        try
        {
            if (IsAuthenticated)
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{_options.Url}/auth/v1/logout");
                ApplyAuth(req, Session!.AccessToken);
                await _http.SendAsync(req);
            }
        }
        catch { /* best effort */ }

        Session = null;
        await _js.InvokeVoidAsync("moodApp.remove", SessionKey);
        Notify();
    }

    public void ApplyAuth(HttpRequestMessage req, string? accessToken = null)
    {
        var token = accessToken ?? Session?.AccessToken;
        req.Headers.TryAddWithoutValidation("apikey", _options.AnonKey);
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public HttpRequestMessage CreateRequest(HttpMethod method, string pathAndQuery)
    {
        var req = new HttpRequestMessage(method, $"{_options.Url}{pathAndQuery}");
        ApplyAuth(req);
        return req;
    }

    private async Task<AuthUser?> GetUserAsync(string accessToken)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{_options.Url}/auth/v1/user");
            ApplyAuth(req, accessToken);
            var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;
            return await res.Content.ReadFromJsonAsync<AuthUser>(_json);
        }
        catch { return null; }
    }

    private async Task<(bool ok, string? error)> HandleSessionResponse(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
        {
            try
            {
                var err = JsonSerializer.Deserialize<AuthError>(body, _json);
                return (false, err?.Display ?? body);
            }
            catch { return (false, body); }
        }

        var session = JsonSerializer.Deserialize<AuthSession>(body, _json);
        if (session == null || string.IsNullOrWhiteSpace(session.AccessToken))
        {
            // signup may return user without session when email confirmation is enabled
            if (body.Contains("\"user\"", StringComparison.OrdinalIgnoreCase))
                return (false, "Account created. Check your email to confirm, then sign in.");
            return (false, "No session returned.");
        }

        Session = session;
        if (Session.User == null)
            Session.User = await GetUserAsync(Session.AccessToken);
        await PersistAsync();
        Notify();
        return (true, null);
    }

    private async Task PersistAsync() =>
        await _js.InvokeVoidAsync("moodApp.set", SessionKey, JsonSerializer.Serialize(Session, _json));

    private void Notify() => OnChange?.Invoke();
}
