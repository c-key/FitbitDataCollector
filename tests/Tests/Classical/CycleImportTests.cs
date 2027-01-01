using System.Globalization;
using System.Text;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Import;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Nachgebaute Exportdateien der Zyklus-Apps mit erfundenen Werten.</summary>
public class CycleImportTests
{
    private const string DripHeader =
        "date,temperature.value,temperature.exclude,temperature.time,temperature.note,bleeding.value,bleeding.exclude,mucus.value,mucus.exclude,cervix.opening,cervix.firmness,cervix.position,cervix.exclude,note.value,desire.value,sex.partner,sex.condom,pain.cramps,mood.happy\n";

    private static readonly HealthFileImporter Importer = new(HealthFileImporter.BuiltIn);

    [Fact]
    public void Drip_finds_cycles_and_the_ovulation_from_body_signs()
    {
        double[] temperatures = [36.4, 36.45, 36.4, 36.4, 36.45, 36.4, 36.65, 36.65, 36.7];
        int[] mucus = [0, 0, 1, 3, 4, 4, 1, 0, 0];
        var file = Read(DripHeader
            + Row("2026-06-29", bleeding: "2")
            + string.Concat(temperatures.Select((t, i) => Row(
                $"2026-06-{i + 3:00}", temperature: t.ToString(CultureInfo.InvariantCulture), time: "06:45", mucus: $"{mucus[i]}")))
            + Row("2026-06-02", bleeding: "0")
            + Row("2026-06-01", bleeding: "3"));

        Assert.Equal("Drip", file.Source);
        Assert.Equal([("2026-06-01", 28)], Values(file, CycleKeys.Length));
        Assert.Equal([("2026-06-08", 8)], Values(file, CycleKeys.Ovulation));
        Assert.Equal([("2026-06-01", 4), ("2026-06-02", 1), ("2026-06-29", 3)], Values(file, "period_intensity"));
        Assert.Equal(new TimeOnly(6, 45), TimeOnly.FromDateTime(file.Points.First(p => p.Values.Any(v => v.MetricKey == CycleKeys.Temperature)).LocalTime));
        Assert.Equal(("2026-06-03", 0), Values(file, CycleKeys.Mucus)[0]);
    }

    [Fact]
    public void Drip_keeps_excluded_values_and_marks_as_notes()
    {
        var file = Read(DripHeader
            + "2026-06-01,37.9,true,,Fieber,2,true,,,2,1,0,false,\"Zeile, mit Komma\",2,true,true,true,true\n"
            + "kaputt,,,,,,,,,,,,,,,,,,\n");

        Assert.Empty(Values(file, CycleKeys.Temperature));
        Assert.Empty(Values(file, "bleeding_day"));
        Assert.Equal([("2026-06-01", 2)], Values(file, CycleKeys.CervixOpening));
        Assert.Equal([("2026-06-01", 0)], Values(file, "cervix_position"));
        Assert.Equal(
            [
                ("Nicht gewertet", "Blutung 2, Temperatur 37.9"),
                ("Symptom", "Krämpfe"),
                ("Stimmung", "Glücklich, Viel Lust"),
                ("Ereignis", "Sex mit Partner, Kondom"),
                ("Notiz", "Zeile, mit Komma"),
                ("Temperatur", "Fieber"),
            ],
            file.Notes.Select(n => (n.Topic, n.Text)));
        Assert.Equal(1, file.SkippedRows);
    }

    [Fact]
    public void Mensinator_uses_the_average_of_earlier_ovulations()
    {
        var file = Read("""
            {"periods":[
              {"id":"1","date":"2026-01-01","period_id":"1"},{"id":"2","date":"2026-01-02","period_id":"1"},
              {"id":"3","date":"2026-01-29","period_id":"2"},{"id":"4","date":"2026-02-26","period_id":"3"},{"id":"5","date":"2026-03-26","period_id":"4"}],
             "symptoms":[{"id":"1","symptom_name":"Heavy_Flow"},{"id":"2","symptom_name":"Back_Pain"}],
             "symptom_date":[{"id":"1","symptom_date":"2026-01-01","symptom_id":"1"},{"id":"2","symptom_date":"2026-01-01","symptom_id":"2"}],
             "ovulations":[{"id":"1","date":"2025-12-20"},{"id":"2","date":"2026-01-14"},{"id":"3","date":"2026-02-13"}],"app_settings":[]}
            """);

        Assert.Equal("Mensinator", file.Source);
        Assert.Equal([("2026-01-01", 28), ("2026-01-29", 28), ("2026-02-26", 28)], Values(file, CycleKeys.Length));
        Assert.Equal([("2026-01-14", 14), ("2026-02-13", 16)], Values(file, CycleKeys.ConfirmedOvulation));
        Assert.Equal([("2026-03-12", 15)], Values(file, CycleKeys.Ovulation));
        Assert.Equal([("2026-01-01", 4)], Values(file, "period_intensity"));
        Assert.Equal([("Ereignis", "Eisprung eingetragen"), ("Symptom", "Back Pain")], file.Notes.Select(n => (n.Topic, n.Text)));
    }

    [Fact]
    public void Blue_Moon_starts_a_cycle_after_four_days_without_bleeding()
    {
        var file = Read("""
            {"formatVersion":1,"bleedings":[
              {"strength":"HEAVY","date":"2026-06-01"},{"date":"2026-06-05"},{"strength":"SPOTTING","date":"2026-06-28"}],
             "sexualActivity":[{"type":"PARTNER","date":"2026-06-10","contraceptives":["CONDOM"]}],
             "pills":[{"taken":true,"isSubstitute":false,"date":"2026-06-11"},{"taken":false,"isSubstitute":false,"date":"2026-06-12"},{"taken":true,"isSubstitute":true,"date":"2026-06-13"}]}
            """);

        Assert.Equal("Blue Moon", file.Source);
        Assert.Equal([("2026-06-01", 27)], Values(file, CycleKeys.Length));
        Assert.Equal([("2026-06-01", 4), ("2026-06-28", 1)], Values(file, "period_intensity"));
        Assert.Equal(["Sex mit Partner, Kondom", "Pille genommen", "Pille nicht genommen", "Ersatzpille genommen"], file.Notes.Select(n => n.Text));
        Assert.Empty(Values(file, CycleKeys.Ovulation));
    }

    [Fact]
    public void Clue_is_read_with_positive_tests_as_ovulation()
    {
        var file = Read("""
            [{"type":"period","date":"2026-06-01","value":{"option":"very_heavy"}},{"type":"period","date":"2026-06-29","value":{"option":"light"}},
             {"type":"tests","date":"2026-06-13","value":[{"option":"ovulation_positive"}]},{"type":"pain","date":"2026-06-13","value":[{"option":"period_cramps"},{"option":"headache"}]},
             {"type":"weight","date":"2026-06-13"}]
            """);

        Assert.Equal("Clue", file.Source);
        Assert.Equal([("2026-06-01", 28)], Values(file, CycleKeys.Length));
        Assert.Equal([("2026-06-01", 4), ("2026-06-29", 2)], Values(file, "period_intensity"));
        Assert.Equal([("2026-06-13", 13)], Values(file, CycleKeys.ConfirmedOvulation));
        Assert.Equal("pain: period cramps, headache", Assert.Single(file.Notes).Text);
    }

    [Fact]
    public void Flo_is_read_with_its_own_cycles()
    {
        var file = Read("""
            {"operationalData":{"cycles":[
               {"period_start_date":"2026-06-29 00:00:00","period_end_date":"2026-07-01 00:00:00"},{"period_start_date":"2026-06-01","period_end_date":"2026-06-02"},
               {"period_start_date":"2026-06-01","period_end_date":"2099-01-01"}],
             "point_events_manual_v2":[{"category":"OvulationTest","subcategory":"Positive","date":"2026-06-14"},{"category":"Mood","subcategory":"Happy","date":"2026-06-14"}]}}
            """);

        Assert.Equal("Flo", file.Source);
        Assert.Equal(1, file.SkippedRows);
        Assert.Equal([("2026-06-01", 28)], Values(file, CycleKeys.Length));
        Assert.Equal(5, Values(file, "bleeding_day").Count);
        Assert.Equal([("2026-06-14", 14)], Values(file, CycleKeys.ConfirmedOvulation));
        Assert.Equal("Mood: Happy", Assert.Single(file.Notes).Text);
    }

    [Theory]
    [InlineData("""{"bleedings":5}""")]
    [InlineData("""{"symptom_date":""")]
    [InlineData("""{"x":"operationalData"} "operationalData" """)]
    [InlineData("""[{"type":"period","date":"2026-06-01"},3]""")]
    public void Damaged_files_are_refused(string content) => Assert.Throws<ImportException>(() => Read(content));

    private static string Row(string date, string temperature = "", string time = "", string bleeding = "", string mucus = "") =>
        $"{date},{temperature},,{time},,{bleeding},,{mucus},,,,,,,,,,,\n";

    private static ImportedFile Read(string content) => Importer.Read(new MemoryStream(Encoding.UTF8.GetBytes(content)), null, null, TimeZoneInfo.Utc);

    private static List<(string Day, double Value)> Values(ImportedFile file, string metric) =>
        [.. file.Points.SelectMany(p => p.Values.Where(v => v.MetricKey == metric).Select(v => ($"{p.Day:yyyy-MM-dd}", v.Value)))];
}
