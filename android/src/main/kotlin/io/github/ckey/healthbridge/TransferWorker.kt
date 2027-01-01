package io.github.ckey.healthbridge

import android.content.Context
import android.os.RemoteException
import androidx.health.connect.client.HealthConnectClient
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.ExistingWorkPolicy
import androidx.work.NetworkType
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import java.io.IOException
import java.time.Duration
import java.time.LocalDateTime
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle

/** Überträgt im Hintergrund. Die Statuszeile nennt nur Anzahl und Fehlerart, nie Messwerte. */
class TransferWorker(context: Context, parameters: WorkerParameters) : CoroutineWorker(context, parameters) {
    private val settings = Settings(context)

    override suspend fun doWork(): Result = withContext(Dispatchers.IO) { lock.withLock { transfer() } }

    private suspend fun transfer(): Result {
        val cookie = settings.cookie ?: return finish(R.string.error_expired)
        return try {
            settings.status = applicationContext.getString(R.string.running)
            val collector = CollectorClient(settings.address, cookie, settings::renewCookie)
            val count = Transfer(collector, HealthConnectClient.getOrCreate(applicationContext), settings).run()
            val time = LocalDateTime.now().format(DateTimeFormatter.ofLocalizedDateTime(FormatStyle.SHORT))
            settings.status = applicationContext.getString(R.string.done, time, count)
            Result.success()
        } catch (e: CancellationException) {
            throw e
        } catch (e: ResponseException) {
            when {
                e.code == 401 -> {
                    settings.removeCookie()
                    finish(R.string.error_expired)
                }
                e.code >= 500 -> tryAgain(R.string.error_response, e.code)
                else -> finish(R.string.error_response, e.code)
            }
        } catch (_: AccountMissingException) {
            finish(R.string.error_account)
        } catch (_: PermissionsMissingException) {
            finish(R.string.error_permissions)
        } catch (e: IOException) {
            tryAgain(R.string.error_connection, e.javaClass.simpleName)
        } catch (e: RemoteException) {
            tryAgain(R.string.error_other, e.javaClass.simpleName)
        } catch (e: Exception) {
            finish(R.string.error_other, e.javaClass.simpleName)
        }
    }

    private fun finish(text: Int, vararg values: Any): Result {
        settings.status = applicationContext.getString(text, *values)
        return Result.failure()
    }

    /** Nach fünf Versuchen ist Schluss bis zum nächsten täglichen Lauf. */
    private fun tryAgain(text: Int, vararg values: Any): Result {
        val result = finish(text, *values)
        return if (runAttemptCount < 4) Result.retry() else result
    }

    companion object {
        private const val NOW = "transfer-now"
        private const val DAILY = "transfer-daily"

        /** Der tägliche und der angeforderte Lauf dürfen nicht gleichzeitig schreiben. */
        private val lock = Mutex()

        private val constraints = Constraints.Builder().setRequiredNetworkType(NetworkType.CONNECTED).build()

        fun start(context: Context) {
            val day = Duration.ofDays(1)
            WorkManager.getInstance(context).apply {
                enqueueUniqueWork(NOW, ExistingWorkPolicy.REPLACE, OneTimeWorkRequestBuilder<TransferWorker>().setConstraints(constraints).build())
                enqueueUniquePeriodicWork(
                    DAILY,
                    ExistingPeriodicWorkPolicy.UPDATE,
                    PeriodicWorkRequestBuilder<TransferWorker>(day).setInitialDelay(day).setConstraints(constraints).build(),
                )
            }
        }

        fun stop(context: Context) {
            WorkManager.getInstance(context).apply {
                cancelUniqueWork(NOW)
                cancelUniqueWork(DAILY)
            }
        }
    }
}
