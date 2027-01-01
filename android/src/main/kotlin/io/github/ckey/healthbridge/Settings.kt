package io.github.ckey.healthbridge

import android.content.Context
import java.time.LocalDate

/** Merkt sich nur Tage, keine Messwerte. Liegt im privaten Speicher der App und ist von Sicherungen ausgenommen. */
class Settings(context: Context) {
    private val preferences = context.getSharedPreferences("bridge", Context.MODE_PRIVATE)

    /** Was in Health Connect vollständig angekommen ist. */
    val imported: Days? get() = days("imported")

    /** Was vom laufenden oder abgebrochenen Import noch fehlt. */
    val remaining: Days? get() = days("remaining")

    private val planned: Days? get() = days("planned")

    fun start(days: Days) = save("planned" to days, "remaining" to days)

    fun progress(remaining: Days) = save("remaining" to remaining)

    fun finish() {
        val done = planned ?: return
        val before = imported
        val all = if (before == null) done else Days(minOf(before.first, done.first), maxOf(before.end, done.end))
        save("imported" to all, "planned" to null, "remaining" to null)
    }

    fun discard() = save("planned" to null, "remaining" to null)

    private fun days(key: String): Days? = preferences.getString(key, null)?.split('/')?.let { (first, end) ->
        Days(LocalDate.parse(first), LocalDate.parse(end))
    }

    private fun save(vararg values: Pair<String, Days?>) {
        val editor = preferences.edit()
        for ((key, days) in values) {
            editor.putString(key, days?.let { "${it.first}/${it.end}" })
        }

        editor.apply()
    }
}
