namespace HealthDataCollector.Web;

internal static class DiskSpace
{
    /// <returns>null, wenn das Betriebssystem den freien Platz nicht nennt, zum Beispiel bei Netzwerkpfaden unter Windows.</returns>
    public static long? Free(string directory)
    {
        try
        {
            return new DriveInfo(Path.GetFullPath(directory)).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
