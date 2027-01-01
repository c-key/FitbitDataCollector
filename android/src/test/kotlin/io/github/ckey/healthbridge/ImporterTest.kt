package io.github.ckey.healthbridge

import androidx.health.connect.client.records.ExerciseSessionRecord
import androidx.health.connect.client.records.Record
import androidx.health.connect.client.records.SleepSessionRecord
import androidx.health.connect.client.records.StepsRecord
import androidx.health.connect.client.records.WeightRecord
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import kotlin.reflect.KClass

class ImporterTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val july = LocalDate.of(2026, 7, 1)
    private val run = Run(Instant.parse("2026-12-01T12:00:00Z"), ZoneId.of("Europe/Berlin"), "Garmin")
    private val store = FakeStore()
    private val progress = mutableListOf<Days>()
    private var pauses = 0

    @Test
    fun `all days arrive, the newest week first`() {
        val database = TestDatabase(folder.newFile())
        for (day in 1..9) {
            database.steps("2026-07-0${day}T08:00:00", day)
        }

        import(database, Days(july, july.plusDays(9)), StepsRecord::class)

        assertEquals(listOf(3L, 4L, 5L, 6L, 7L, 8L, 9L, 1L, 2L), store.records.map { (it as StepsRecord).count })
        assertEquals(listOf(Days(july, july.plusDays(2)), Days(july, july)), progress)
    }

    @Test
    fun `only allowed types are written`() {
        val database = TestDatabase(folder.newFile())
        database.steps("2026-07-01T08:00:00", 5)
        database.weight("2026-07-01T08:00:00", 80)
        database.sleep("2026-07-01T22:00:00", "2026-07-01T23:00:00")

        import(database, Days(july, july.plusDays(1)), StepsRecord::class)

        assertTrue(store.records.single() is StepsRecord)
        assertEquals(listOf(StepsRecord::class), store.deleted)
    }

    @Test
    fun `sums of an earlier import are removed before the new ones arrive`() {
        val database = TestDatabase(folder.newFile())
        database.steps("2026-07-01T08:00:00", 5)
        database.weight("2026-07-01T08:00:00", 80)

        import(database, Days(july, july.plusDays(1)), StepsRecord::class, WeightRecord::class)

        assertEquals(listOf(StepsRecord::class), store.deleted)
        assertEquals(Instant.parse("2026-06-30T22:00:00Z") to Instant.parse("2026-07-01T22:00:00Z"), store.period)
        assertEquals(2, store.records.size)
    }

    @Test
    fun `sums stay when the file has none for the period`() {
        import(TestDatabase(folder.newFile()), Days(july, july.plusDays(1)), StepsRecord::class)

        assertTrue(store.deleted.isEmpty())
    }

    @Test
    fun `sessions of the period are replaced`() {
        val database = TestDatabase(folder.newFile())
        database.sleep("2026-07-01T22:00:00", "2026-07-02T06:00:00")
        database.exercise("2026-07-01T18:00:00", "2026-07-01T19:00:00")

        import(database, Days(july, july.plusDays(1)), SleepSessionRecord::class, ExerciseSessionRecord::class)

        assertEquals(listOf(SleepSessionRecord::class, ExerciseSessionRecord::class), store.deleted)
        assertEquals(2, store.records.size)
    }

    @Test
    fun `a file without sessions leaves those in Health Connect alone`() {
        val database = TestDatabase(folder.newFile(), isExport = false)
        database.steps("2026-07-01T08:00:00", 5)

        import(database, Days(july, july.plusDays(1)), StepsRecord::class, SleepSessionRecord::class)

        assertEquals(listOf(StepsRecord::class), store.deleted)
        assertEquals(1, store.records.size)
    }

    @Test
    fun `a busy Health Connect gets time and nothing is lost`() {
        val database = TestDatabase(folder.newFile())
        database.steps("2026-07-01T08:00:00", 5)
        store.failures = 3

        import(database, Days(july, july.plusDays(1)), StepsRecord::class)

        assertEquals(3, pauses)
        assertEquals(1, store.records.size)
    }

    @Test
    fun `the import gives up after twenty attempts and keeps its place`() {
        val database = TestDatabase(folder.newFile())
        database.steps("2026-07-01T08:00:00", 5)
        store.failures = Int.MAX_VALUE

        assertThrows(IllegalStateException::class.java) { import(database, Days(july, july.plusDays(1)), StepsRecord::class) }

        assertEquals(19, pauses)
        assertTrue(progress.isEmpty())
    }

    @Test
    fun `later imports repeat thirty days`() {
        val available = Days(LocalDate.of(2024, 1, 1), LocalDate.of(2026, 8, 1))

        assertEquals(available, Importer.missingDays(available, null))
        assertEquals(Days(july, available.end), Importer.missingDays(available, Days(available.first, LocalDate.of(2026, 7, 31))))
        assertEquals(Days(LocalDate.of(2026, 7, 2), available.end), Importer.missingDays(available, Days(available.first, LocalDate.of(2026, 9, 1))))
    }

    @Test
    fun `history loaded in the meantime is imported as well`() {
        val available = Days(LocalDate.of(2024, 1, 1), LocalDate.of(2026, 8, 1))

        assertEquals(available, Importer.missingDays(available, Days(LocalDate.of(2025, 1, 1), available.end)))
    }

    private fun import(database: TestDatabase, days: Days, vararg allowed: KClass<out Record>) = runBlocking {
        database.open().use { Importer(it, store, allowed.toSet(), run) { pauses++ }.import(days) { left -> progress += left } }
    }

    private class FakeStore : HealthStore {
        val records = mutableListOf<Record>()
        val deleted = mutableListOf<KClass<out Record>>()
        var period: Pair<Instant, Instant>? = null
        var failures = 0

        override suspend fun insert(records: List<Record>) {
            if (failures > 0) {
                failures--
                throw IllegalStateException()
            }

            this.records += records
        }

        override suspend fun delete(type: KClass<out Record>, from: Instant, until: Instant) {
            deleted += type
            period = from to until
        }
    }
}
