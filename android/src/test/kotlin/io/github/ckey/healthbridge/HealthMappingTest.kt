package io.github.ckey.healthbridge

import androidx.health.connect.client.records.HeartRateRecord
import androidx.health.connect.client.records.SleepSessionRecord
import androidx.health.connect.client.records.StepsRecord
import androidx.health.connect.client.records.WeightRecord
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.Duration
import java.time.Instant
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.ZoneOffset

class HealthMappingTest {
    private val run = Run(Instant.parse("2026-12-01T12:00:00Z"), ZoneId.of("Europe/Berlin"), "Garmin")

    @Test
    fun `minute values older than 90 days become quarters of an hour and zeros are left out`() {
        val records = steps(
            "2026-07-01T08:00:00+02:00" to 20.0,
            "2026-07-01T08:14:00+02:00" to 30.0,
            "2026-07-01T08:15:00+02:00" to 0.0,
            "2026-07-01T08:45:00+02:00" to 7.0,
        )

        assertEquals(listOf(50L, 7L), records.map { it.count })
        assertEquals(Instant.parse("2026-07-01T06:00:00Z"), records[0].startTime)
        assertEquals(Instant.parse("2026-07-01T06:15:00Z"), records[0].endTime)
        assertEquals(ZoneOffset.ofHours(2), records[0].startZoneOffset)
    }

    @Test
    fun `the last 90 days keep their minutes`() {
        val records = steps(
            "2026-09-02T08:00:00+02:00" to 20.0,
            "2026-09-02T08:01:00+02:00" to 30.0,
            "2026-09-02T08:14:00+02:00" to 7.0,
        )

        assertEquals(listOf(20L, 30L, 7L), records.map { it.count })
        assertTrue(records.all { Duration.between(it.startTime, it.endTime) == Duration.ofMinutes(1) })
    }

    @Test
    fun `the day before is summed up`() {
        val record = steps("2026-09-01T08:00:00+02:00" to 20.0, "2026-09-01T08:01:00+02:00" to 30.0).single()

        assertEquals(50L, record.count)
        assertEquals(Duration.ofMinutes(15), Duration.between(record.startTime, record.endTime))
    }

    @Test
    fun `a value of the last minutes ends now`() {
        val record = steps("2026-12-01T12:50:00+01:00" to 5.0).single()

        assertEquals(Instant.parse("2026-12-01T11:50:00Z"), record.startTime)
        assertEquals(run.now, record.endTime)
    }

    @Test
    fun `a single value at midnight covers the whole day`() {
        val record = steps("2026-07-01T00:00:00+02:00" to 9000.0).single()

        assertEquals(Duration.ofHours(24), Duration.between(record.startTime, record.endTime))
    }

    @Test
    fun `the day ends at midnight when the clocks change`() {
        val record = steps("2026-10-25T00:00:00+02:00" to 9000.0).single()

        assertEquals(Instant.parse("2026-10-25T23:00:00Z"), record.endTime)
        assertEquals(ZoneOffset.ofHours(1), record.endZoneOffset)
    }

    @Test
    fun `today ends now`() {
        val record = steps("2026-12-01T00:00:00+01:00" to 4000.0).single()

        assertEquals(run.now, record.endTime)
    }

    @Test
    fun `heart rate is averaged per minute and grouped by hour`() {
        val records = map<HeartRateRecord>(
            "heart_rate",
            "2026-07-01T08:59:00+02:00" to 60.0,
            "2026-07-01T08:59:30+02:00" to 70.0,
            "2026-07-01T09:00:00+02:00" to 80.0,
            "2026-07-01T09:00:10+02:00" to 0.0,
        )

        assertEquals(listOf(listOf(65L), listOf(80L)), records.map { r -> r.samples.map { it.beatsPerMinute } })
    }

    @Test
    fun `a later run replaces the record of an earlier one`() {
        val value = "2026-07-01T07:00:00+02:00" to 80.0
        val first = map<WeightRecord>("weight", value).single().metadata
        val later = Run(run.now.plusSeconds(86_400), run.zone, "Garmin")
        val second = METRICS.getValue("weight").toRecords(measurements(value), later).single().metadata

        assertEquals(first.clientRecordId, second.clientRecordId)
        assertTrue(second.clientRecordVersion > first.clientRecordVersion)
    }

    @Test
    fun `values Health Connect would reject are left out`() {
        assertTrue(map<WeightRecord>("weight", "2026-07-01T07:00:00+02:00" to -1.0).isEmpty())
    }

    @Test
    fun `sleep stages are ordered and stay inside the session`() {
        val start = Instant.parse("2026-07-01T21:00:00Z")
        fun at(minutes: Long) = start.plusSeconds(minutes * 60)
        val sleep = Sleep(
            start,
            at(60),
            ZoneOffset.ofHours(2),
            listOf(SleepStage(at(30), at(90), "Rem"), SleepStage(at(0), at(40), "Deep"), SleepStage(at(10), at(20), "Light")),
        )

        val stages = sleep.toRecord(run)!!.stages

        assertEquals(listOf(at(0) to at(40), at(40) to at(60)), stages.map { it.startTime to it.endTime })
        assertEquals(listOf(SleepSessionRecord.STAGE_TYPE_DEEP, SleepSessionRecord.STAGE_TYPE_REM), stages.map { it.stage })
    }

    @Test
    fun `sessions without duration are left out`() {
        assertNull(Exercise(run.now, run.now, ZoneOffset.UTC, "Laufen").toRecord(run))
    }

    private fun steps(vararg values: Pair<String, Double>) = map<StepsRecord>("steps", *values)

    private inline fun <reified T> map(metric: String, vararg values: Pair<String, Double>): List<T> =
        METRICS.getValue(metric).toRecords(measurements(*values), run).map { it as T }

    private fun measurements(vararg values: Pair<String, Double>) = values.map { (time, value) -> Measurement(OffsetDateTime.parse(time), value) }
}
