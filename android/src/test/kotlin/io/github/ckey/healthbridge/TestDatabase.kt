package io.github.ckey.healthbridge

import androidx.sqlite.driver.bundled.BundledSQLiteDriver
import androidx.sqlite.execSQL
import java.io.File
import java.time.LocalDateTime
import java.time.ZoneOffset

/** Eine Datenbank mit den Tabellen, die auch der Collector anlegt. Alle Zeiten sind Ortszeit in UTC+2. */
class TestDatabase(val file: File, private val isExport: Boolean = true) {
    private val connection = BundledSQLiteDriver().open(file.path)

    init {
        run("CREATE TABLE metric (id INTEGER PRIMARY KEY, key TEXT NOT NULL UNIQUE) STRICT")
        run(
            """
            CREATE TABLE sample (
                metric_id INTEGER NOT NULL, local_ts INTEGER NOT NULL, seq INTEGER NOT NULL, offset_min INTEGER NOT NULL, value REAL NOT NULL,
                PRIMARY KEY (metric_id, local_ts, seq)
            ) STRICT, WITHOUT ROWID
            """,
        )
        run("CREATE TABLE daily (metric_id INTEGER NOT NULL, day TEXT NOT NULL, PRIMARY KEY (metric_id, day)) STRICT, WITHOUT ROWID")
        run("INSERT INTO metric VALUES (1, 'steps'), (2, 'weight')")
        if (isExport) {
            run("CREATE TABLE export_info (source TEXT NOT NULL) STRICT")
            run("INSERT INTO export_info VALUES ('Garmin')")
            run("CREATE TABLE export_sleep (id INTEGER PRIMARY KEY, start_utc INTEGER NOT NULL, end_utc INTEGER NOT NULL, offset_min INTEGER NOT NULL) STRICT")
            run("CREATE TABLE export_sleep_stage (sleep_id INTEGER NOT NULL, start_utc INTEGER NOT NULL, end_utc INTEGER NOT NULL, kind TEXT NOT NULL) STRICT")
            run("CREATE TABLE export_exercise (start_utc INTEGER NOT NULL, end_utc INTEGER NOT NULL, offset_min INTEGER NOT NULL, title TEXT NOT NULL) STRICT")
        }
    }

    /** Wie ab Schema 4: Das Gewicht kommt aus zwei Quellen, gewählt ist die zweite. */
    fun chooseSecondScale() {
        run("CREATE TABLE source_metric (id INTEGER PRIMARY KEY, key TEXT NOT NULL) STRICT")
        run("INSERT INTO source_metric VALUES (1, 'steps'), (2, 'weight'), (3, 'weight')")
        run("DROP TABLE metric")
        run("ALTER TABLE source_metric RENAME TO metric")
        run("CREATE VIEW v_metric AS SELECT id, key FROM metric WHERE id <> 2")
    }

    /** Wie ab Schema 5: Je Tag gilt die ranghöchste Quelle mit Werten. Hier hat die zweite Waage Vorrang. */
    fun mergeSources() {
        run(
            """
            CREATE VIEW v_daily_merged AS
            SELECT m.key AS metric, d.day, max(m.id) AS metric_id FROM daily d JOIN metric m ON m.id = d.metric_id GROUP BY m.key, d.day
            """,
        )
    }

    fun secondWeight(time: String, value: Int) = sample(3, time, value)

    fun steps(time: String, value: Int) = sample(1, time, value)

    fun weight(time: String, value: Int) = sample(2, time, value)

    fun sleep(start: String, end: String) {
        run("INSERT INTO export_sleep VALUES (1, ${utc(start)}, ${utc(end)}, 120)")
        run("INSERT INTO export_sleep_stage VALUES (1, ${utc(start)}, ${utc(end)}, 'Deep')")
    }

    fun exercise(start: String, end: String) = run("INSERT INTO export_exercise VALUES (${utc(start)}, ${utc(end)}, 120, 'Laufen')")

    fun open(): CollectorDatabase {
        connection.close()
        return CollectorDatabase(file)
    }

    private fun sample(metric: Int, time: String, value: Int) {
        run("INSERT INTO sample VALUES ($metric, ${local(time)}, 0, 120, $value.0)")
        run("INSERT OR IGNORE INTO daily VALUES ($metric, '${time.substringBefore('T')}')")
    }

    private fun local(time: String) = LocalDateTime.parse(time).toEpochSecond(ZoneOffset.UTC)

    private fun utc(time: String) = LocalDateTime.parse(time).toEpochSecond(ZoneOffset.ofHours(2))

    private fun run(sql: String) = connection.execSQL(sql)
}
