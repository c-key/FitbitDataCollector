using HealthDataCollector.Web;

namespace HealthDataCollector.Tests.Web;

public class ThemeTests
{
    [Fact]
    public async Task Colors_are_available_before_the_login()
    {
        await using var app = CollectorApp.Local(
            ("Collector:Password", CollectorApp.Password), ("Collector:Theme:Light:buttonText", "#112233"), ("Collector:Theme:Light:irregularRhythm", "#445566"), ("Collector:Theme:Dark:accent", "#abcdef"));
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync("/theme.css", TestContext.Current.CancellationToken);

        Assert.Equal("text/css", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            """
            @media (prefers-color-scheme: light) { :root { --button-text: #112233; --irregular-rhythm: #445566; } }
            @media (prefers-color-scheme: dark) { :root { --accent: #abcdef; --line: #abcdef; --button: #abcdef; --band: #abcdef33; } }

            """,
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Without_settings_nothing_changes() => Assert.Equal("", Theme.CreateCss(new ThemeOptions()));

    [Theory]
    [InlineData("accent", "red; } body { display: none")]
    [InlineData("accent", "#0f766e\n")]
    [InlineData("accent", "")]
    [InlineData("akzent", "#0f766e")]
    public void Mistakes_are_named(string name, string color)
    {
        var theme = new ThemeOptions { Light = { [name] = color } };

        Assert.Contains(name, Assert.Throws<InvalidOperationException>(() => Theme.CreateCss(theme)).Message, StringComparison.Ordinal);
    }
}
