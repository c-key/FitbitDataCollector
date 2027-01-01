package io.github.ckey.healthbridge

import android.content.Context
import android.content.SharedPreferences
import java.time.LocalDate

/** Liegt im privaten Speicher der App und ist von Sicherungen ausgenommen. Das Passwort steht hier nicht. */
class Settings(context: Context) {
    val preferences: SharedPreferences = context.getSharedPreferences("bridge", Context.MODE_PRIVATE)

    val address: String get() = text("address")
    val account: String get() = text("account")
    val cookie: String? get() = preferences.getString("cookie", null)

    var status: String
        get() = text(STATUS)
        set(value) = edit { putString(STATUS, value) }

    /** Bis zu diesem Tag ist alles übertragen. */
    var lastDay: LocalDate?
        get() = preferences.getString("lastDay", null)?.let(LocalDate::parse)
        set(value) = edit { putString("lastDay", value?.toString()) }

    fun saveLogin(address: String, account: String, cookie: String) {
        val isOther = address != this.address || account != this.account
        edit {
            putString("address", address)
            putString("account", account)
            putString("cookie", cookie)
            if (isOther) {
                remove("lastDay")
            }
        }
    }

    /** Ein Lauf, der die Abmeldung überlebt, darf die Sitzung nicht wiederherstellen. */
    fun renewCookie(cookie: String) {
        if (this.cookie != null) {
            edit { putString("cookie", cookie) }
        }
    }

    fun removeCookie() = edit { remove("cookie") }

    private fun edit(change: SharedPreferences.Editor.() -> Unit) = preferences.edit().apply(change).apply()

    private fun text(key: String) = preferences.getString(key, null).orEmpty()

    companion object {
        const val STATUS = "status"
    }
}
