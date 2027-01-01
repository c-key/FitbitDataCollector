package io.github.ckey.healthbridge

import android.content.SharedPreferences.OnSharedPreferenceChangeListener
import android.os.Bundle
import android.widget.Button
import android.widget.EditText
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.health.connect.client.HealthConnectClient
import androidx.health.connect.client.PermissionController
import androidx.lifecycle.lifecycleScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.IOException

class MainActivity : ComponentActivity() {
    private lateinit var settings: Settings
    private lateinit var address: EditText
    private lateinit var account: EditText
    private lateinit var password: EditText
    private lateinit var transfer: Button

    // Android hält den Empfänger nur schwach, deshalb ein Feld.
    private val showStatus = OnSharedPreferenceChangeListener { _, key ->
        if (key == Settings.STATUS) {
            findViewById<TextView>(R.id.status).text = settings.status
        }
    }

    private val askForPermissions = registerForActivityResult(PermissionController.createRequestPermissionResultContract()) { granted ->
        if (Transfer.PERMISSIONS.any { it in granted }) {
            settings.status = getString(R.string.waiting)
            TransferWorker.start(this)
        } else {
            settings.status = getString(R.string.error_permissions)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.main)
        settings = Settings(this)
        address = findViewById(R.id.address)
        account = findViewById(R.id.account)
        password = findViewById(R.id.password)
        transfer = findViewById(R.id.transfer)

        if (savedInstanceState == null) {
            address.setText(settings.address)
            account.setText(settings.account)
        }

        transfer.setOnClickListener { logInAndTransfer() }
        findViewById<Button>(R.id.log_out).setOnClickListener {
            TransferWorker.stop(this)
            settings.removeCookie()
            settings.status = getString(R.string.logged_out)
        }
    }

    override fun onStart() {
        super.onStart()
        findViewById<TextView>(R.id.status).text = settings.status
        settings.preferences.registerOnSharedPreferenceChangeListener(showStatus)
    }

    override fun onStop() {
        settings.preferences.unregisterOnSharedPreferenceChangeListener(showStatus)
        super.onStop()
    }

    private fun logInAndTransfer() {
        if (HealthConnectClient.getSdkStatus(this) != HealthConnectClient.SDK_AVAILABLE) {
            settings.status = getString(R.string.error_health_connect)
            return
        }

        val newAddress = address.text.toString().trim()
        val newAccount = account.text.toString().trim()
        val newPassword = password.text.toString()
        if (!CollectorClient.isAcceptable(newAddress)) {
            settings.status = getString(R.string.error_address)
            return
        }

        val isLoggedIn = settings.cookie != null && newAddress == settings.address && newAccount == settings.account
        if (newPassword.isEmpty()) {
            if (isLoggedIn) askForPermissions.launch(Transfer.PERMISSIONS) else settings.status = getString(R.string.error_password)
            return
        }

        transfer.isEnabled = false
        lifecycleScope.launch {
            val error = withContext(Dispatchers.IO) { logIn(newAddress, newAccount, newPassword) }
            transfer.isEnabled = true
            if (error == null) {
                password.text.clear()
                askForPermissions.launch(Transfer.PERMISSIONS)
            } else {
                settings.status = error
            }
        }
    }

    /** @return Fehlertext, null bei Erfolg. */
    private fun logIn(address: String, account: String, password: String): String? = try {
        var cookie: String? = null
        val client = CollectorClient(address, null) { cookie = it }
        client.logIn(account, password)
        val session = cookie
        when {
            session == null -> getString(R.string.error_login)
            client.findAccount(account) == null -> getString(R.string.error_account)
            else -> {
                settings.saveLogin(address, account, session)
                null
            }
        }
    } catch (e: ResponseException) {
        when (e.code) {
            401 -> getString(R.string.error_login)
            429 -> getString(R.string.error_attempts)
            else -> getString(R.string.error_response, e.code)
        }
    } catch (e: IOException) {
        getString(R.string.error_connection, e.javaClass.simpleName)
    } catch (e: org.json.JSONException) {
        getString(R.string.error_other, e.javaClass.simpleName)
    }
}
