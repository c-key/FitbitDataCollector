package io.github.ckey.healthbridge

import net.lingala.zip4j.exception.ZipException
import net.lingala.zip4j.io.inputstream.ZipInputStream
import java.io.BufferedInputStream
import java.io.File
import java.io.InputStream

/** Die Datei ist weder eine Datenbank des Collectors noch ein ZIP damit. */
class UnreadableFileException(cause: Throwable? = null) : Exception(cause)

class WrongPasswordException(cause: Throwable) : Exception(cause)

private val SQLITE = "SQLite format 3\u0000".toByteArray()
private val ZIP = byteArrayOf('P'.code.toByte(), 'K'.code.toByte(), 3, 4)

/** Legt die Datenbank aus [input] als [target] ab und packt sie vorher aus, falls sie in einem ZIP steckt. */
fun copyDatabase(input: InputStream, password: String, target: File) {
    val file = BufferedInputStream(input)
    if (!file.startsWith(ZIP)) {
        copySqlite(file, target)
        return
    }

    try {
        ZipInputStream(file, password.toCharArray()).use { zip ->
            do {
                val entry = zip.nextEntry ?: throw UnreadableFileException()
            } while (entry.isDirectory)
            copySqlite(BufferedInputStream(zip), target)
        }
    } catch (e: ZipException) {
        throw if (e.type == ZipException.Type.WRONG_PASSWORD) WrongPasswordException(e) else UnreadableFileException(e)
    }
}

private fun copySqlite(input: BufferedInputStream, target: File) {
    if (!input.startsWith(SQLITE)) {
        throw UnreadableFileException()
    }

    target.outputStream().use { input.copyTo(it) }
}

private fun BufferedInputStream.startsWith(expected: ByteArray): Boolean {
    mark(expected.size)
    val actual = ByteArray(expected.size)
    var count = 0
    while (count < actual.size) {
        val read = read(actual, count, actual.size - count)
        if (read < 0) break
        count += read
    }

    reset()
    return actual.contentEquals(expected)
}
