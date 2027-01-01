using System.Reflection;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;
using HealthDataCollector.Http;
using HealthDataCollector.Import;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Tests.Architecture;

/// <summary>Hält die Richtung der Abhängigkeiten fest: Adapter kennen den Kern, nie umgekehrt und nie einander.</summary>
public class DependencyTests
{
    private static readonly Assembly Core = typeof(SyncService).Assembly;
    private static readonly Assembly Google = typeof(GoogleHealthSource).Assembly;
    private static readonly Assembly Garmin = typeof(GarminHealthSource).Assembly;
    private static readonly Assembly Http = typeof(HealthApiClient).Assembly;
    private static readonly Assembly Import = typeof(HealthFileImporter).Assembly;
    private static readonly Assembly Sqlite = typeof(HealthDatabase).Assembly;

    [Fact]
    public void Core_uses_only_the_base_class_library() =>
        Assert.All(References(Core), name => Assert.StartsWith("System.", name, StringComparison.Ordinal));

    [Fact]
    public void Core_does_no_io_itself()
    {
        // HttpRequestException ist als Zeichen für „kein Netz“ erlaubt, HttpClient nicht.
        string[] forbidden = ["System.Net.Http.HttpClient", "System.IO.File", "System.IO.FileStream"];
        var used = Core.GetTypes()
            .SelectMany(t => t.GetFields(All).Select(f => f.FieldType)
                .Concat(t.GetConstructors(All).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType))
                .Concat(t.GetMethods(All).SelectMany(m => m.GetParameters()).Select(p => p.ParameterType)))
            .Select(t => t.FullName);

        Assert.Empty(used.Intersect(forbidden));
    }

    [Fact]
    public void Adapters_do_not_know_each_other_or_the_host()
    {
        string[] coreAndHttp = [Core.GetName().Name!, Http.GetName().Name!];
        Assert.Equal(coreAndHttp, References(Google).Where(IsOwn).Order());
        Assert.Equal(coreAndHttp, References(Garmin).Where(IsOwn).Order());
        Assert.Equal([Core.GetName().Name], References(Http).Where(IsOwn));
        Assert.Equal([Core.GetName().Name], References(Import).Where(IsOwn));
        Assert.Equal([Core.GetName().Name], References(Sqlite).Where(IsOwn));
    }

    [Fact]
    public void Domain_does_not_use_ports_or_use_cases()
    {
        var domain = Core.GetTypes().Where(t => t.Namespace == "HealthDataCollector.Core.Domain");
        var used = domain.SelectMany(t => t.GetProperties(All).Select(p => p.PropertyType)
            .Concat(t.GetMethods(All).SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType))));

        Assert.DoesNotContain(used, t => t.Namespace is "HealthDataCollector.Core.Ports" or "HealthDataCollector.Core.Application");
    }

    [Fact]
    public void Write_side_and_read_side_are_separate_classes()
    {
        var types = Sqlite.GetTypes().Where(t => t.IsClass).ToList();

        Assert.DoesNotContain(types, t => t.IsAssignableTo(typeof(IHealthArchive)) && t.IsAssignableTo(typeof(IHealthQueries)));
    }

    private const BindingFlags All =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static IEnumerable<string> References(Assembly assembly) => assembly.GetReferencedAssemblies().Select(a => a.Name!);

    private static bool IsOwn(string name) => name.StartsWith("HealthDataCollector", StringComparison.Ordinal);
}
