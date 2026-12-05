using System.Text.Json.Serialization;

namespace MoodTracker.Models;

public class UserSettings
{
    [JsonPropertyName("user_id")]
    public Guid UserId { get; set; }

    [JsonPropertyName("reminder_enabled")]
    public bool ReminderEnabled { get; set; }

    [JsonPropertyName("reminder_time_local")]
    public string? ReminderTimeLocal { get; set; } // "HH:mm:ss" or "HH:mm"

    [JsonPropertyName("reminder_time_evening")]
    public string? ReminderTimeEvening { get; set; }

    [JsonPropertyName("theme")]
    public string? Theme { get; set; } = "system"; // system|light|dark

    [JsonPropertyName("onboarding_completed")]
    public bool OnboardingCompleted { get; set; }

    [JsonPropertyName("week_starts_on")]
    public int WeekStartsOn { get; set; } = 0;

    [JsonPropertyName("created_at")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; set; }
}
