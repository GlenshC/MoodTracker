namespace MoodTracker.Services;

public class SupabaseOptions
{
    public string Url { get; set; } = string.Empty;
    public string AnonKey { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Url) &&
        !Url.Contains("YOUR_SUPABASE", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(AnonKey) &&
        !AnonKey.Contains("YOUR_SUPABASE", StringComparison.OrdinalIgnoreCase);
}
