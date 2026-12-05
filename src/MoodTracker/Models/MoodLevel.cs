namespace MoodTracker.Models;

public static class MoodLevel
{
    public static readonly (int Value, string Label, string Emoji, string Color)[] All =
    [
        (1, "Awful", "??", "#d9534f"),
        (2, "Bad",   "??", "#f0ad4e"),
        (3, "Okay",  "??", "#f7d26a"),
        (4, "Good",  "??", "#7bc96f"),
        (5, "Great", "??", "#2da44e")
    ];

    public static (int Value, string Label, string Emoji, string Color) Get(int value)
    {
        foreach (var m in All)
        {
            if (m.Value == value) return m;
        }
        return (0, "Unknown", "•", "#d8deda");
    }

    public static string ColorFor(int? value) => value is >= 1 and <= 5 ? Get(value.Value).Color : "#e6e8e5";
}
