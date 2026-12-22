package com.diyvr.eyecameras;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.graphics.PixelFormat;
import android.hardware.usb.UsbConstants;
import android.hardware.usb.UsbDevice;
import android.hardware.usb.UsbManager;
import android.media.Image;
import android.media.ImageReader;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;

import com.serenegiant.usb.Size;
import com.serenegiant.usb.USBMonitor;
import com.serenegiant.usb.UVCCamera;
import com.serenegiant.usb.UVCParam;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileReader;
import java.nio.ByteBuffer;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.atomic.AtomicLong;

/**
 * Thin layer between Unity and the UVC library. All decisions (which format, which eye, what to say) are made in C#.
 * Every library call runs on one thread of our own. Pictures live in memory only: never saved, logged or sent.
 */
public final class EyeCameraHost {
    /** Called (from a Java thread) when there is something new for {@link #poll()}. */
    public interface Listener { void onEvent(); }

    private static final int SLOTS = 2;
    private static final char SEP = '\u001f';

    /** One open camera: the newest brightness picture only. */
    private static final class Slot {
        String name;            // device name, null = free
        UVCCamera camera;
        ImageReader sink;
        byte[] back;            // written by the camera thread
        byte[] front;           // newest complete picture
        ByteBuffer shared;      // what C# reads, only written inside latest()
        long number, nanos;
        int length;
    }

    private final Context context;
    private final Listener listener;
    private final UsbManager usb;
    private final HandlerThread thread = new HandlerThread("diyvr-eyes");
    private final Handler handler;
    private final Slot[] slots = new Slot[SLOTS];
    private final ConcurrentLinkedQueue<String> events = new ConcurrentLinkedQueue<>();
    private final AtomicLong frames = new AtomicLong();
    private final Map<String, USBMonitor.UsbControlBlock> blocks = new HashMap<>();
    private USBMonitor monitor;
    private BroadcastReceiver receiver;

    public EyeCameraHost(Context context, Listener listener) {
        this.context = context.getApplicationContext();
        this.listener = listener;
        usb = (UsbManager) this.context.getSystemService(Context.USB_SERVICE);
        for (int i = 0; i < SLOTS; i++) slots[i] = new Slot();
        thread.start();
        handler = new Handler(thread.getLooper());
    }

    /** Listen for plugging and unplugging, then report what is there now. Nothing is polled. */
    public void start() {
        post("", new Work() { public void run() {
            if (usb == null) { emit("error", "", "this phone has no USB host support"); return; }
            if (receiver == null) {
                receiver = new BroadcastReceiver() {
                    @Override public void onReceive(Context c, Intent i) {
                        post("", new Work() { public void run() { refreshNow(); } });
                    }
                };
                IntentFilter filter = new IntentFilter(UsbManager.ACTION_USB_DEVICE_ATTACHED);
                filter.addAction(UsbManager.ACTION_USB_DEVICE_DETACHED);
                if (Build.VERSION.SDK_INT >= 33) context.registerReceiver(receiver, filter, null, handler, Context.RECEIVER_NOT_EXPORTED);
                else context.registerReceiver(receiver, filter, null, handler);
            }
            refreshNow();
        }});
    }

    public void refresh() {
        post("", new Work() { public void run() { if (receiver != null) refreshNow(); } });
    }

    public void stop() {
        post("", new Work() { public void run() {
            if (receiver != null) { context.unregisterReceiver(receiver); receiver = null; }
            for (int i = 0; i < SLOTS; i++) release(i);
            dropMonitor();
        }});
    }

    /** Ask Android for this device (it shows its own question) and open it. Answers: opened, denied or error. */
    public void open(final String name) {
        post(name, new Work() { public void run() {
            UsbDevice device = find(name);
            if (device == null) { emit("error", name, "unplugged"); return; }
            if (monitor == null) {
                monitor = new USBMonitor(context, new Connection(), handler);
                monitor.register();
            }
            monitor.requestPermission(device);
        }});
    }

    /** Start pictures with a format C# picked from the "opened" event. Answers: started or error. */
    public void stream(final String name, final int slot, final int type, final int width, final int height, final int fps) {
        post(name, new Work() { public void run() {
            release(slot);
            USBMonitor.UsbControlBlock block = blocks.get(name);
            if (block == null) { emit("error", name, "not open"); return; }
            final Slot s = slots[slot];
            UVCCamera camera = new UVCCamera(new UVCParam());
            s.camera = camera;
            s.name = name;
            int result = camera.open(block);
            if (result != 0) throw new IllegalStateException("open failed " + result);
            camera.setPreviewSize(width, height, type, fps);
            // The library only runs its picture thread when it has somewhere to draw: give it a sink we throw away.
            s.sink = ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 3);
            s.sink.setOnImageAvailableListener(new ImageReader.OnImageAvailableListener() {
                @Override public void onImageAvailable(ImageReader reader) {
                    try { Image image = reader.acquireLatestImage(); if (image != null) image.close(); }
                    catch (Throwable ignored) { /* closing down */ }
                }
            }, handler);
            camera.setPreviewDisplay(s.sink.getSurface());
            final int size = width * height;
            synchronized (s) {
                s.back = new byte[size];
                s.front = new byte[size];
                s.length = size;
                s.shared = ByteBuffer.allocateDirect(size);
                s.number = 0;
            }
            camera.setFrameCallback(frame -> {
                try {
                    // NV21 starts with the brightness plane; the rest (colour) is never read.
                    synchronized (s) {
                        if (s.back == null || frame.capacity() < s.back.length) return;
                        frame.position(0);
                        frame.get(s.back, 0, s.back.length);
                        byte[] t = s.front; s.front = s.back; s.back = t;
                        s.number = frames.incrementAndGet();
                        s.nanos = System.nanoTime(); // monotonic clock, not Unity's time
                    }
                } catch (Throwable ignored) { /* drop this picture */ }
            }, UVCCamera.PIXEL_FORMAT_NV21);
            camera.startPreview();
            emit("started", name, Integer.toString(slot));
        }});
    }

    public void close(final int slot) {
        post("", new Work() { public void run() { release(slot); }});
    }

    /** Stop for good and end our thread. */
    public void dispose() {
        stop();
        handler.post(new Runnable() { @Override public void run() { thread.quitSafely(); } });
    }

    /** Next event as kind, device name and details separated by U+001F, or null. */
    public String poll() { return events.poll(); }

    /** The direct buffer of a slot, valid after "started". */
    public ByteBuffer buffer(int slot) {
        Slot s = slots[slot];
        synchronized (s) { return s.shared; }
    }

    /** Copies the newest picture into buffer(slot) if it is newer than last. Returns its number, or 0. */
    public long latest(int slot, long last) {
        Slot s = slots[slot];
        synchronized (s) {
            if (s.shared == null || s.number == 0 || s.number == last) return 0;
            s.shared.position(0);
            s.shared.put(s.front, 0, s.length);
            return s.number;
        }
    }

    public long latestNanos(int slot) {
        Slot s = slots[slot];
        synchronized (s) { return s.nanos; }
    }

    // ---- everything below runs on our thread ----

    private final class Connection implements USBMonitor.OnDeviceConnectListener {
        @Override public void onAttach(UsbDevice device) { }
        @Override public void onDetach(UsbDevice device) { }
        @Override public void onDeviceClose(UsbDevice device, USBMonitor.UsbControlBlock block) { }

        @Override public void onDeviceOpen(final UsbDevice device, final USBMonitor.UsbControlBlock block, boolean createNew) {
            post(device.getDeviceName(), new Work() { public void run() {
                String name = device.getDeviceName();
                blocks.put(name, block);
                UVCCamera probe = new UVCCamera(new UVCParam());
                StringBuilder formats = new StringBuilder();
                try {
                    int result = probe.open(block);
                    if (result != 0) throw new IllegalStateException("open failed " + result);
                    List<Size> sizes = probe.getSupportedSizeList();
                    for (Size size : sizes) {
                        formats.append(size.type).append(':').append(size.width).append(':').append(size.height).append(':');
                        if (size.fpsList == null || size.fpsList.isEmpty()) formats.append(size.fps);
                        else for (int i = 0; i < size.fpsList.size(); i++) formats.append(i == 0 ? "" : ",").append(size.fpsList.get(i));
                        formats.append(';');
                    }
                } finally {
                    probe.destroy();
                }
                String serial = "";
                try { serial = device.getSerialNumber(); } catch (Throwable ignored) { /* not readable */ }
                emit("opened", name, (serial == null ? "" : serial) + SEP + formats);
            }});
        }

        @Override public void onCancel(UsbDevice device) {
            if (device != null) emit("denied", device.getDeviceName(), "");
        }

        @Override public void onError(UsbDevice device, USBMonitor.USBException e) {
            if (device != null) emit("error", device.getDeviceName(), "USB open failed");
        }
    }

    private void refreshNow() {
        StringBuilder list = new StringBuilder();
        Map<String, UsbDevice> present = usb.getDeviceList() == null ? new HashMap<>() : usb.getDeviceList();
        for (UsbDevice device : present.values()) {
            if (!isCamera(device)) continue;
            list.append(device.getDeviceName()).append('|')
                .append(Integer.toHexString(device.getVendorId())).append(':').append(Integer.toHexString(device.getProductId()))
                .append('|').append(portPath(device.getDeviceName())).append(';');
        }
        for (int i = 0; i < SLOTS; i++)
            if (slots[i].name != null && !present.containsKey(slots[i].name)) release(i);
        blocks.keySet().retainAll(present.keySet());
        if (list.length() == 0) dropMonitor();
        emit("devices", "", list.toString());
    }

    private static boolean isCamera(UsbDevice device) {
        for (int i = 0; i < device.getInterfaceCount(); i++)
            if (device.getInterface(i).getInterfaceClass() == UsbConstants.USB_CLASS_VIDEO) return true;
        return false;
    }

    private UsbDevice find(String name) {
        return usb.getDeviceList().get(name);
    }

    /** "1-1.2" (bus-port.port) from sysfs. Many phones forbid apps to read it: then "". */
    private static String portPath(String deviceName) {
        try {
            String[] parts = deviceName.split("/");
            int bus = Integer.parseInt(parts[parts.length - 2]);
            int dev = Integer.parseInt(parts[parts.length - 1]);
            File[] entries = new File("/sys/bus/usb/devices").listFiles();
            if (entries == null) return "";
            for (File entry : entries)
                if (readInt(new File(entry, "busnum")) == bus && readInt(new File(entry, "devnum")) == dev) return entry.getName();
        } catch (Throwable ignored) { /* not allowed */ }
        return "";
    }

    private static int readInt(File file) {
        try (BufferedReader reader = new BufferedReader(new FileReader(file))) {
            return Integer.parseInt(reader.readLine().trim());
        } catch (Throwable t) {
            return -1;
        }
    }

    private void release(int slot) {
        Slot s = slots[slot];
        UVCCamera camera = s.camera;
        ImageReader sink = s.sink;
        s.camera = null;
        s.sink = null;
        s.name = null;
        synchronized (s) {
            s.back = null;
            s.front = null;
            s.number = 0;
            // s.shared stays: C# may still hold its address until it asks for the new one.
        }
        try { if (camera != null) camera.destroy(); } catch (Throwable ignored) { /* already gone */ }
        try { if (sink != null) sink.close(); } catch (Throwable ignored) { /* already gone */ }
    }

    private void dropMonitor() {
        blocks.clear();
        USBMonitor m = monitor;
        monitor = null;
        if (m != null) m.destroy();
    }

    private abstract static class Work { public abstract void run() throws Exception; }

    private void post(final String name, final Work work) {
        handler.post(new SafeTask() {
            @Override void work() throws Exception { work.run(); }
            @Override void failed(Throwable t) { emit("error", name, t.getClass().getSimpleName()); }
        });
    }

    private void emit(String kind, String name, String detail) {
        events.add(kind + SEP + name + SEP + detail);
        listener.onEvent();
    }
}
