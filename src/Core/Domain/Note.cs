namespace HealthDataCollector.Core.Domain;

/// <summary>Ein Eintrag in Worten, zum Beispiel ein Kommentar zur Messung oder ein Symptom.</summary>
/// <param name="Topic">Worauf er sich bezieht, siehe <see cref="NoteTopics"/>.</param>
public sealed record Note(DateTime LocalTime, int OffsetMinutes, string Topic, string Text);

public static class NoteTopics
{
    public const string General = "Notiz";
    public const string Symptom = "Symptom";
    public const string Mood = "Stimmung";
    public const string Event = "Ereignis";
}
