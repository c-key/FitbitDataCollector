package io.github.ckey.healthbridge

import android.app.Application
import android.net.Uri
import androidx.health.connect.client.HealthConnectClient
import androidx.health.connect.client.permission.HealthPermission
import androidx.health.connect.client.records.ExerciseSessionRecord
import androidx.health.connect.client.records.Record
import androidx.health.connect.client.records.SleepSessionRecord
import androidx.health.connect.client.time.TimeRangeFilter
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch
import java.io.File
import java.io.IOException
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle
import kotlin.reflect.KClass

data class ImportState(val isRunning: Boolean, val canResume: Boolean, val text: String)

/** Führt den Import aus und überlebt dabei das Drehen des Bildschirms. Meldungen nennen nur Tage und Fehlerart, nie Messwerte. */
class ImportViewModel(private val app: Application) : AndroidViewModel(app) {
    private val settings = Settings(app)
    private val file = File(app.noBackupFilesDir, "import.db")
    private val mutableState: MutableStateFlow<ImportState>

    init {
        val canResume = settings.remaining != null && file.exists()
        if (!canResume) {
            discard()
        }

        mutableState = MutableStateFlow(ImportState(false, canResume, if (canResume) app.getString(R.string.interrupted) else importedText()))
    }

    val state: StateFlow<ImportState> = mutableState

    fun import(uri: Uri, password: String, everything: Boolean) = launchOnce {
        show(app.getString(R.string.reading))
        discard()
        val input = app.contentResolver.openInputStream(uri) ?: throw IOException()
        input.use { copyDatabase(it, password, file) }
        CollectorDatabase(file).use { database ->
            val available = database.days() ?: throw UnreadableFileException()
            settings.start(Importer.missingDays(available, if (everything) null else settings.imported))
            transfer(database)
        }
    }

    fun resume() = launchOnce { CollectorDatabase(file).use { transfer(it) } }

    fun show(text: String) {
        mutableState.value = mutableState.value.copy(text = text)
    }

    private suspend fun transfer(database: CollectorDatabase) {
        val health = HealthConnectClient.getOrCreate(app)
        val granted = health.permissionController.getGrantedPermissions()
        val days = settings.remaining ?: return
        showProgress(days)
        Importer(
            database,
            ClientStore(health),
            TYPES.filter { HealthPermission.getWritePermission(it) in granted }.toSet(),
            Run(Instant.now(), ZoneId.systemDefault(), database.source),
        ) {
            show(app.getString(R.string.waiting))
            delay(60_000)
        }.import(days) {
            settings.progress(it)
            showProgress(it)
        }
        settings.finish()
        show(importedText() + if (database.hasSessions) "" else "\n" + app.getString(R.string.without_sessions))
    }

    private fun launchOnce(action: suspend () -> Unit) {
        if (mutableState.value.isRunning) {
            return
        }

        mutableState.value = mutableState.value.copy(isRunning = true, canResume = false)
        viewModelScope.launch(Dispatchers.IO) {
            val error = try {
                action()
                null
            } catch (e: CancellationException) {
                throw e
            } catch (_: WrongPasswordException) {
                app.getString(R.string.error_password)
            } catch (_: UnreadableFileException) {
                app.getString(R.string.error_file)
            } catch (_: SecurityException) {
                app.getString(R.string.error_permissions)
            } catch (e: Exception) {
                app.getString(R.string.error_other, e.javaClass.simpleName)
            }

            // Die Kopie bleibt nur liegen, wenn sich der Import damit fortsetzen lässt.
            val canResume = settings.remaining != null
            if (!canResume) {
                discard()
            }

            mutableState.value = ImportState(false, canResume, error ?: mutableState.value.text)
        }
    }

    private fun discard() {
        settings.discard()
        for (suffix in listOf("", "-journal", "-wal", "-shm")) {
            File(file.path + suffix).delete()
        }
    }

    private fun showProgress(remaining: Days) =
        show(app.getString(R.string.running, remaining.end.toText(), remaining.first.toText()))

    private fun importedText(): String =
        settings.imported?.let { app.getString(R.string.done, it.first.toText(), it.end.minusDays(1).toText()) }.orEmpty()

    private fun LocalDate.toText(): String = format(DateTimeFormatter.ofLocalizedDate(FormatStyle.MEDIUM))

    private class ClientStore(private val client: HealthConnectClient) : HealthStore {
        override suspend fun insert(records: List<Record>) {
            client.insertRecords(records)
        }

        override suspend fun delete(type: KClass<out Record>, from: Instant, until: Instant) =
            client.deleteRecords(type, TimeRangeFilter.between(from, until))
    }

    companion object {
        private val TYPES = METRICS.values.map { it.type } + SleepSessionRecord::class + ExerciseSessionRecord::class

        val PERMISSIONS: Set<String> = TYPES.map { HealthPermission.getWritePermission(it) }.toSet()
    }
}
