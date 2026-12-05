using System.Text.Json.Serialization;

namespace MoodTracker.Models;

public class EntryTag
{
    [JsonPropertyName("entry_id")]
    public Guid EntryId { get; set; }

    [JsonPropertyName("tag_id")]
    public Guid TagId { get; set; }

    [JsonPropertyName("user_id")]
    public Guid UserId { get; set; }
}
