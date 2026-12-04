using System.Text.Json.Serialization;

namespace MoodTracker.Models;

public class EntryMed
{
    [JsonPropertyName("entry_id")]
    public Guid EntryId { get; set; }

    [JsonPropertyName("med_id")]
    public Guid MedId { get; set; }

    [JsonPropertyName("user_id")]
    public Guid UserId { get; set; }
}
