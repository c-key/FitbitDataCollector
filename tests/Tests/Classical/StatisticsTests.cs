using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Tests.Classical;

public class StatisticsTests
{
    [Theory]
    [InlineData("3 1 2", 2)]
    [InlineData("4 1 3 2", 2.5)]
    public void Median_is_the_middle_value(string values, double expected) =>
        Assert.Equal(expected, Statistics.Median(Parse(values)));

    [Fact]
    public void Spread_ignores_a_single_outlier()
    {
        // Median 3, Abstände 2 1 0 1 97, deren Median 1
        Assert.Equal(1.4826, Statistics.Spread(Parse("1 2 3 4 100")), 4);
        Assert.Equal(0, Statistics.Spread(Parse("5 5 5 9")));
    }

    [Fact]
    public void Standard_deviation_divides_by_one_less_than_the_count() =>
        Assert.Equal(2.1381, Statistics.StandardDeviation(Parse("2 4 4 4 5 5 7 9")), 4);

    [Theory]
    [InlineData("1 2 3 4 5", "2 1 4 3 5", 0.8)]
    [InlineData("1 2 3", "10 100 1000", 1.0)]
    [InlineData("1 2 3", "9 4 1", -1.0)]
    [InlineData("1 2 2 3", "1 2 3 4", 0.9487)]
    [InlineData("1 2 3", "7 7 7", null)]
    [InlineData("7 7 7", "1 2 3", null)]
    public void Correlation_compares_ranks(string first, string second, double? expected)
    {
        var correlation = Statistics.Correlate(Parse(first), Parse(second));

        Assert.Equal(expected, correlation is { } value ? Math.Round(value, 4) : null);
    }

    [Theory]
    [InlineData(0, 30, 1)]
    [InlineData(0.5, 30, 0.0056)]
    [InlineData(-0.5, 30, 0.0056)]
    [InlineData(1, 30, 0)]
    public void Chance_falls_with_strength(double correlation, int pairs, double expected) =>
        Assert.Equal(expected, Statistics.ChanceOf(correlation, pairs), 4);

    [Theory]
    [InlineData("0.5 0.03 0.001 0.02", 0.03)]
    [InlineData("0.03 0.04", 0.04)]
    [InlineData("0.03 0.06", 0)]
    [InlineData("", 0)]
    public void Threshold_gets_stricter_with_more_tests(string chances, double expected) =>
        Assert.Equal(expected, Statistics.ThresholdFor(Parse(chances), 0.05));

    private static double[] Parse(string values) =>
        [.. values.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture))];
}
