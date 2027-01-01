using System.IO.Compression;
using System.Text;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;
using HealthDataCollector.Import;
using ICSharpCode.SharpZipLib.Zip;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Nachgebaute Exportdateien mit erfundenen Werten.</summary>
public class ImportTests
{
    private const string Password = "geheimes-passwort";

    private static readonly HealthFileImporter Importer = new(HealthFileImporter.BuiltIn);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.CreateCustomTimeZone(
        "Test", TimeSpan.FromHours(1), "Test", "Test", "Test",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday)),
        ]);

    [Fact]
    public void Metrics_shared_with_other_sources_have_the_same_meaning()
    {
        var metrics = GoogleHealthSource.Catalog.Concat(GarminHealthSource.Catalog)
            .Concat(Importer.Catalogs.SelectMany(c => c.DataTypes))
            .SelectMany(t => t.Metrics);

        Assert.All(metrics.GroupBy(m => m.Key), g => Assert.Single(g.Distinct()));
    }

    [Fact]
    public void OpenScale_3_is_read_with_muscles_in_kilograms()
    {
        var file = Read("DATE,TIME,WEIGHT,BODY_FAT,MUSCLE,BMI,COMMENT\n2026-07-01,07:30:00,80.0,20.5,40,24.7,\"nüchtern, müde\"\nkaputt,,81,,,,\n");

        Assert.Equal("openScale", file.Source);
        Assert.Equal(1, file.SkippedRows);
        var point = Assert.Single(file.Points);
        Assert.Equal(new DateTime(2026, 7, 1, 7, 30, 0), point.LocalTime);
        Assert.Equal(120, point.OffsetMinutes);
        Assert.Equal(80, Value(point, "weight"));
        Assert.Equal(20.5, Value(point, "body_fat"));
        Assert.Equal(32, Value(point, "muscle_mass"));
        Assert.Equal(24.7, Value(point, "bmi"));
        Assert.Equal(new Note(point.LocalTime, 120, "Gewicht", "nüchtern, müde"), Assert.Single(file.Notes));
        Assert.Contains("in kg", Assert.Single(file.Hints), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("176.37", "24.7", 80, "Pfund")]
    [InlineData("12.6", "24.7", 80.01, "Stones")]
    [InlineData("80", "", 80, "ohne BMI")]
    public void OpenScale_3_unit_of_the_weight_follows_from_the_bmi(string weight, string bmi, double kilograms, string hint)
    {
        var file = Read($"DATE,TIME,WEIGHT,MUSCLE,BMI\n2026-07-01,07:30:00,{weight},50,{bmi}\n");

        Assert.Equal(kilograms, Value(file, "weight"));
        Assert.Equal(40, Value(file, "muscle_mass"), 1);
        Assert.Contains(hint, Assert.Single(file.Hints), StringComparison.Ordinal);
    }

    [Fact]
    public void OpenScale_2_is_read_and_zero_means_not_measured()
    {
        var file = Read("\"dateTime\",\"weight\",\"fat\",\"water\",\"waist\",\"comment\"\n\"2026-01-05 07:30\",\"80.5\",\"0.0\",\"55.1\",\"0.0\",\"\"\n");

        var point = Assert.Single(file.Points);
        Assert.Equal(60, point.OffsetMinutes);
        Assert.Equal(["body_water", "weight"], point.Values.Select(v => v.MetricKey).Order());
        Assert.Empty(file.Hints);
        Assert.Empty(file.Notes);
    }

    [Fact]
    public void MediLog_csv_recognizes_units_by_the_size_of_the_values()
    {
        var file = Read(
            """
            timestamp,comment,type,value1,value2,value3,value4,profile
            2026-07-01 08:00:00,,2,128,82,61,1,a
            2026-07-01 08:01:00,,5,5.5,,,,a
            2026-07-01 08:02:00,,6,98.6,,,,a
            """);

        Assert.Equal("MediLog", file.Source);
        Assert.Equal(128, Value(file, "blood_pressure_systolic"));
        Assert.Equal(82, Value(file, "blood_pressure_diastolic"));
        Assert.Equal(61, Value(file, "blood_pressure_pulse"));
        Assert.Equal(1, Value(file, "blood_pressure_arrhythmia"));
        Assert.Equal(99.09, Value(file, "blood_glucose"));
        Assert.Equal(37, Value(file, "body_temperature"));
        Assert.Single(file.Hints);
    }

    [Fact]
    public void MediLog_backup_uses_its_own_units_and_leaves_out_deleted_rows()
    {
        var zip = Zip(
            null,
            ("MediLog-Data.csv", "timestamp,type,value1,value2,profile,is_deleted\n2026-07-01 08:00:00,1,176.37,,a,false\n2026-07-02 08:00:00,1,170,,a,true\n"),
            ("metadata.json", """{"types":[{"id":1,"fields":{"value1":{"unit":"lbs"}}}]}"""));

        var file = Importer.Read(zip, null, null, Berlin);

        Assert.Equal(80, Value(Assert.Single(file.Points), "weight"));
        Assert.Empty(file.Hints);
    }

    [Fact]
    public void MediLog_comments_diary_and_tags_become_notes()
    {
        var zip = Zip(
            null,
            ("MediLog-Data.csv", "timestamp,comment,type,value1,value2,tags,profile\n2026-07-01 08:00:00,nach dem &quot;Lauf&quot;\\nzweite Zeile,2,128,82,t1:t2:weg,a\n2026-07-01 21:00:00,ruhig,3,,😊,,a\n"),
            ("MediLog-Tags.csv", "uuid,type,name\nt1,2,morgens\nt2,2,links\n"));

        var file = Importer.Read(zip, null, null, Berlin);

        Assert.Equal(
            [("Blutdruck", "nach dem \"Lauf\"\nzweite Zeile [morgens, links]"), ("Tagebuch", "😊 ruhig")],
            file.Notes.Select(n => (n.Topic, n.Text)));
        Assert.Single(file.Points);
    }

    [Fact]
    public void Encrypted_backup_needs_the_right_password()
    {
        var zip = Zip(Password, ("MediLog-Data.csv", "timestamp,type,value1,value2,profile\n2026-07-01 08:00:00,2,120,80,a\n"));

        Assert.Contains("verschlüsselt", Assert.Throws<ImportException>(() => Importer.Read(zip, "", null, Berlin)).Message, StringComparison.Ordinal);
        Assert.Contains("Passwort passt nicht", Assert.Throws<ImportException>(() => Importer.Read(zip, "falsches-passwort", null, Berlin)).Message, StringComparison.Ordinal);
        Assert.Equal(120, Value(Importer.Read(zip, Password, null, Berlin), "blood_pressure_systolic"));
    }

    [Fact]
    public void MediLog_with_several_persons_asks_for_one()
    {
        var zip = Zip(
            null,
            ("MediLog-Data.csv", "timestamp,type,value1,value2,profile\n2026-07-01 08:00:00,2,120,80,a\n2026-07-01 08:00:00,2,140,90,b\n"),
            ("MediLog-Profiles.csv", "uuid,name\na,Erika\nb,\n"));

        var question = Assert.Throws<ProfileRequiredException>(() => Importer.Read(zip, null, null, Berlin));

        Assert.Equal([new("a", "Erika"), new("b", "Person 2")], question.Profiles);
        Assert.Equal(140, Value(Importer.Read(zip, null, "b", Berlin), "blood_pressure_systolic"));
    }

    [Fact]
    public void Periodical_computes_the_ovulation_like_the_app()
    {
        var file = Read(Periodical("", ("20260601", 1, 3), ("20260602", 2, 2), ("20260629", 1, 3)));

        Assert.Equal("Periodical", file.Source);
        Assert.Equal((new DateOnly(2026, 6, 1), 28), Single(file, CycleKeys.Length));
        Assert.Equal((new DateOnly(2026, 6, 14), 14), Single(file, CycleKeys.Ovulation));
        Assert.Equal(3, file.Points.SelectMany(p => p.Values).Count(v => v.MetricKey == "period_intensity"));
    }

    [Fact]
    public void Periodical_uses_the_luteal_phase_chosen_in_the_app() =>
        Assert.Equal(
            (new DateOnly(2026, 6, 16), 16),
            Single(Read(Periodical("""{"name":"luteal_length","value":"12"}""", ("20260601", 1, 1), ("20260629", 1, 1))), CycleKeys.Ovulation));

    [Theory]
    [InlineData("20260629", 12)]
    [InlineData("20270629", 1)]
    public void Periodical_leaves_out_breaks_and_overlong_cycles(string next, int type) =>
        Assert.DoesNotContain(
            Read(Periodical("", ("20260601", 1, 1), (next, type, 1))).Points.SelectMany(p => p.Values), v => v.MetricKey == CycleKeys.Length);

    [Fact]
    public void Periodical_symptoms_and_notes_are_kept()
    {
        var file = Read("""
            [{"data":[]},{"symptoms":[{"eventdate":"20260601","symptom":"2"},{"eventdate":"20260601","symptom":"17"},{"eventdate":"20260601","symptom":"22"},{"eventdate":"20260602","symptom":"99"}]},
             {"notes":[{"eventdate":"20260601","content":" Urlaub "},{"eventdate":"20260602","content":""},{"eventdate":"kaputt","content":"x"}]}]
            """);

        Assert.Equal(
            [
                new(new DateTime(2026, 6, 1), 120, "Symptom", "Krämpfe, Kopfschmerzen oder Migräne"),
                new(new DateTime(2026, 6, 1), 120, "Stimmung", "Traurig"),
                new(new DateTime(2026, 6, 2), 120, "Symptom", "Symptom 99"),
                new(new DateTime(2026, 6, 1), 120, "Notiz", "Urlaub"),
            ],
            file.Notes);
        Assert.Equal(1, file.SkippedRows);
        Assert.Empty(file.Points);
    }

    [Fact]
    public void Gzip_is_unpacked()
    {
        var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionMode.Compress, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(Periodical("", ("20260601", 1, 1))));
        }

        packed.Position = 0;
        Assert.Equal("Periodical", Importer.Read(packed, null, null, Berlin).Source);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a,b\n1,2\n")]
    [InlineData("[{\"data\":")]
    [InlineData("[1]")]
    [InlineData("PK kein Archiv")]
    public void Other_files_are_refused(string content) => Assert.Throws<ImportException>(() => Read(content));

    private static string Periodical(string options, params (string Day, int Type, int Intensity)[] days) =>
        $$"""[{"data":[{{string.Join(',', days.Select(d => $$"""{"eventdate":"{{d.Day}}","eventtype":"{{d.Type}}","intensity":"{{d.Intensity}}"}"""))}}]},{"options":[{{options}}]}]""";

    private static ImportedFile Read(string content) => Importer.Read(new MemoryStream(Encoding.UTF8.GetBytes(content)), null, null, Berlin);

    private static double Value(DataPoint point, string metric) => point.Values.Single(v => v.MetricKey == metric).Value;

    private static double Value(ImportedFile file, string metric) => file.Points.SelectMany(p => p.Values).Single(v => v.MetricKey == metric).Value;

    private static (DateOnly Day, double Value) Single(ImportedFile file, string metric)
    {
        var point = file.Points.Single(p => p.Values.Any(v => v.MetricKey == metric));
        return (point.Day, Value(point, metric));
    }

    private static MemoryStream Zip(string? password, params (string Name, string Text)[] files)
    {
        var content = new MemoryStream();
        using (var zip = new ZipOutputStream(content) { IsStreamOwner = false, Password = password })
        {
            foreach (var (name, text) in files)
            {
                zip.PutNextEntry(new ZipEntry(name) { AESKeySize = password is null ? 0 : 256 });
                zip.Write(Encoding.UTF8.GetBytes(text));
                zip.CloseEntry();
            }
        }

        content.Position = 0;
        return content;
    }
}
