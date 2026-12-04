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

    [JsonPropertyName("theme")]
    public string? Theme { get; set; }

    [JsonPropertyName("created_at")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; set; }
}
