namespace HealthDataCollector.Sqlite;

/// <param name="UnusedBytes">Platz ganzer freier Seiten. SQLite füllt sie mit neuen Daten, die Datei schrumpft nicht von selbst.</param>
/// <param name="Sessions">Schlaf und Training.</param>
public sealed record StorageState(long Bytes, long UnusedBytes, long Sessions, IReadOnlyList<MetricStorage> Metrics);

/// <param name="Days">Anzahl Tage mit mindestens einem Wert.</param>
public sealed record MetricStorage(string Key, string Label, string Group, string Source, DateOnly FirstDay, DateOnly LastDay, long Days, long Values);

/// <param name="Problem">null, wenn die Datei in Ordnung ist.</param>
/// <param name="CompactBytes">Größe nach dem Aufräumen.</param>
public sealed record StorageCheck(string? Problem, long Bytes, long CompactBytes);

/// <summary>Zustand der Datenbankdatei ansehen, prüfen und aufräumen.</summary>
public sealed class DatabaseMaintenance(HealthDatabase database)
{
    public StorageState Inspect()
    {
        using var connection = database.Open();
        var pageSize = connection.Scalar<long>("PRAGMA page_size");
        return new StorageState(
            connection.Scalar<long>("PRAGMA page_count") * pageSize,
            connection.Scalar<long>("PRAGMA freelist_count") * pageSize,
            connection.Scalar<long>("SELECT count(*) FROM record"),
            // daily kennt die Anzahl je Tag schon, sample zu zählen dauert bei Jahren an Pulswerten Sekunden.
            connection.Query(
                """
                SELECT m.key, m.label, m.group_name, min(d.day), max(d.day), count(*), sum(d.n), m.source
                FROM daily d JOIN metric m ON m.id = d.metric_id
                GROUP BY m.id ORDER BY sum(d.n) DESC, m.id
                """,
                r => new MetricStorage(
                    r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(7), r.GetString(3).ToDay(), r.GetString(4).ToDay(), r.GetInt64(5), r.GetInt64(6))));
    }

    /// <summary>
    /// Misst mit einer kompakten Kopie, was das Aufräumen bringt. Wie voll die Seiten sind,
    /// verrät SQLite sonst nur über dbstat, und das fehlt in der mitgelieferten Bibliothek.
    /// </summary>
    /// <param name="temporaryPath">Darf noch nicht existieren, der Aufrufer löscht die Datei.</param>
    public StorageCheck Check(string temporaryPath)
    {
        using var connection = database.Open();
        var bytes = connection.Scalar<long>("PRAGMA page_count") * connection.Scalar<long>("PRAGMA page_size");
        if (connection.Scalar<string>("PRAGMA quick_check(1)") is var result and not "ok")
        {
            return new StorageCheck(result ?? "keine Antwort", bytes, bytes);
        }

        connection.Execute("VACUUM INTO $path", null, ("$path", temporaryPath));
        return new StorageCheck(null, bytes, new FileInfo(temporaryPath).Length);
    }

    /// <summary>Schreibt eine vollständige Kopie, auch während ein Abruf läuft.</summary>
    /// <param name="path">Darf noch nicht existieren.</param>
    /// <exception cref="InvalidDataException">Die Datenbank ist beschädigt. Eine Kopie davon würde nur gute Sicherungen verdrängen.</exception>
    public void CopyTo(string path)
    {
        using var connection = database.Open();
        if (connection.Scalar<string>("PRAGMA quick_check(1)") is var result and not "ok")
        {
            throw new InvalidDataException($"Die Datenbank ist beschädigt: {result ?? "keine Antwort"}");
        }

        connection.Execute("VACUUM INTO $path", null, ("$path", path));
    }

    /// <summary>false bei einer frisch angelegten Datenbank.</summary>
    public bool HasData()
    {
        using var connection = database.Open();
        return connection.Scalar<long>("SELECT EXISTS (SELECT 1 FROM daily) OR EXISTS (SELECT 1 FROM record) OR EXISTS (SELECT 1 FROM note)") != 0;
    }

    /// <summary>Schreibt die Datei ohne Lücken neu. Das braucht vorübergehend bis zum Doppelten ihrer Größe als freien Platz.</summary>
    public void Compact()
    {
        using var connection = database.Open();
        connection.Execute("VACUUM");
        connection.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
    }
}
