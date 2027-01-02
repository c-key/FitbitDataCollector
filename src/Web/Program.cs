using System.Text.Json.Serialization;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;
using HealthDataCollector.Import;
using HealthDataCollector.Web;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);
// ASP.NET liest User Secrets sonst nur in der Entwicklungsumgebung. Umgebung und Befehlszeile behalten Vorrang.
builder.Configuration
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args)
    .AddKeyPerFile("/run/secrets", optional: true);

var options = builder.Configuration.GetSection("Collector").Get<CollectorOptions>() ?? new CollectorOptions();
options.Validate();
var google = builder.Configuration.GetSection("Google").Get<GoogleOptions>() ?? new GoogleOptions();
var dataDirectory = options.ResolvedDataDirectory;
PrivateDirectory.Ensure(dataDirectory);
PrivateDirectory.Ensure(options.ResolvedKeysDirectory);

var services = builder.Services;
services.AddSingleton(TimeProvider.System);
services.AddSingleton(options);
services.AddSingleton(google);
var importer = new HealthFileImporter(HealthFileImporter.BuiltIn);
services.AddSingleton(importer);
// Eine falsche Angabe in der Konfiguration soll den Start abbrechen, nicht erst ein Diagramm.
services.AddSingleton(new ChartLimits(
    options,
    GoogleHealthSource.Catalog.Concat(GarminHealthSource.Catalog).Concat(importer.Catalogs.SelectMany(c => c.DataTypes)).SelectMany(t => t.Metrics),
    TimeProvider.System));

var protection = services.AddDataProtection()
    .SetApplicationName("HealthDataCollector")
    .PersistKeysToFileSystem(new DirectoryInfo(options.ResolvedKeysDirectory));
if (OperatingSystem.IsWindows())
{
    protection.ProtectKeysWithDpapi();
}

services.AddHttpClient("google", http => http.Timeout = TimeSpan.FromSeconds(100));
services.AddSingleton(s => new GoogleOAuthClient(CreateHttpClient(s), google, s.GetRequiredService<TimeProvider>()));
services.AddSingleton(s => new GoogleIdentityClient(CreateHttpClient(s)));
services.AddHttpClient("garmin", http => http.Timeout = TimeSpan.FromSeconds(100));
services.AddSingleton(s => new GarminLoginClient(
    s.GetRequiredService<IHttpClientFactory>().CreateClient("garmin"), s.GetRequiredService<TimeProvider>()));

// Quelle, Datenbank und Abruf entstehen je Konto in der AccountFactory.
services.AddSingleton<AccountFactory>();
services.AddSingleton<AccountRegistry>();
services.AddSingleton<AccountAccess>();
services.AddHostedService(s => s.GetRequiredService<AccountRegistry>());

services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
});
services.AddAccessControl(options);

var app = builder.Build();
app.UseSecurityHeaders();
app.UseLocalOnlyWithoutPassword(options);
app.UseSameOriginForChanges();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapLogin();
app.MapGoogle();
app.MapGarmin();
app.MapAccounts();
app.MapData();
app.MapDatabase();
app.MapImport();
app.MapSettings();
app.MapFields();
app.MapReport();
app.MapTheme(options);

await app.RunAsync();

// Singletons halten ihren HttpClient dauerhaft, deshalb erneuert der Handler seine Verbindungen selbst.
static HttpClient CreateHttpClient(IServiceProvider services) =>
    services.GetRequiredService<IHttpClientFactory>().CreateClient("google");
