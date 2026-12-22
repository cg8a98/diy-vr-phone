package com.diyvr.modelpicker;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * A see-through screen that opens Android's file picker, copies the chosen model into the app's private storage (up to
 * a size limit) and closes again. The Unity side (ModelPicker.cs) starts it and then polls getState().
 * Separate from the room scan's picker so that one's behaviour and state stay untouched.
 * The file is only copied on the phone; nothing is sent anywhere and its name is never logged.
 */
public class ModelPickerActivity extends Activity {
    // Must match the constants in ModelPicker.cs.
    public static final int IDLE = 0;
    public static final int PICKING = 1;
    public static final int DONE = 2;
    public static final int CANCELLED = 3;
    public static final int FAILED = 4;

    private static final int REQUEST_PICK = 4712;

    private static volatile int state = IDLE;
    private static volatile String destPath = "";
    private static volatile long maxBytes;
    private static volatile String displayName = "";
    private static volatile String error = "";

    private boolean copying;

    /** Called from Unity: show the picker and copy the chosen file to dest. */
    public static void start(Activity activity, String dest, long limit) {
        destPath = dest == null ? "" : dest;
        maxBytes = limit;
        displayName = "";
        error = "";
        state = PICKING;
        try {
            activity.startActivity(new Intent(activity, ModelPickerActivity.class));
        } catch (RuntimeException e) {
            fail("Could not open the file picker.");
        }
    }

    public static int getState() {
        return state;
    }

    public static String getDisplayName() {
        return displayName;
    }

    public static String getError() {
        return error;
    }

    public static void reset() {
        state = IDLE;
        displayName = "";
        error = "";
    }

    private static void fail(String message) {
        error = message;
        state = FAILED;
    }

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        if (savedInstanceState != null) {
            return; // re-created while the picker is open; the result still arrives in onActivityResult
        }
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("*/*"); // phones have no file type for .stl; the app checks the file itself
        intent.putExtra(Intent.EXTRA_TITLE, getString(R.string.model_picker_title));
        try {
            startActivityForResult(intent, REQUEST_PICK);
        } catch (RuntimeException e) {
            fail("This phone has no file picker.");
            finish();
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_PICK) {
            return;
        }
        final Uri uri = data != null ? data.getData() : null;
        if (resultCode != RESULT_OK || uri == null) {
            state = CANCELLED;
            finish();
            return;
        }
        final String dest = destPath;
        if (dest.isEmpty()) {
            fail("The app was restarted while choosing. Try again.");
            finish();
            return;
        }
        copying = true;
        final long limit = maxBytes;
        final ContentResolver resolver = getApplicationContext().getContentResolver();
        new Thread(new Runnable() {
            @Override
            public void run() {
                // Everything is caught: an uncaught exception on this thread would close the app.
                try {
                    String name = queryName(resolver, uri);
                    if (copy(resolver, uri, new File(dest), limit)) {
                        displayName = name;
                        state = DONE;
                    } else {
                        new File(dest).delete();
                        fail("File is over " + (limit / (1024 * 1024)) + " MB. Save it coarser.");
                    }
                } catch (Throwable t) {
                    new File(dest).delete();
                    fail("Could not copy the file.");
                }
                runOnUiThread(new Runnable() {
                    @Override
                    public void run() {
                        finish();
                    }
                });
            }
        }, "ModelPickerCopy").start();
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        if (isFinishing() && !copying && state == PICKING) {
            state = CANCELLED;
        }
    }

    private static String queryName(ContentResolver resolver, Uri uri) {
        try (Cursor cursor = resolver.query(uri, new String[] {OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            if (cursor != null && cursor.moveToFirst()) {
                int column = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (column >= 0 && cursor.getString(column) != null) {
                    return cursor.getString(column);
                }
            }
        } catch (RuntimeException e) {
            // the name is only for the list
        }
        return "model";
    }

    private static boolean copy(ContentResolver resolver, Uri uri, File dest, long limit) throws Exception {
        try (InputStream in = resolver.openInputStream(uri)) {
            if (in == null) {
                throw new Exception("no stream");
            }
            try (OutputStream out = new FileOutputStream(dest)) {
                return BoundedCopy.copy(in, out, limit);
            }
        }
    }
}
