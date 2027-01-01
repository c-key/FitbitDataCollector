package io.github.ckey.healthbridge

import androidx.sqlite.SQLiteConnection
import androidx.sqlite.SQLiteStatement
import androidx.sqlite.driver.bundled.BundledSQLiteDriver
import java.io.File
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.ZoneOffset

/** Zeitraum mit [end] als erstem Tag danach. */
data class Days(val first: LocalDate, val end: LocalDate)

/**
 * Liest die Datenbank des Collectors.
 * SQLite kommt mit der App, denn die Tabellen brauchen Version 3.37, und die hat Android erst seit Version 14.
 */
class CollectorDatabase(file: File) : AutoCloseable {
    private val connection: SQLiteConnection

    /** Messreihen mit ihrer Nummer in der Datenbank. */
    private val metrics: Map<String, Long>

    /** Ab Schema 5 gilt je Tag die ranghöchste Quelle mit Werten, so wie in den Diagrammen des Collectors. */
    private val mergesSources: Boolean

    /** Nur der Export des Collectors enthält Schlaf und Training lesbar, eine kopierte health.db nicht. */
    val hasSessions: Boolean

    /** Quelle der Daten, unbekannt bei einer kopierten health.db. */
    val source: String?

    init {
        var opened: SQLiteConnection? = null
        try {
            opened = BundledSQLiteDriver().open(file.path)
            connection = opened
            // Seit Schema 4 kann eine Messreihe mehrere Quellen haben. Die Sicht nennt nur die gewählte.
            val hasSources = has("v_metric")
            mergesSources = has("v_daily_merged")
            metrics = query("SELECT key, id FROM ${if (hasSources) "v_metric" else "metric"}") { it.getText(0) to it.getLong(1) }.toMap()
            hasSessions = has("export_info")
            source = if (hasSessions) query("SELECT source FROM export_info") { it.getText(0) }.firstOrNull() else null
        } catch (e: RuntimeException) {
            opened?.close()
            throw UnreadableFileException(e)
        }
    }

    /** @return null bei einer leeren Datenbank. */
    fun days(): Days? {
        val sessions = if (hasSessions) {
            """
            UNION ALL SELECT date(start_utc + offset_min * 60, 'unixepoch') FROM export_sleep
            UNION ALL SELECT date(start_utc + offset_min * 60, 'unixepoch') FROM export_exercise
            """
        } else {
            ""
        }
        return query("SELECT min(day), max(day) FROM (SELECT day FROM daily $sessions)") {
            if (it.isNull(0)) null else Days(LocalDate.parse(it.getText(0)), LocalDate.parse(it.getText(1)).plusDays(1))
        }.single()
    }

    fun measurements(metric: String, day: LocalDate): List<Measurement> {
        val chosen = metrics[metric] ?: return emptyList()
        val id = if (mergesSources) {
            query(
                "SELECT metric_id FROM v_daily_merged WHERE metric = (SELECT key FROM metric WHERE id = ?) AND day = date(?, 'unixepoch')",
                chosen,
                day.atStartOfDay().toEpochSecond(ZoneOffset.UTC),
            ) { it.getLong(0) }.singleOrNull() ?: return emptyList()
        } else {
            chosen
        }
        // local_ts zählt Sekunden in Ortszeit, als läge der Ort in UTC.
        return query(
            "SELECT local_ts, offset_min, value FROM sample WHERE metric_id = ? AND local_ts >= ? AND local_ts < ? ORDER BY local_ts, seq",
            id,
            day.atStartOfDay().toEpochSecond(ZoneOffset.UTC),
            day.plusDays(1).atStartOfDay().toEpochSecond(ZoneOffset.UTC),
        ) { Measurement(LocalDateTime.ofEpochSecond(it.getLong(0), 0, ZoneOffset.UTC).atOffset(it.offset(1)), it.getDouble(2)) }
    }

    /** Schlaf, der in diesem Zeitraum beginnt. */
    fun sleep(from: Instant, until: Instant): List<Sleep> =
        query(
            "SELECT id, start_utc, end_utc, offset_min FROM export_sleep WHERE start_utc >= ? AND start_utc < ? ORDER BY start_utc",
            from.epochSecond,
            until.epochSecond,
        ) { Sleep(it.instant(1), it.instant(2), it.offset(3), stages(it.getLong(0))) }

    /** Training, das in diesem Zeitraum beginnt. */
    fun exercises(from: Instant, until: Instant): List<Exercise> =
        query(
            "SELECT start_utc, end_utc, offset_min, title FROM export_exercise WHERE start_utc >= ? AND start_utc < ? ORDER BY start_utc",
            from.epochSecond,
            until.epochSecond,
        ) { Exercise(it.instant(0), it.instant(1), it.offset(2), it.getText(3)) }

    override fun close() = connection.close()

    private fun stages(sleep: Long): List<SleepStage> =
        query("SELECT start_utc, end_utc, kind FROM export_sleep_stage WHERE sleep_id = ?", sleep) {
            SleepStage(it.instant(0), it.instant(1), it.getText(2))
        }

    private fun has(name: String) = query("SELECT 1 FROM sqlite_schema WHERE name = '$name'") { true }.isNotEmpty()

    private fun <T> query(sql: String, vararg values: Long, read: (SQLiteStatement) -> T): List<T> {
        val statement = connection.prepare(sql)
        try {
            values.forEachIndexed { i, value -> statement.bindLong(i + 1, value) }
            return buildList {
                while (statement.step()) {
                    add(read(statement))
                }
            }
        } finally {
            statement.close()
        }
    }

    private fun SQLiteStatement.instant(column: Int): Instant = Instant.ofEpochSecond(getLong(column))

    private fun SQLiteStatement.offset(column: Int): ZoneOffset = ZoneOffset.ofTotalSeconds(getLong(column).toInt() * 60)
}
