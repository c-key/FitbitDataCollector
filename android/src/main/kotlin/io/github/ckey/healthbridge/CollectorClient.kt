package io.github.ckey.healthbridge

import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedReader
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URI
import java.net.URLEncoder
import java.time.Instant
import java.time.LocalDate
import java.time.OffsetDateTime
import java.time.ZoneOffset

/** Der Collector hat geantwortet, aber nicht mit Erfolg. */
class ResponseException(val code: Int) : Exception("HTTP $code")

data class RemoteAccount(val id: String, val source: String)

/**
 * Spricht mit der Lese-API des Collectors.
 * Die Sitzung läuft nach sieben Tagen ohne Aufruf ab. [onCookie] bekommt den erneuerten Cookie.
 */
class CollectorClient(address: String, private var cookie: String?, private val onCookie: (String) -> Unit) {
    private val base = address.trimEnd('/')

    init {
        require(isAcceptable(address))
    }

    fun logIn(account: String, password: String) {
        val body = JSONObject().put("name", account).put("password", password).toString().toByteArray()
        connect("/login") {
            requestMethod = "POST"
            doOutput = true
            setRequestProperty("Content-Type", "application/json")
            outputStream.use { it.write(body) }
        }.disconnect()
    }

    fun findAccount(name: String): RemoteAccount? =
        findAccount(text("/api/accounts"), name)

    fun metrics(account: RemoteAccount): Set<String> {
        val metrics = JSONArray(text("${path(account)}/metrics"))
        return (0 until metrics.length()).map { metrics.getJSONObject(it).getString("key") }.toSet()
    }

    /** Liefert die Werte tageweise, damit auch der Puls im Sekundentakt in den Speicher passt. */
    suspend fun forEachDay(account: RemoteAccount, metric: String, from: LocalDate, until: LocalDate, action: suspend (List<Measurement>) -> Unit) {
        val connection = connect("${path(account)}/export.csv?metric=${encode(metric)}&from=$from&to=$until")
        try {
            connection.inputStream.bufferedReader().use { reader ->
                for (day in reader.readDays()) {
                    action(day)
                }
            }
        } finally {
            connection.disconnect()
        }
    }

    fun sleep(account: RemoteAccount, from: LocalDate, until: LocalDate): List<Sleep> =
        parseSleep(text("${path(account)}/sleep?${range(from, until)}"))

    fun exercises(account: RemoteAccount, from: LocalDate, until: LocalDate): List<Exercise> =
        parseExercises(text("${path(account)}/exercises?${range(from, until)}"))

    private fun path(account: RemoteAccount) = "/api/accounts/${encode(account.id)}"

    /** Die API rechnet mit Sekunden seit 1970 in Ortszeit. */
    private fun range(from: LocalDate, until: LocalDate) =
        "from=${from.atStartOfDay().toEpochSecond(ZoneOffset.UTC)}&to=${until.atStartOfDay().toEpochSecond(ZoneOffset.UTC)}"

    private fun text(path: String): String {
        val connection = connect(path)
        try {
            return connection.inputStream.bufferedReader().use { it.readText() }
        } finally {
            connection.disconnect()
        }
    }

    private fun connect(path: String, prepare: HttpURLConnection.() -> Unit = {}): HttpURLConnection {
        val connection = URI(base + path).toURL().openConnection() as HttpURLConnection
        try {
            connection.connectTimeout = 15_000
            connection.readTimeout = 60_000
            // Eine Umleitung könnte Passwort und Sitzung an einen anderen Server tragen.
            connection.instanceFollowRedirects = false
            cookie?.let { connection.setRequestProperty("Cookie", it) }
            connection.prepare()
            val code = connection.responseCode
            if (code !in 200..299) {
                throw ResponseException(code)
            }

            connection.headerFields["Set-Cookie"]?.firstNotNullOfOrNull(::sessionCookie)?.let {
                cookie = it
                onCookie(it)
            }
            return connection
        } catch (e: Exception) {
            connection.disconnect()
            throw e
        }
    }

    companion object {
        private const val SESSION = "fdc-session="

        fun isAcceptable(address: String): Boolean = try {
            val uri = URI(address)
            uri.scheme.equals("https", ignoreCase = true) && !uri.host.isNullOrEmpty() && uri.userInfo == null && uri.query == null && uri.fragment == null
        } catch (_: java.net.URISyntaxException) {
            false
        }

        internal fun sessionCookie(header: String): String? =
            header.substringBefore(';').trim().takeIf { it.startsWith(SESSION) && it.length > SESSION.length }

        internal fun findAccount(json: String, name: String): RemoteAccount? {
            val accounts = JSONObject(json).getJSONArray("accounts")
            return (0 until accounts.length()).map(accounts::getJSONObject)
                .firstOrNull { it.getString("name").equals(name.trim(), ignoreCase = true) }
                ?.let { RemoteAccount(it.getString("id"), it.getString("source")) }
        }

        internal fun parseSleep(json: String): List<Sleep> = JSONArray(json).objects().map { session ->
            val offset = session.offset()
            Sleep(
                session.instant("start", offset),
                session.instant("end", offset),
                offset,
                session.getJSONArray("stages").objects().map {
                    SleepStage(it.instant("start", offset), it.instant("end", offset), it.getString("kind"))
                },
            )
        }

        internal fun parseExercises(json: String): List<Exercise> = JSONArray(json).objects().map {
            val offset = it.offset()
            Exercise(it.instant("start", offset), it.instant("end", offset), offset, it.getString("title"))
        }

        internal fun BufferedReader.readDays(): Sequence<List<Measurement>> = sequence {
            var day = mutableListOf<Measurement>()
            for (line in lineSequence().drop(1)) {
                val measurement = parseLine(line)
                if (day.isNotEmpty() && day[0].time.toLocalDate() != measurement.time.toLocalDate()) {
                    yield(day)
                    day = mutableListOf()
                }

                day += measurement
            }

            if (day.isNotEmpty()) {
                yield(day)
            }
        }

        private fun parseLine(line: String): Measurement {
            val comma = line.indexOf(',')
            if (comma < 0) {
                throw IOException("Unvollständige Antwort")
            }

            return Measurement(OffsetDateTime.parse(line.substring(0, comma)), line.substring(comma + 1).toDouble())
        }

        private fun JSONArray.objects(): List<JSONObject> = (0 until length()).map(::getJSONObject)

        private fun JSONObject.offset(): ZoneOffset = ZoneOffset.ofTotalSeconds(getInt("offsetMinutes") * 60)

        private fun JSONObject.instant(name: String, offset: ZoneOffset): Instant =
            Instant.ofEpochSecond(getLong(name) - offset.totalSeconds)

        private fun encode(value: String): String = URLEncoder.encode(value, "UTF-8")
    }
}
