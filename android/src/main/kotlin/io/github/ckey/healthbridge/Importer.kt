package io.github.ckey.healthbridge

import android.os.RemoteException
import androidx.health.connect.client.records.ExerciseSessionRecord
import androidx.health.connect.client.records.Record
import androidx.health.connect.client.records.SleepSessionRecord
import kotlinx.coroutines.CancellationException
import java.io.IOException
import java.time.Instant
import java.time.LocalDate
import kotlin.reflect.KClass

/** Der Teil von Health Connect, den die App braucht. */
interface HealthStore {
    suspend fun insert(records: List<Record>)

    /** Löscht nur, was diese App geschrieben hat. */
    suspend fun delete(type: KClass<out Record>, from: Instant, until: Instant)
}

/**
 * Schreibt Tage aus der Datenbank in Health Connect, die neuesten zuerst.
 * @param allowed Datentypen, für die es eine Freigabe gibt.
 * @param pause Wartet, wenn Health Connect gerade nichts mehr annimmt.
 */
class Importer(
    private val database: CollectorDatabase,
    private val store: HealthStore,
    private val allowed: Set<KClass<out Record>>,
    private val run: Run,
    private val pause: suspend () -> Unit,
) {
    private val buffer = mutableListOf<Record>()

    /** @param onProgress Bekommt nach jedem Abschnitt die Tage, die noch fehlen. */
    suspend fun import(days: Days, onProgress: (Days) -> Unit) {
        val metrics = METRICS.filterValues { it.type in allowed }
        var end = days.end
        while (end > days.first) {
            val start = maxOf(end.minusDays(DAYS_PER_STEP), days.first)
            val step = generateSequence(start) { it.plusDays(1) }.takeWhile { it < end }.toList()
            for ((key, mapping) in metrics) {
                val records = step.flatMap { mapping.toRecords(database.measurements(key, it), run) }
                if (mapping.changesPace && records.isNotEmpty()) {
                    patiently { store.delete(mapping.type, startOf(start), startOf(end)) }
                }

                write(records)
            }

            replaceSessions(start, end)
            flush()
            end = start
            onProgress(Days(days.first, end))
        }
    }

    /** Die Quellen verschieben den Beginn von Schlaf und Training nachträglich. Ohne Löschen stünde die Sitzung doppelt da. */
    private suspend fun replaceSessions(start: LocalDate, end: LocalDate) {
        if (!database.hasSessions) {
            return
        }

        val from = startOf(start)
        val until = startOf(end)
        if (SleepSessionRecord::class in allowed) {
            patiently { store.delete(SleepSessionRecord::class, from, until) }
            write(database.sleep(from, until).mapNotNull { it.toRecord(run) })
        }

        if (ExerciseSessionRecord::class in allowed) {
            patiently { store.delete(ExerciseSessionRecord::class, from, until) }
            write(database.exercises(from, until).mapNotNull { it.toRecord(run) })
        }
    }

    private fun startOf(day: LocalDate): Instant = day.atStartOfDay(run.zone).toInstant()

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
            val records = buffer.toList()
            patiently { store.insert(records) }
            buffer.clear()
        }
    }

    /** Health Connect nimmt je App 35 MB und 1000 Aufrufe in 15 Minuten an und lehnt dann ab, bis wieder etwas frei ist. */
    private suspend fun patiently(action: suspend () -> Unit) {
        var attempt = 1
        while (true) {
            try {
                return action()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                val mayPass = e is RemoteException || e is IllegalStateException || e is IOException
                if (!mayPass || attempt == MAX_ATTEMPTS) {
                    throw e
                }
            }

            attempt++
            pause()
        }
    }

    companion object {
        private const val MAX_RECORDS = 1000
        private const val DAYS_PER_STEP = 7L

        /** Bei einer Minute Pause deckt das die 15 Minuten ab, nach denen Health Connect wieder alles annimmt. */
        private const val MAX_ATTEMPTS = 20

        /** So viele Tage kommen noch einmal, weil die Uhr Werte nachliefert. */
        private const val REPEATED_DAYS = 30L

        /** @param imported Was frühere Importe schon übertragen haben. */
        fun missingDays(available: Days, imported: Days?): Days =
            if (imported == null || available.first < imported.first) {
                available
            } else {
                Days(maxOf(available.first, minOf(imported.end, available.end).minusDays(REPEATED_DAYS)), available.end)
            }
    }
}
