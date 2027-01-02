using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;

namespace HealthDataCollector.Tests.Classical;

public class ElectrocardiogramTests
{
    private static readonly DateTime Start = new(2026, 6, 15, 8, 0, 0);

    [Fact]
    public void Samples_become_millivolts_over_time()
    {
        var ecg = Read("""
            {"electrocardiogram":{"resultClassification":"NORMAL_SINUS_RHYTHM","beatsPerMinuteAvg":"64","samplingFrequencyHertz":2,
             "millivoltsScalingFactor":1000,"waveformSamples":[0,500,-250],"medicalDeviceInfo":{"deviceModel":"Uhr"}}}
            """);

        Assert.NotNull(ecg);
        Assert.Equal((Start, EcgResult.SinusRhythm, 64, "Uhr", 2), (ecg.Start, ecg.Result, ecg.AverageHeartRate, ecg.Device, ecg.Hertz));
        Assert.Equal([0, 0.5, -0.25], ecg.Millivolts);
        Assert.Equal(1.5, ecg.Seconds);
    }

    [Theory]
    [InlineData("\"millivoltsScalingFactor\":1000,\"waveformSamples\":[1]")]
    [InlineData("\"samplingFrequencyHertz\":250,\"waveformSamples\":[1]")]
    [InlineData("\"samplingFrequencyHertz\":250,\"millivoltsScalingFactor\":0,\"waveformSamples\":[1]")]
    [InlineData("\"samplingFrequencyHertz\":250,\"millivoltsScalingFactor\":1000")]
    public void Without_rate_scale_or_samples_there_is_no_curve(string fields)
    {
        var ecg = Read($$"""{"electrocardiogram":{ {{fields}} } }""");

        Assert.NotNull(ecg);
        Assert.Empty(ecg.Millivolts);
        Assert.Equal(0, ecg.Seconds);
    }

    [Theory]
    [InlineData("ATRIAL_FIBRILLATION", EcgResult.AtrialFibrillation)]
    [InlineData("INCONCLUSIVE", EcgResult.Inconclusive)]
    [InlineData("INCONCLUSIVE_HIGH_HEART_RATE", EcgResult.HighHeartRate)]
    [InlineData("INCONCLUSIVE_LOW_HEART_RATE", EcgResult.LowHeartRate)]
    [InlineData("UNREADABLE", EcgResult.Unreadable)]
    [InlineData("NOT_ANALYZED", EcgResult.NotAnalyzed)]
    [InlineData("RESULT_CLASSIFICATION_UNSPECIFIED", EcgResult.Unknown)]
    [InlineData("ETWAS_NEUES", EcgResult.Unknown)]
    public void Result_keeps_its_meaning(string classification, EcgResult expected) =>
        Assert.Equal(expected, Read($$"""{"electrocardiogram":{"resultClassification":"{{classification}}"} }""")?.Result);

    [Fact]
    public void Other_records_and_garmin_have_no_ecg()
    {
        Assert.Null(Read("{}"));
        Assert.Null(new GarminRecordReader().ReadElectrocardiogram(Stored("{}")));
    }

    private static Electrocardiogram? Read(string json) => new GoogleRecordReader().ReadElectrocardiogram(Stored(json));

    private static StoredRecord Stored(string json) => new("ekg-1", Start, Start, 120, json, HasTrack: false);
}
