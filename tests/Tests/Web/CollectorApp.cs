using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace HealthDataCollector.Tests.Web;

/// <summary>Die ganze Anwendung mit eigenem Datenordner. Nur Google und Garmin sind nachgestellt.</summary>
internal sealed class CollectorApp(IPAddress localAddress, params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
{
    public const string Password = "ein-langes-passwort";

    private readonly TemporaryDirectory _directory = new();

    public StubHttp Google { get; } = new();

    public StubHttp Garmin { get; } = new();

    public string DataDirectory => Path.Combine(_directory.Path, "data");

    public static CollectorApp Local(params (string Key, string Value)[] settings) => new(IPAddress.Loopback, settings);

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("http://localhost"),
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Collector:DataDirectory", DataDirectory);
        builder.UseSetting("Logging:LogLevel:Default", "None");
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "None");
        // Sonst bliebe von einem unerwarteten Fehler nur der Status 500 übrig.
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore.Diagnostics", "Error");
        // Ohne Tage zum Abrufen nimmt ein Lauf im Hintergrund den Tests keine vorbereiteten Antworten weg.
        builder.UseSetting("Collector:HistoryStart", "2100-01-01");
        builder.UseSetting("Google:ClientId", "client");
        builder.UseSetting("Google:ClientSecret", "secret");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.AddHttpClient("google").ConfigurePrimaryHttpMessageHandler(() => Google);
            services.AddHttpClient("garmin").ConfigurePrimaryHttpMessageHandler(() => Garmin);
            services.AddSingleton<IStartupFilter>(new LocalAddressFilter(localAddress));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _directory.Dispose();
        }
    }

    /// <summary>Der Testserver kennt keine Netzwerkadressen.</summary>
    private sealed class LocalAddressFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                context.Connection.LocalIpAddress = address;
                return following(context);
            });
            next(app);
        };
    }
}
