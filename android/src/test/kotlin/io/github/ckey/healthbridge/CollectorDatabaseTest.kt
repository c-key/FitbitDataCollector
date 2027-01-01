package io.github.ckey.healthbridge

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.time.Instant
import java.time.LocalDate
import java.time.OffsetDateTime
import java.time.ZoneOffset

class CollectorDatabaseTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val day = LocalDate.of(2026, 7, 1)

    @Test
    fun `values belong to the local day`() {
        val database = create()
        database.steps("2026-06-30T23:59:59", 1)
        database.steps("2026-07-01T00:00:00", 2)
        database.steps("2026-07-01T23:59:59", 3)
        database.steps("2026-07-02T00:00:00", 4)
        database.weight("2026-07-01T08:00:00", 80)

        val measurements = database.open().use { it.measurements("steps", day) }

        assertEquals(listOf(2.0, 3.0), measurements.map { it.value })
        assertEquals(OffsetDateTime.parse("2026-07-01T00:00:00+02:00"), measurements[0].time)
    }

    @Test
    fun `only the chosen source counts`() {
        val database = create()
        database.chooseSecondScale()
        database.weight("2026-07-01T08:00:00", 80)
        database.secondWeight("2026-07-01T08:05:00", 79)

        assertEquals(listOf(79.0), database.open().use { it.measurements("weight", day) }.map { it.value })
    }

    @Test
    fun `another source fills the days without values`() {
        val database = create()
        database.chooseSecondScale()
        database.mergeSources()
        database.weight("2026-07-01T08:00:00", 80)
        database.secondWeight("2026-07-01T08:05:00", 79)
        database.weight("2026-07-02T08:00:00", 81)

        database.open().use {
            assertEquals(listOf(79.0), it.measurements("weight", day).map { m -> m.value })
            assertEquals(listOf(81.0), it.measurements("weight", day.plusDays(1)).map { m -> m.value })
            assertTrue(it.measurements("weight", day.plusDays(2)).isEmpty())
        }
    }

    @Test
    fun `a metric the collector does not know has no values`() {
        create().open().use { assertTrue(it.measurements("vo2_max", day).isEmpty()) }
    }

    @Test
    fun `sessions are found by their start`() {
        val database = create()
        database.sleep("2026-07-01T23:00:00", "2026-07-02T07:00:00")
        database.exercise("2026-07-01T18:00:00", "2026-07-01T19:00:00")
        val from = Instant.parse("2026-07-01T16:00:00Z")
        val start = Instant.parse("2026-07-01T21:00:00Z")

        database.open().use {
            val stage = SleepStage(start, start.plusSeconds(28_800), "Deep")
            assertEquals(listOf(Sleep(start, stage.end, ZoneOffset.ofHours(2), listOf(stage))), it.sleep(from, start.plusSeconds(1)))
            assertEquals(listOf("Laufen"), it.exercises(from, start).map { exercise -> exercise.title })
            assertTrue(it.sleep(from, start).isEmpty())
            assertTrue(it.exercises(from.plusSeconds(1), start).isEmpty())
        }
    }

    @Test
    fun `days span values and sessions`() {
        val database = create()
        database.steps("2026-07-01T08:00:00", 1)
        database.steps("2026-07-03T08:00:00", 1)
        database.sleep("2026-06-30T23:00:00", "2026-07-01T07:00:00")

        database.open().use { assertEquals(Days(LocalDate.of(2026, 6, 30), LocalDate.of(2026, 7, 4)), it.days()) }
    }

    @Test
    fun `an empty database has no days`() {
        create().open().use { assertNull(it.days()) }
    }

    @Test
    fun `a copied health db works without sessions`() {
        val database = TestDatabase(folder.newFile(), isExport = false)
        database.steps("2026-07-01T08:00:00", 1)

        database.open().use {
            assertFalse(it.hasSessions)
            assertNull(it.source)
            assertEquals(Days(day, day.plusDays(1)), it.days())
        }
    }

    @Test
    fun `other files are refused`() {
        val text = folder.newFile().apply { writeText("SQLite format 3\u0000, aber kaputt".repeat(50)) }

        assertThrows(UnreadableFileException::class.java) { CollectorDatabase(text) }
        assertThrows(UnreadableFileException::class.java) { CollectorDatabase(folder.newFile()) }
    }

    private fun create() = TestDatabase(folder.newFile())
}
