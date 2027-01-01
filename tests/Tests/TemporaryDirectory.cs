namespace FitbitDataCollector.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    private const int Attempts = 20;

    public string Path { get; } = Directory.CreateTempSubdirectory("fdc-test-").FullName;

    public void Dispose()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (IOException) when (attempt < Attempts)
            {
                // Der Virenscanner hält neue Dateien kurz offen. Eine vergessene Verbindung scheitert auch beim letzten Versuch.
                Thread.Sleep(100);
            }
        }
    }
}
