using System.Globalization;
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

    [Theory]
    [InlineData("88.2", "20", 88.2)]
    [InlineData("88.4", "20", 40.1)]
    [InlineData("20", "20", 20)]
    [InlineData("19.9", "20", 126.37)]
    public void OpenScale_3_changes_the_unit_only_beyond_the_limits(string weight, string bmi, double kilograms) =>
        Assert.Equal(kilograms, Value(Read($"DATE,TIME,WEIGHT,BMI\n2026-07-01,07:30:00,{weight},{bmi}\n"), "weight"));

    [Fact]
    public void OpenScale_3_takes_the_unit_from_the_middle_ratio()
    {
        var file = Read("DATE,TIME,WEIGHT,BMI\n2026-07-01,07:30:00,80,24\n2026-07-02,07:30:00,80,2.4\n2026-07-03,07:30:00,8,24\n");

        Assert.Equal([80, 80, 8], file.Points.Select(p => Value(p, "weight")));
        Assert.Contains("in kg", Assert.Single(file.Hints), StringComparison.Ordinal);
    }

    [Fact]
    public void OpenScale_3_reads_every_column_and_converts_only_the_weight()
    {
        var file = Read(
            "DATE,TIME,SOURCE,WEIGHT,BMI,BODY_FAT,WATER,BONE,VISCERAL_FAT,LBM,PROTEIN,BMR,WAIST,HIPS,CHEST,THIGH,BICEPS,NECK,HEART_RATE,CALIPER,WHR\n"
            + "2026-07-01,07:30:00,7,176.37,24.7,20.5,55.5,3.1,8,62,17,1700,90,100,101,55,33,38,64,12,0\n");

        Assert.Equal(
            [
                ("basal_metabolic_rate", 1700), ("biceps_circumference", 33), ("bmi", 24.7), ("body_fat", 20.5), ("body_protein", 17),
                ("body_water", 55.5), ("bone_mass", 3.1), ("chest_circumference", 101), ("heart_rate", 64), ("hip_circumference", 100),
                ("lean_mass", 62), ("neck_circumference", 38), ("thigh_circumference", 55), ("visceral_fat", 8), ("waist_circumference", 90),
                ("weight", 80),
            ],
            Sorted(file));
        Assert.Equal("Nicht übernommen: CALIPER.", file.Hints[^1]);
    }

    [Fact]
    public void OpenScale_2_reads_every_column()
    {
        var file = Read(
            "dateTime,weight,fat,muscle,water,bone,visceralFat,lbm,waist,hip,chest,thigh,biceps,neck,comment\n"
            + "2026-07-01 07:30,80,20.5,40,55.5,3.1,8,62,90,100,101,55,33,38,nüchtern\n");

        Assert.Equal(
            [
                ("biceps_circumference", 33), ("body_fat", 20.5), ("body_water", 55.5), ("bone_mass", 3.1), ("chest_circumference", 101),
                ("hip_circumference", 100), ("lean_mass", 62), ("muscle_mass", 32), ("neck_circumference", 38), ("thigh_circumference", 55),
                ("visceral_fat", 8), ("waist_circumference", 90), ("weight", 80),
            ],
            Sorted(file));
        Assert.Equal(("Gewicht", "nüchtern"), file.Notes.Select(n => (n.Topic, n.Text)).Single());
        Assert.Empty(file.Hints);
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
    public void MediLog_csv_keeps_values_in_the_usual_units()
    {
        var file = Read(
            """
            timestamp,type,value1,value2,value3,value4,profile
            2026-07-01 08:00:00,1,80.5,20.5,,,a
            2026-07-01 08:01:00,2,120,80,,0,a
            2026-07-01 08:02:00,4,250,,,,a
            2026-07-01 08:03:00,5,35,0.4,,,a
            2026-07-01 08:04:00,6,36.6,,,,a
            2026-07-01 08:05:00,7,97,58,,,a
            kaputt,7,96,57,,,a
            """);

        Assert.Equal(
            [
                ("blood_glucose", 35), ("blood_ketones", 0.4), ("blood_pressure_diastolic", 80), ("blood_pressure_systolic", 120),
                ("body_fat", 20.5), ("body_temperature", 36.6), ("heart_rate", 58), ("hydration", 250), ("spo2", 97), ("weight", 80.5),
            ],
            Sorted(file));
        Assert.Equal(1, file.SkippedRows);
        Assert.Empty(file.Notes);
    }

    [Theory]
    [InlineData(4, "fl oz", "8", "hydration", 236.59)]
    [InlineData(4, "ml", "8", "hydration", 8)]
    [InlineData(5, "mmol/L", "40", "blood_glucose", 720.64)]
    [InlineData(5, "mg/dL", "30", "blood_glucose", 30)]
    [InlineData(6, "°F", "50", "body_temperature", 10)]
    [InlineData(6, "°C", "61", "body_temperature", 61)]
    public void MediLog_backup_trusts_its_units_more_than_the_size_of_the_values(int type, string unit, string value, string metric, double expected) =>
        Assert.Equal(expected, Value(ReadMediLog(type, value, $$"""{"types":[{"id":{{type}},"fields":{"value1":{"unit":"{{unit}}"} } }]}"""), metric));

    [Theory]
    [InlineData("kein JSON")]
    [InlineData("{}")]
    [InlineData("""{"types":1}""")]
    [InlineData("""{"types":[{"id":1,"fields":{"value1":{"unit":"lbs"}}},{"id":2}]}""")]
    [InlineData("""{"types":[{"id":1,"fields":{}},{"id":1,"fields":{"value1":{}}}]}""")]
    public void MediLog_backup_without_readable_units_is_read_like_a_csv(string metadata)
    {
        var file = ReadMediLog(1, "80", metadata);

        Assert.Equal(80, Value(file, "weight"));
        Assert.Contains("keine Einheiten", Assert.Single(file.Hints), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "Gewicht")]
    [InlineData(2, "Blutdruck")]
    [InlineData(3, "Tagebuch")]
    [InlineData(4, "Trinken")]
    [InlineData(5, "Blutzucker")]
    [InlineData(6, "Temperatur")]
    [InlineData(7, "Sauerstoffsättigung")]
    [InlineData(8, "Dokument")]
    [InlineData(99, "Notiz")]
    public void MediLog_comments_name_the_kind_of_measurement(int type, string topic)
    {
        var file = Read($"timestamp,comment,type,value1,value2,profile\n2026-07-01 08:00:00,ruhig,{type},,5,a\n");

        Assert.Equal((topic, "ruhig"), file.Notes.Select(n => (n.Topic, n.Text)).Single());
    }

    [Fact]
    public void MediLog_takes_an_emoji_only_from_the_diary() =>
        Assert.Empty(Read("timestamp,comment,type,value1,value2,profile\n2026-07-01 08:00:00,,2,120,😊,a\n").Notes);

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
    public void MediLog_asks_again_for_an_unknown_person() =>
        Assert.Throws<ProfileRequiredException>(() => Importer.Read(
            Zip(null, ("MediLog-Data.csv", "timestamp,type,value1,value2,profile\n2026-07-01 08:00:00,2,120,80,a\n2026-07-01 08:00:00,2,140,90,b\n")),
            null,
            "c",
            Berlin));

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

    [Theory]
    [InlineData("", 183, true)]
    [InlineData("", 184, false)]
    [InlineData("90", 90, true)]
    [InlineData("90", 91, false)]
    [InlineData("30", 60, true)]
    [InlineData("30", 61, false)]
    [InlineData("0", 183, true)]
    [InlineData("viel", 183, true)]
    public void Periodical_counts_cycles_up_to_the_longest_allowed(string maximum, int length, bool counts)
    {
        var start = new DateOnly(2026, 1, 1);
        var option = maximum.Length == 0 ? "" : $$"""{"name":"maximum_cycle_length","value":"{{maximum}}"}""";
        var next = start.AddDays(length).ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        var file = Read(Periodical(option, ("20260101", 1, 1), (next, 1, 1)));

        Assert.Equal(counts, file.Points.SelectMany(p => p.Values).Any(v => v.MetricKey == CycleKeys.Length));
    }

    [Theory]
    [InlineData("20260605", true)]
    [InlineData("20260606", false)]
    [InlineData("20260607", false)]
    public void Periodical_has_no_ovulation_before_the_bleeding_ends(string lastBleeding, bool ovulates)
    {
        var file = Read(Periodical("", ("20260601", 1, 1), (lastBleeding, 2, 1), ("20260621", 1, 1)));

        Assert.Equal((new DateOnly(2026, 6, 1), 20), Single(file, CycleKeys.Length));
        Assert.Equal(ovulates ? ["2026-06-06"] : [], file.Points.Where(p => p.Values.Any(v => v.MetricKey == CycleKeys.Ovulation)).Select(p => $"{p.Day:yyyy-MM-dd}"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("viel")]
    public void Periodical_ignores_an_unusable_luteal_phase(string value) =>
        Assert.Equal(
            (new DateOnly(2026, 6, 15), 15),
            Single(Read(Periodical($$"""{"name":"luteal_length","value":"{{value}}"}""", ("20260601", 1, 1), ("20260630", 1, 1))), CycleKeys.Ovulation));

    [Fact]
    public void Periodical_knows_the_names_of_all_symptoms()
    {
        var symptoms = string.Join(',', Enumerable.Range(1, 23).Select(n => $$"""{"eventdate":"202606{{n:00}}","symptom":"{{n}}"}"""));

        var file = Read($$"""[{"data":[]},{"symptoms":[{{symptoms}}]}]""");

        Assert.Equal(
            [
                "Ereignis: Geschlechtsverkehr", "Symptom: Krämpfe", "Symptom: Rückenschmerzen", "Symptom: Mittelschmerz links",
                "Symptom: Mittelschmerz rechts", "Symptom: Brustschmerzen", "Symptom: Candida", "Symptom: Ausfluss", "Symptom: Starke Blutung",
                "Symptom: Temperaturschwankungen", "Symptom: Pickel", "Symptom: Blähungen", "Symptom: Ohnmacht", "Stimmung: Mürrisch",
                "Symptom: Übelkeit", "Symptom: Heißhunger", "Symptom: Kopfschmerzen oder Migräne", "Ereignis: Pille genommen",
                "Symptom: Zwischenblutung", "Stimmung: Müde", "Stimmung: Energiegeladen", "Stimmung: Traurig", "Stimmung: Gereizt",
            ],
            file.Notes.OrderBy(n => n.LocalTime).Select(n => $"{n.Topic}: {n.Text}"));
    }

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

    /// <summary>Ein Wert ohne Messreihe im Katalog würde gespeichert, aber nirgends angezeigt.</summary>
    private static ImportedFile Read(string content)
    {
        var file = Importer.Read(new MemoryStream(Encoding.UTF8.GetBytes(content)), null, null, Berlin);
        var known = Importer.Catalogs.Single(c => c.Source == file.Source).DataTypes.SelectMany(t => t.Metrics).Select(m => m.Key);
        Assert.Empty(file.Points.SelectMany(p => p.Values).Select(v => v.MetricKey).Except(known));
        return file;
    }

    private static ImportedFile ReadMediLog(int type, string value, string metadata) => Importer.Read(
        Zip(null, ("MediLog-Data.csv", $"timestamp,type,value1,value2,profile\n2026-07-01 08:00:00,{type},{value},,a\n"), ("metadata.json", metadata)),
        null,
        null,
        Berlin);

    private static IEnumerable<(string Metric, double Value)> Sorted(ImportedFile file) =>
        file.Points.SelectMany(p => p.Values).Select(v => (v.MetricKey, v.Value)).OrderBy(v => v.MetricKey, StringComparer.Ordinal);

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
