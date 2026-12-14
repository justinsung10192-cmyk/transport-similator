package com.kaohsiungsim.app;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.database.Cursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import java.io.File;
import java.io.FileNotFoundException;

/**
 * v34 遊戲內更新：把下載好的 update.apk 以 content:// 提供給系統安裝器。
 * 自製 provider 免 AndroidX FileProvider（手動打包 dex 無 AndroidX）。
 * Unity Application.persistentDataPath 對應 external files dir，內部 files dir 為備援。
 */
public class UpdateApkProvider extends ContentProvider {
    @Override public boolean onCreate() { return true; }

    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        File ext = getContext().getExternalFilesDir(null);
        File f = ext != null ? new File(ext, "update.apk") : null;
        if (f == null || !f.exists()) f = new File(getContext().getFilesDir(), "update.apk");
        if (!f.exists()) throw new FileNotFoundException(f.getAbsolutePath());
        return ParcelFileDescriptor.open(f, ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override public String getType(Uri uri) {
        return "application/vnd.android.package-archive";
    }

    @Override public Cursor query(Uri uri, String[] p, String s, String[] a, String o) {
        return null;
    }
    @Override public Uri insert(Uri uri, ContentValues v) { return null; }
    @Override public int delete(Uri uri, String s, String[] a) { return 0; }
    @Override public int update(Uri uri, ContentValues v, String s, String[] a) { return 0; }
}
