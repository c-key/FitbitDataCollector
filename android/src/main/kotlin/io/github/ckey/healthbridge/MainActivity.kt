package io.github.ckey.healthbridge

import android.os.Bundle
import android.view.View
import android.view.WindowManager
import android.widget.Button
import android.widget.CheckBox
import android.widget.EditText
import android.widget.TextView
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import androidx.health.connect.client.HealthConnectClient
import androidx.health.connect.client.PermissionController
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.lifecycleScope
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    private lateinit var model: ImportViewModel
    private lateinit var password: EditText
    private lateinit var everything: CheckBox

    private val chooseFile = registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) {
            model.import(uri, password.text.toString(), everything.isChecked)
            password.text.clear()
            everything.isChecked = false
        }
    }

    private val askForPermissions = registerForActivityResult(PermissionController.createRequestPermissionResultContract()) { granted ->
        if (ImportViewModel.PERMISSIONS.any { it in granted }) {
            // Dateimanager kennen für SQLite keinen einheitlichen Typ.
            chooseFile.launch(arrayOf("*/*"))
        } else {
            model.show(getString(R.string.error_permissions))
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.main)
        model = ViewModelProvider(this)[ImportViewModel::class.java]
        password = findViewById(R.id.password)
        everything = findViewById(R.id.everything)
        val choose = findViewById<Button>(R.id.choose)
        val resume = findViewById<Button>(R.id.resume)
        val status = findViewById<TextView>(R.id.status)

        choose.setOnClickListener {
            if (HealthConnectClient.getSdkStatus(this) == HealthConnectClient.SDK_AVAILABLE) {
                askForPermissions.launch(ImportViewModel.PERMISSIONS)
            } else {
                model.show(getString(R.string.error_health_connect))
            }
        }
        resume.setOnClickListener { model.resume() }

        lifecycleScope.launch {
            model.state.collect { state ->
                status.text = state.text
                choose.isEnabled = !state.isRunning
                resume.visibility = if (state.canResume) View.VISIBLE else View.GONE
                // Mit ausgeschaltetem Bildschirm hält Android die App bald an.
                if (state.isRunning) {
                    window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                } else {
                    window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                }
            }
        }
    }
}
