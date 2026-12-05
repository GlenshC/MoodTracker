using System.Text.Json.Serialization;

namespace MoodTracker.Models;

public class MoodEntry
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [JsonPropertyName("user_id")]
    public Guid UserId { get; set; }

    [JsonPropertyName("entry_date")]
    public string EntryDate { get; set; } = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");

    [JsonPropertyName("mood")]
    public int Mood { get; set; } = 3;

    [JsonPropertyName("energy")]
    public int? Energy { get; set; }

    [JsonPropertyName("note")]
    public string? Note { get; set; }

    [JsonPropertyName("updated_source")]
    public string? UpdatedSource { get; set; }

    [JsonPropertyName("created_at")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; set; }

    // Joined/derived client-side
    [JsonIgnore]
    public List<Guid> MedIdsTaken { get; set; } = [];

    [JsonIgnore]
    public List<Guid> TagIds { get; set; } = [];
}
