package io.github.ckey.healthbridge

import io.github.ckey.healthbridge.CollectorClient.Companion.readDays
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.Instant
import java.time.LocalDate

class CollectorClientTest {
    @Test
    fun `only https addresses without credentials are accepted`() {
        assertTrue(CollectorClient.isAcceptable("https://health.example.net:8443"))
        for (address in listOf("", "health.example.net", "http://health.example.net", "https://", "https://name:pass@health.example.net", "https://a b")) {
            assertFalse(address, CollectorClient.isAcceptable(address))
        }
    }

    @Test
    fun `only the session cookie is kept`() {
        assertEquals("fdc-session=abc", CollectorClient.sessionCookie("fdc-session=abc; path=/; secure; httponly"))
        assertNull(CollectorClient.sessionCookie("fdc-session=; expires=Thu, 01 Jan 1970 00:00:00 GMT"))
        assertNull(CollectorClient.sessionCookie("other=abc"))
    }

    @Test
    fun `only the account with the given name is used`() {
        val json = """{"accounts":[{"id":"a","name":"Anna","source":"Google"},{"id":"b","name":"Ben","source":"Garmin"}]}"""

        assertEquals(RemoteAccount("b", "Garmin"), CollectorClient.findAccount(json, " ben "))
        assertNull(CollectorClient.findAccount(json, "Cara"))
    }

    @Test
    fun `export is split into local days`() {
        val csv = "time,steps\n2026-07-01T23:59:00+02:00,5\n2026-07-02T00:00:00+02:00,6.5\n2026-07-02T00:01:00+02:00,7\n"

        val days = csv.reader().buffered().readDays().toList()

        assertEquals(listOf(listOf(5.0), listOf(6.5, 7.0)), days.map { day -> day.map { it.value } })
        assertEquals(Instant.parse("2026-07-01T21:59:00Z"), days[0][0].time.toInstant())
    }

    @Test
    fun `an empty export has no days`() {
        assertEquals(0, "time,steps\n".reader().buffered().readDays().count())
    }

    @Test
    fun `local seconds become points in time`() {
        val local = Instant.parse("2026-07-01T23:00:00Z").epochSecond
        val json = """[{"start":$local,"end":${local + 3600},"offsetMinutes":120,"stages":[{"start":$local,"end":${local + 60},"kind":"Deep"}]}]"""

        val sleep = CollectorClient.parseSleep(json).single()

        assertEquals(Instant.parse("2026-07-01T21:00:00Z"), sleep.start)
        assertEquals(sleep.start, sleep.stages.single().start)
    }

    @Test
    fun `the first run reads thirty days and later runs repeat a week`() {
        val end = LocalDate.of(2026, 7, 31)

        assertEquals(LocalDate.of(2026, 7, 1), Transfer.firstDay(null, end))
        assertEquals(LocalDate.of(2026, 7, 23), Transfer.firstDay(LocalDate.of(2026, 7, 30), end))
        assertEquals(LocalDate.of(2026, 7, 30), Transfer.firstDay(LocalDate.of(2027, 1, 1), end))
    }
}
