package io.github.ckey.healthbridge

import androidx.health.connect.client.HealthConnectClient
import androidx.health.connect.client.permission.HealthPermission
import androidx.health.connect.client.records.ExerciseSessionRecord
import androidx.health.connect.client.records.Record
import androidx.health.connect.client.records.SleepSessionRecord
import androidx.health.connect.client.time.TimeRangeFilter
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import kotlin.reflect.KClass

class AccountMissingException : Exception()

class PermissionsMissingException : Exception()

/** Überträgt die Tage, die in Health Connect noch fehlen, vom Collector dorthin. */
class Transfer(private val collector: CollectorClient, private val health: HealthConnectClient, private val settings: Settings) {
    private val buffer = mutableListOf<Record>()
    private var count = 0

    /** @return Anzahl der geschriebenen Einträge. */
    suspend fun run(): Int {
        val granted = health.permissionController.getGrantedPermissions()
        if (PERMISSIONS.none { it in granted }) {
            throw PermissionsMissingException()
        }

        val account = collector.findAccount(settings.account) ?: throw AccountMissingException()
        val zone = ZoneId.systemDefault()
        val run = Run(Instant.now(), zone, account.source)
        val available = collector.metrics(account)
        val metrics = METRICS.filter { (key, mapping) -> key in available && writePermission(mapping.type) in granted }
        val end = LocalDate.now(zone).plusDays(1)

        // Nach jedem Abschnitt merkt sich die App den Stand, denn Android beendet Hintergrundläufe nach zehn Minuten.
        var from = firstDay(settings.lastDay, end)
        while (from < end) {
            val until = minOf(from.plusDays(DAYS_PER_STEP), end)
            for ((key, mapping) in metrics) {
                collector.forEachDay(account, key, from, until) { day -> write(mapping.toRecords(day, run)) }
            }

            if (writePermission(SleepSessionRecord::class) in granted) {
                replace(SleepSessionRecord::class, from, until, zone, collector.sleep(account, from, until).mapNotNull { it.toRecord(run) })
            }

            if (writePermission(ExerciseSessionRecord::class) in granted) {
                replace(ExerciseSessionRecord::class, from, until, zone, collector.exercises(account, from, until).mapNotNull { it.toRecord(run) })
            }

            flush()
            settings.lastDay = until.minusDays(1)
            from = until
        }

        return count
    }

    /** Die Quellen verschieben den Beginn von Schlaf und Training nachträglich. Ohne Löschen stünde die Sitzung doppelt da. */
    private suspend fun replace(type: KClass<out Record>, from: LocalDate, until: LocalDate, zone: ZoneId, records: List<Record>) {
        // Health Connect löscht dabei nur, was diese App geschrieben hat.
        health.deleteRecords(type, TimeRangeFilter.between(from.atStartOfDay(zone).toInstant(), until.atStartOfDay(zone).toInstant()))
        write(records)
    }

    private suspend fun write(records: List<Record>) {
        for (record in records) {
            buffer += record
            if (buffer.size == MAX_RECORDS) {
                flush()
            }
        }
    }

    private suspend fun flush() {
        if (buffer.isNotEmpty()) {
            health.insertRecords(buffer.toList())
            count += buffer.size
            buffer.clear()
        }
    }

    companion object {
        private const val MAX_RECORDS = 1000
        private const val DAYS_PER_STEP = 7L
        private const val FIRST_DAYS = 30L

        /** So viele Tage kommen noch einmal, weil die Uhr Werte nachliefert. */
        private const val REPEATED_DAYS = 7L

        val PERMISSIONS: Set<String> =
            (METRICS.values.map { it.type } + SleepSessionRecord::class + ExerciseSessionRecord::class).map(::writePermission).toSet()

        internal fun firstDay(lastDay: LocalDate?, end: LocalDate): LocalDate =
            lastDay?.minusDays(REPEATED_DAYS)?.coerceAtMost(end.minusDays(1)) ?: end.minusDays(FIRST_DAYS)

        private fun writePermission(type: KClass<out Record>) = HealthPermission.getWritePermission(type)
    }
}
