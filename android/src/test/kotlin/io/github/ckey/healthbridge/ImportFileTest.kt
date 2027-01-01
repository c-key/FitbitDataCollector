package io.github.ckey.healthbridge

import net.lingala.zip4j.io.outputstream.ZipOutputStream
import net.lingala.zip4j.model.ZipParameters
import net.lingala.zip4j.model.enums.EncryptionMethod
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.ByteArrayOutputStream
import java.io.File

class ImportFileTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val database = "SQLite format 3\u0000 und viele Seiten".toByteArray()
    private val target by lazy { File(folder.root, "import.db") }

    @Test
    fun `a database is copied as it is`() {
        copyDatabase(database.inputStream(), "", target)

        assertArrayEquals(database, target.readBytes())
    }

    @Test
    fun `an encrypted zip is unpacked with its password`() {
        copyDatabase(zip(database, "zwölf-zeichen").inputStream(), "zwölf-zeichen", target)

        assertArrayEquals(database, target.readBytes())
    }

    @Test
    fun `a zip without password is unpacked too`() {
        copyDatabase(zip(database, null).inputStream(), "", target)

        assertArrayEquals(database, target.readBytes())
    }

    @Test
    fun `a wrong or missing password is reported as such`() {
        for (password in listOf("falsch", "")) {
            assertThrows(WrongPasswordException::class.java) { copyDatabase(zip(database, "richtig").inputStream(), password, target) }
        }

        assertFalse(target.exists())
    }

    @Test
    fun `everything else is refused`() {
        for (content in listOf(ByteArray(0), "time,steps".toByteArray(), zip("time,steps".toByteArray(), null))) {
            assertThrows(UnreadableFileException::class.java) { copyDatabase(content.inputStream(), "", target) }
        }

        assertFalse(target.exists())
    }

    private fun zip(content: ByteArray, password: String?): ByteArray {
        val output = ByteArrayOutputStream()
        ZipOutputStream(output, password?.toCharArray()).use { zip ->
            zip.putNextEntry(
                ZipParameters().apply {
                    fileNameInZip = "health.db"
                    isEncryptFiles = password != null
                    encryptionMethod = if (password == null) EncryptionMethod.NONE else EncryptionMethod.AES
                },
            )
            zip.write(content)
            zip.closeEntry()
        }
        return output.toByteArray()
    }
}
