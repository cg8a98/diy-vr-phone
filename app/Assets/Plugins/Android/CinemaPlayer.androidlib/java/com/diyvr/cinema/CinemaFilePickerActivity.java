package com.diyvr.cinema;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.ContentResolver;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;

/**
 * A see-through screen that opens Android's file picker for one video. Unlike the room-scan picker nothing is
 * copied (videos are many GB): the app keeps read access to the chosen content:// address and the player streams it.
 * Unity (LocalFilePicker.cs) starts it and polls getState(). Nothing leaves the phone.
 */
public class CinemaFilePickerActivity extends Activity {
    // Must match LocalFilePicker.cs.
    public static final int IDLE = 0;
    public static final int PICKING = 1;
    public static final int DONE = 2;
    public static final int CANCELLED = 3;
    public static final int FAILED = 4;

    private static final int REQUEST_PICK = 4712;

    private static volatile int state = IDLE;
    private static volatile String pickedUri = "";
    private static volatile String displayName = "";
    private static volatile String error = "";

    public static void start(Activity activity) {
        pickedUri = "";
        displayName = "";
        error = "";
        state = PICKING;
        try {
            activity.startActivity(new Intent(activity, CinemaFilePickerActivity.class));
        } catch (RuntimeException e) {
            fail("could not open the file picker: " + e.getMessage());
        }
    }

    public static int getState() { return state; }
    public static String getUri() { return pickedUri; }
    public static String getDisplayName() { return displayName; }
    public static String getError() { return error; }

    public static void reset() {
        state = IDLE;
        pickedUri = "";
        displayName = "";
        error = "";
    }

    private static void fail(String message) {
        error = message == null ? "unknown error" : message;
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
        intent.setType("*/*");
        intent.putExtra(Intent.EXTRA_MIME_TYPES, new String[] {"video/*"});
        intent.putExtra(Intent.EXTRA_TITLE, getString(R.string.cinema_picker_title));
        try {
            startActivityForResult(intent, REQUEST_PICK);
        } catch (ActivityNotFoundException e) {
            fail("this phone has no file picker");
            finish();
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != REQUEST_PICK) {
            return;
        }
        Uri uri = data != null ? data.getData() : null;
        if (resultCode != RESULT_OK || uri == null) {
            state = CANCELLED;
            finish();
            return;
        }
        try {
            getContentResolver().takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION);
        } catch (RuntimeException e) {
            // Not every provider offers a lasting grant; the temporary one lasts while the app runs, which is enough.
        }
        displayName = queryName(getContentResolver(), uri);
        pickedUri = uri.toString();
        state = DONE;
        finish();
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        if (isFinishing() && state == PICKING) {
            state = CANCELLED;
        }
    }

    private static String queryName(ContentResolver resolver, Uri uri) {
        String name = null;
        try (Cursor cursor = resolver.query(uri, new String[] {OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            if (cursor != null && cursor.moveToFirst()) {
                int column = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (column >= 0) {
                    name = cursor.getString(column);
                }
            }
        } catch (RuntimeException e) {
            name = null;
        }
        if (name == null || name.isEmpty()) {
            name = uri.getLastPathSegment();
        }
        return name == null ? "video" : name;
    }
}
