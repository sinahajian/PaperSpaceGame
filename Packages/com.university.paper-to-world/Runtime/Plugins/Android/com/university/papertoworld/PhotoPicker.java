package com.university.papertoworld;

import android.app.Activity;
import android.app.Fragment;
import android.content.Intent;
import android.content.ClipData;
import android.provider.MediaStore;
import android.Manifest;
import android.content.pm.PackageManager;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.ImageDecoder;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import com.unity3d.player.UnityPlayer;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;

/** System document picker; no broad photo-library or storage permission is required. */
public final class PhotoPicker extends Fragment {
    private static final int REQUEST = 7452;
    private String receiver;
    private Uri captureUri;
    private boolean capture;

    public static void pick(final Activity activity, final String receiver) { launch(activity, receiver, false); }
    public static void capture(final Activity activity, final String receiver) { launch(activity, receiver, true); }
    private static void launch(final Activity activity, final String receiver, final boolean capture) {
        activity.runOnUiThread(() -> {
            PhotoPicker fragment = new PhotoPicker();
            Bundle arguments = new Bundle();
            arguments.putString("receiver", receiver);
            arguments.putBoolean("capture", capture);
            fragment.setArguments(arguments);
            activity.getFragmentManager().beginTransaction().add(fragment, "PaperToWorldPicker").commit();
        });
    }

    @Override public void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        receiver = getArguments().getString("receiver");
        capture = getArguments().getBoolean("capture", false);
        if (savedInstanceState != null) {
            String uri = savedInstanceState.getString("captureUri");
            if (uri != null) captureUri = Uri.parse(uri);
            return;
        }
        if (capture && Build.VERSION.SDK_INT >= 23 && getActivity().checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[] { Manifest.permission.CAMERA }, REQUEST);
            return;
        }
        open();
    }

    @Override public void onSaveInstanceState(Bundle state) {
        super.onSaveInstanceState(state);
        if (captureUri != null) state.putString("captureUri", captureUri.toString());
    }

    @Override public void onRequestPermissionsResult(int request, String[] permissions, int[] results) {
        if (request != REQUEST) return;
        if (results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED) open();
        else finish("error:Camera permission denied. You can still import from the gallery.");
    }

    private void open() {
        try {
            if (capture) {
                File photo = new File(getActivity().getCacheDir(), "paper-camera.jpg");
                if (photo.exists() && !photo.delete()) throw new IllegalStateException("Could not clear previous capture");
                captureUri = new Uri.Builder().scheme("content").authority(getActivity().getPackageName() + ".paper.camera").appendPath("paper-camera.jpg").build();
                Intent camera = new Intent(MediaStore.ACTION_IMAGE_CAPTURE);
                camera.putExtra(MediaStore.EXTRA_OUTPUT, captureUri);
                camera.setClipData(ClipData.newRawUri("Paper photo", captureUri));
                camera.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
                startActivityForResult(camera, REQUEST);
                return;
            }
            Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            intent.addCategory(Intent.CATEGORY_OPENABLE);
            intent.setType("image/*");
            startActivityForResult(intent, REQUEST);
        } catch (Exception exception) { finish(capture ? "error:Could not open the phone camera. Try importing a photo from the gallery." : "error:Could not open photo picker."); }
    }

    @Override public void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request != REQUEST) return;
        if (result != Activity.RESULT_OK || (!capture && (data == null || data.getData() == null))) {
            finish("cancel:"); return;
        }
        final Activity activity = getActivity();
        final Uri uri = capture ? captureUri : data.getData();
        new Thread(() -> {
            Bitmap bitmap = null;
            try {
                if (Build.VERSION.SDK_INT >= 28) {
                    bitmap = ImageDecoder.decodeBitmap(ImageDecoder.createSource(activity.getContentResolver(), uri),
                        (decoder, info, source) -> {
                            int width = info.getSize().getWidth(), height = info.getSize().getHeight();
                            float scale = Math.min(1f, 2048f / Math.max(width, height));
                            decoder.setTargetSize(Math.max(1, Math.round(width * scale)), Math.max(1, Math.round(height * scale)));
                            decoder.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE);
                        }); // ImageDecoder applies EXIF orientation.
                } else {
                    BitmapFactory.Options options = new BitmapFactory.Options();
                    options.inJustDecodeBounds = true;
                    try (InputStream stream = activity.getContentResolver().openInputStream(uri)) {
                        BitmapFactory.decodeStream(stream, null, options);
                    }
                    options.inSampleSize = 1;
                    while (Math.max(options.outWidth, options.outHeight) / options.inSampleSize > 2048)
                        options.inSampleSize *= 2;
                    options.inJustDecodeBounds = false;
                    try (InputStream stream = activity.getContentResolver().openInputStream(uri)) {
                        bitmap = BitmapFactory.decodeStream(stream, null, options);
                    }
                }
                if (bitmap == null) throw new IllegalArgumentException("Invalid image");
                File file = new File(activity.getCacheDir(), "paper-to-world-photo.png");
                try (FileOutputStream output = new FileOutputStream(file)) {
                    if (!bitmap.compress(Bitmap.CompressFormat.PNG, 100, output))
                        throw new IllegalStateException("Could not encode image");
                }
                activity.runOnUiThread(() -> finish("ok:" + file.getAbsolutePath()));
            } catch (Exception exception) {
                activity.runOnUiThread(() -> finish("error:Could not read the selected photo."));
            } finally { if (bitmap != null) bitmap.recycle(); }
        }, "PaperToWorldPhoto").start();
    }

    private void finish(String result) {
        if (capture && getActivity() != null) new File(getActivity().getCacheDir(), "paper-camera.jpg").delete();
        UnityPlayer.UnitySendMessage(receiver, "OnPhotoPicked", result);
        if (getActivity() != null) getActivity().getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
    }
}
