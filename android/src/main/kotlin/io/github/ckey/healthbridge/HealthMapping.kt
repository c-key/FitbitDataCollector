package io.github.ckey.healthbridge

import androidx.health.connect.client.records.ActiveCaloriesBurnedRecord
import androidx.health.connect.client.records.BodyFatRecord
import androidx.health.connect.client.records.BodyTemperatureRecord
import androidx.health.connect.client.records.DistanceRecord
import androidx.health.connect.client.records.ElevationGainedRecord
import androidx.health.connect.client.records.ExerciseSessionRecord
import androidx.health.connect.client.records.FloorsClimbedRecord
import androidx.health.connect.client.records.HeartRateRecord
import androidx.health.connect.client.records.HeartRateVariabilityRmssdRecord
import androidx.health.connect.client.records.HeightRecord
import androidx.health.connect.client.records.HydrationRecord
import androidx.health.connect.client.records.OxygenSaturationRecord
import androidx.health.connect.client.records.Record
import androidx.health.connect.client.records.RespiratoryRateRecord
import androidx.health.connect.client.records.RestingHeartRateRecord
import androidx.health.connect.client.records.SleepSessionRecord
import androidx.health.connect.client.records.StepsRecord
import androidx.health.connect.client.records.TotalCaloriesBurnedRecord
import androidx.health.connect.client.records.Vo2MaxRecord
import androidx.health.connect.client.records.WeightRecord
import androidx.health.connect.client.records.metadata.Device
import androidx.health.connect.client.records.metadata.Metadata
import androidx.health.connect.client.units.Energy
import androidx.health.connect.client.units.Length
import androidx.health.connect.client.units.Mass
import androidx.health.connect.client.units.Percentage
import androidx.health.connect.client.units.Temperature
import androidx.health.connect.client.units.Volume
import java.time.Duration
import java.time.Instant
import java.time.LocalTime
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.ZoneOffset
import java.time.temporal.ChronoUnit
import kotlin.math.roundToLong
import kotlin.reflect.KClass

/** Ein Messwert aus dem Collector, in der Ortszeit der Messung. */
data class Measurement(val time: OffsetDateTime, val value: Double)

data class SleepStage(val start: Instant, val end: Instant, val kind: String)

data class Sleep(val start: Instant, val end: Instant, val offset: ZoneOffset, val stages: List<SleepStage>)

data class Exercise(val start: Instant, val end: Instant, val offset: ZoneOffset, val title: String)

/**
 * Was für alle Einträge eines Laufs gleich ist.
 * Health Connect ersetzt einen Eintrag, wenn derselbe Schlüssel mit einer höheren [version] kommt.
 */
class Run(val now: Instant, val zone: ZoneId, private val manufacturer: String?) {
    private val version = now.epochSecond
    private val firstExactDay = now.atZone(zone).toLocalDate().minusDays(EXACT_DAYS)

    /** Ältere Summen fasst die App zusammen. Health Connect begrenzt die Datenmenge, Minutenwerte mehrerer Jahre bräuchten viele Stunden. */
    fun isExact(time: OffsetDateTime): Boolean = time.toLocalDate() >= firstExactDay

    fun metadata(key: String, start: Instant, deviceType: Int): Metadata = Metadata.unknownRecordingMethod(
        clientRecordId = "$key-${start.epochSecond}",
        clientRecordVersion = version,
        device = Device(type = deviceType, manufacturer = manufacturer),
    )

    private companion object {
        const val EXACT_DAYS = 90L
    }
}

/**
 * Übersetzt die Messwerte eines Tages in Einträge für Health Connect.
 * @param changesPace Der Takt hängt vom Alter ab. Alte Einträge müssen vor dem Schreiben weg, sonst zählt Health Connect doppelt.
 */
class MetricMapping(
    val type: KClass<out Record>,
    val changesPace: Boolean = false,
    val toRecords: (List<Measurement>, Run) -> List<Record>,
)

/** Messreihen des Collectors, für die Health Connect einen passenden Datentyp hat. */
val METRICS: Map<String, MetricMapping> = mapOf(
    "weight" to point("weight", WeightRecord::class, 1.0..1000.0, Device.TYPE_SCALE) { time, offset, value, metadata ->
        WeightRecord(time = time, zoneOffset = offset, weight = Mass.kilograms(value), metadata = metadata)
    },
    "body_fat" to point("body_fat", BodyFatRecord::class, 0.0..100.0, Device.TYPE_SCALE) { time, offset, value, metadata ->
        BodyFatRecord(time = time, zoneOffset = offset, percentage = Percentage(value), metadata = metadata)
    },
    "height" to point("height", HeightRecord::class, 1.0..300.0, Device.TYPE_UNKNOWN) { time, offset, value, metadata ->
        HeightRecord(time = time, zoneOffset = offset, height = Length.meters(value / 100), metadata = metadata)
    },
    "body_temperature" to point("body_temperature", BodyTemperatureRecord::class, 20.0..50.0, Device.TYPE_UNKNOWN) { time, offset, value, metadata ->
        BodyTemperatureRecord(time = time, zoneOffset = offset, temperature = Temperature.celsius(value), metadata = metadata)
    },
    "hrv" to point("hrv", HeartRateVariabilityRmssdRecord::class, 1.0..200.0) { time, offset, value, metadata ->
        HeartRateVariabilityRmssdRecord(time = time, zoneOffset = offset, heartRateVariabilityMillis = value, metadata = metadata)
    },
    "spo2" to point("spo2", OxygenSaturationRecord::class, 1.0..100.0) { time, offset, value, metadata ->
        OxygenSaturationRecord(time = time, zoneOffset = offset, percentage = Percentage(value), metadata = metadata)
    },
    "vo2_max" to point("vo2_max", Vo2MaxRecord::class, 1.0..100.0) { time, offset, value, metadata ->
        Vo2MaxRecord(
            time = time,
            zoneOffset = offset,
            vo2MillilitersPerMinuteKilogram = value,
            measurementMethod = Vo2MaxRecord.MEASUREMENT_METHOD_OTHER,
            metadata = metadata,
        )
    },
    "resting_heart_rate" to point("resting_heart_rate", RestingHeartRateRecord::class, 1.0..300.0) { time, offset, value, metadata ->
        RestingHeartRateRecord(time = time, zoneOffset = offset, beatsPerMinute = value.roundToLong(), metadata = metadata)
    },
    "respiratory_rate_sleep" to point("respiratory_rate_sleep", RespiratoryRateRecord::class, 1.0..200.0) { time, offset, value, metadata ->
        RespiratoryRateRecord(time = time, zoneOffset = offset, rate = value, metadata = metadata)
    },
    "steps" to interval("steps", StepsRecord::class, 1.0..1_000_000.0) { start, startOffset, end, endOffset, value, metadata ->
        StepsRecord(start, startOffset, end, endOffset, count = value.roundToLong(), metadata = metadata)
    },
    "distance" to interval("distance", DistanceRecord::class, 0.0..1000.0) { start, startOffset, end, endOffset, value, metadata ->
        DistanceRecord(start, startOffset, end, endOffset, distance = Length.kilometers(value), metadata = metadata)
    },
    "floors" to interval("floors", FloorsClimbedRecord::class, 0.0..1_000_000.0) { start, startOffset, end, endOffset, value, metadata ->
        FloorsClimbedRecord(start, startOffset, end, endOffset, floors = value, metadata = metadata)
    },
    "elevation_gain" to interval("elevation_gain", ElevationGainedRecord::class, 0.0..1_000_000.0) { start, startOffset, end, endOffset, value, metadata ->
        ElevationGainedRecord(start, startOffset, end, endOffset, elevation = Length.meters(value), metadata = metadata)
    },
    "calories_active" to interval("calories_active", ActiveCaloriesBurnedRecord::class, 0.0..1_000_000.0) { start, startOffset, end, endOffset, value, metadata ->
        ActiveCaloriesBurnedRecord(start, startOffset, end, endOffset, energy = Energy.kilocalories(value), metadata = metadata)
    },
    "calories_total" to interval("calories_total", TotalCaloriesBurnedRecord::class, 0.0..1_000_000.0) { start, startOffset, end, endOffset, value, metadata ->
        TotalCaloriesBurnedRecord(start, startOffset, end, endOffset, energy = Energy.kilocalories(value), metadata = metadata)
    },
    "hydration" to interval("hydration", HydrationRecord::class, 0.0..100_000.0, Device.TYPE_UNKNOWN) { start, startOffset, end, endOffset, value, metadata ->
        HydrationRecord(start, startOffset, end, endOffset, volume = Volume.milliliters(value), metadata = metadata)
    },
    "heart_rate" to MetricMapping(HeartRateRecord::class, toRecords = ::heartRate),
)

fun Sleep.toRecord(run: Run): SleepSessionRecord? {
    if (end <= start) {
        return null
    }

    // Health Connect lehnt Phasen ab, die sich überschneiden oder über die Sitzung hinausragen.
    val ordered = mutableListOf<SleepSessionRecord.Stage>()
    var position = start
    for (stage in stages.sortedBy { it.start }) {
        val from = maxOf(stage.start, position)
        val until = minOf(stage.end, end)
        if (from < until) {
            ordered += SleepSessionRecord.Stage(from, until, stageType(stage.kind))
            position = until
        }
    }

    return SleepSessionRecord(
        startTime = start,
        startZoneOffset = offset,
        endTime = end,
        endZoneOffset = offset,
        metadata = run.metadata("sleep", start, Device.TYPE_WATCH),
        stages = ordered,
    )
}

fun Exercise.toRecord(run: Run): ExerciseSessionRecord? = if (end <= start) {
    null
} else {
    ExerciseSessionRecord(
        startTime = start,
        startZoneOffset = offset,
        endTime = end,
        endZoneOffset = offset,
        metadata = run.metadata("exercise", start, Device.TYPE_WATCH),
        exerciseType = ExerciseSessionRecord.EXERCISE_TYPE_OTHER_WORKOUT,
        title = title,
    )
}

private fun stageType(kind: String): Int = when (kind) {
    "Awake" -> SleepSessionRecord.STAGE_TYPE_AWAKE
    "Light" -> SleepSessionRecord.STAGE_TYPE_LIGHT
    "Deep" -> SleepSessionRecord.STAGE_TYPE_DEEP
    "Rem" -> SleepSessionRecord.STAGE_TYPE_REM
    "Asleep" -> SleepSessionRecord.STAGE_TYPE_SLEEPING
    else -> SleepSessionRecord.STAGE_TYPE_UNKNOWN
}

private fun point(
    key: String,
    type: KClass<out Record>,
    valid: ClosedFloatingPointRange<Double>,
    deviceType: Int = Device.TYPE_WATCH,
    create: (Instant, ZoneOffset, Double, Metadata) -> Record,
) = MetricMapping(type) { day, run ->
    day.filter { it.value in valid }
        .associateBy { it.time.toInstant() }
        .map { (time, measurement) -> create(time, measurement.time.offset, measurement.value, run.metadata(key, time, deviceType)) }
}

private fun interval(
    key: String,
    type: KClass<out Record>,
    valid: ClosedFloatingPointRange<Double>,
    deviceType: Int = Device.TYPE_WATCH,
    create: (Instant, ZoneOffset, Instant, ZoneOffset, Double, Metadata) -> Record,
) = MetricMapping(type, changesPace = true) { day, run ->
    val sums = day.groupBy({ it.time }, { it.value }).map { (time, values) -> Measurement(time, values.sum()) }.sortedBy { it.time.toInstant() }
    val single = sums.singleOrNull()
    if (single != null && single.time.toLocalTime() == LocalTime.MIDNIGHT) {
        // Ein einziger Wert um 0 Uhr ist die Summe des ganzen Tages.
        val end = endOfDay(single.time, run.zone)
        listOfNotNull(intervalRecord(key, single, if (end.toInstant() > run.now) run.now.atOffset(end.offset) else end, valid, deviceType, run, create))
    } else {
        val (exact, older) = sums.partition { run.isExact(it.time) }
        val pace = pace(exact)
        val quarters = older.groupBy({ it.time.truncatedToQuarter() }, { it.value }).map { (start, values) -> Measurement(start, values.sum()) }
        (quarters.map { it to QUARTER } + exact.map { it to pace }).mapNotNull { (sum, length) ->
            val end = sum.time.plus(length)
            intervalRecord(key, sum, if (end.toInstant() > run.now) run.now.atOffset(end.offset) else end, valid, deviceType, run, create)
        }
    }
}

private val QUARTER = Duration.ofMinutes(15)

/** Der Collector kennt nur den Beginn. Der kleinste Abstand des Tages ist der Takt, so überschneidet sich nichts. */
private fun pace(sums: List<Measurement>): Duration =
    sums.zipWithNext { a, b -> Duration.between(a.time, b.time) }.filter { it > Duration.ZERO }.plus(QUARTER).min()

private fun OffsetDateTime.truncatedToQuarter(): OffsetDateTime =
    truncatedTo(ChronoUnit.HOURS).plusMinutes(minute / QUARTER.toMinutes() * QUARTER.toMinutes())

/** Nullwerte fallen weg: In Health Connect hieße 0, dass sich nachweislich niemand bewegt hat. */
private fun intervalRecord(
    key: String,
    sum: Measurement,
    end: OffsetDateTime,
    valid: ClosedFloatingPointRange<Double>,
    deviceType: Int,
    run: Run,
    create: (Instant, ZoneOffset, Instant, ZoneOffset, Double, Metadata) -> Record,
): Record? {
    val start = sum.time.toInstant()
    return if (sum.value == 0.0 || sum.value !in valid || end.toInstant() <= start) {
        null
    } else {
        create(start, sum.time.offset, end.toInstant(), end.offset, sum.value, run.metadata(key, start, deviceType))
    }
}

/** Beachtet Tage mit Zeitumstellung, solange der Wert aus der Zeitzone des Handys stammt. */
private fun endOfDay(midnight: OffsetDateTime, zone: ZoneId): OffsetDateTime =
    if (zone.rules.getOffset(midnight.toInstant()) == midnight.offset) {
        midnight.toLocalDate().plusDays(1).atStartOfDay(zone).toOffsetDateTime()
    } else {
        midnight.plus(Duration.ofDays(1))
    }

/** Mittelt den Puls je Minute und legt einen Eintrag je Stunde an. Werte im Sekundentakt wären 86.400 pro Tag. */
private fun heartRate(day: List<Measurement>, run: Run): List<Record> = day
    .filter { it.value in 1.0..300.0 }
    .groupBy { it.time.truncatedTo(ChronoUnit.HOURS) }
    .map { (hour, measurements) ->
        val samples = measurements
            .groupBy({ it.time.truncatedTo(ChronoUnit.MINUTES).toInstant() }, { it.value })
            .toSortedMap()
            .map { (minute, values) -> HeartRateRecord.Sample(minute, values.average().roundToLong()) }
        HeartRateRecord(
            startTime = samples.first().time,
            startZoneOffset = hour.offset,
            endTime = samples.last().time.plusSeconds(60),
            endZoneOffset = hour.offset,
            samples = samples,
            metadata = run.metadata("heart_rate", hour.toInstant(), Device.TYPE_WATCH),
        )
    }
