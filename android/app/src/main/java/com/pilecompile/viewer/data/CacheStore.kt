package com.pilecompile.viewer.data

import android.content.Context
import android.database.sqlite.SQLiteDatabase
import java.io.File
import java.io.IOException

/** The downloaded database on the phone (files/pile.db). A new copy is checked before it replaces the old one. */
class LocalDb(context: Context) {
    private val file = File(context.filesDir, "pile.db")
    private val tmp = File(context.filesDir, "pile.db.new")
    private var db: SQLiteDatabase? = null

    val exists get() = file.exists()
    val size get() = file.length()

    /** Runs [block] on the current copy; null when nothing was downloaded yet. Locked against [replace]. */
    @Synchronized fun <T> read(block: (SQLiteDatabase) -> T): T? {
        if (db == null && file.exists()) db = SQLiteDatabase.openDatabase(file.path, null, SQLiteDatabase.OPEN_READONLY)
        return db?.let(block)
    }

    /** [fill] writes the new copy; it replaces the current one only if it opens and has the app's tables. */
    @Synchronized fun replace(fill: (File) -> Unit) {
        tmp.delete()
        try {
            fill(tmp)
            SQLiteDatabase.openDatabase(tmp.path, null, SQLiteDatabase.OPEN_READONLY).use { t ->
                t.rawQuery("SELECT count(*) FROM employee", null).use { if (!it.moveToFirst()) throw IOException("فایل دریافتی خراب است") }
                t.rawQuery("PRAGMA quick_check", null).use { it.moveToFirst(); if (it.getString(0) != "ok") throw IOException("فایل دریافتی خراب است") }
            }
            SQLiteDatabase.openDatabase(tmp.path, null, SQLiteDatabase.OPEN_READWRITE).use { Money.ensurePayroll(it) }
            db?.close(); db = null
            if (!tmp.renameTo(file)) throw IOException("ذخیره اطلاعات روی گوشی نشد")
        } finally { tmp.delete() }
    }
}
