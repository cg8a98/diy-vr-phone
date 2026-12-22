package com.diyvr.appwindows;

import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.drawable.Drawable;

import java.nio.ByteBuffer;

/**
 * The phone's launchable apps, read in our own process. Visibility comes from the manifest's MAIN/LAUNCHER query, not
 * QUERY_ALL_PACKAGES. Names stay on the phone and are never logged.
 */
public final class AppCatalog {
    private AppCatalog() {}

    /** One "package TAB label" line per app, our own app left out. */
    public static String list(Context context) {
        PackageManager pm = context.getPackageManager();
        Intent main = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
        StringBuilder out = new StringBuilder();
        for (ResolveInfo info : pm.queryIntentActivities(main, 0)) {
            String pkg = info.activityInfo.packageName;
            if (pkg.equals(context.getPackageName())) continue;
            String label = String.valueOf(info.loadLabel(pm)).replace('\t', ' ').replace('\n', ' ');
            out.append(pkg).append('\t').append(label).append('\n');
        }
        return out.toString();
    }

    /** size x size RGBA bytes on an opaque background, bottom row first (Unity's order). Null when there is no icon. */
    public static byte[] icon(Context context, String pkg, int size, int background) {
        try {
            Drawable d = context.getPackageManager().getApplicationIcon(pkg);
            Bitmap bitmap = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888);
            Canvas canvas = new Canvas(bitmap);
            canvas.drawColor(background);
            canvas.translate(0, size);
            canvas.scale(1, -1);
            d.setBounds(0, 0, size, size);
            d.draw(canvas);
            ByteBuffer buffer = ByteBuffer.allocate(size * size * 4);
            bitmap.copyPixelsToBuffer(buffer);
            bitmap.recycle();
            return buffer.array();
        } catch (Throwable t) {
            return null;
        }
    }
}
