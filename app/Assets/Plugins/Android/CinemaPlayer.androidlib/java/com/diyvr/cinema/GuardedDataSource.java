package com.diyvr.cinema;

import android.net.Uri;

import androidx.annotation.NonNull;
import androidx.annotation.Nullable;
import androidx.annotation.OptIn;
import androidx.media3.common.util.UnstableApi;
import androidx.media3.datasource.DataSource;
import androidx.media3.datasource.DataSpec;
import androidx.media3.datasource.TransferListener;

import java.io.IOException;
import java.net.Inet6Address;
import java.net.InetAddress;
import java.util.List;
import java.util.Map;

/**
 * Wraps the normal data source and refuses PLAIN http to anything that is not on a private network. The app manifest
 * switches Android's cleartext check off for the whole app (the network security config cannot match address ranges),
 * so this is where "home server on the local network only" is enforced. https, file and content addresses pass.
 */
@OptIn(markerClass = UnstableApi.class)
final class GuardedDataSource implements DataSource {
    private final DataSource inner;

    GuardedDataSource(DataSource inner) {
        this.inner = inner;
    }

    @Override
    public void addTransferListener(@NonNull TransferListener listener) {
        inner.addTransferListener(listener);
    }

    @Override
    public long open(@NonNull DataSpec dataSpec) throws IOException {
        Uri uri = dataSpec.uri;
        if ("http".equalsIgnoreCase(uri.getScheme())) {
            String host = uri.getHost();
            if (!isPrivateHost(host)) {
                throw new IOException("plain http is only allowed on the home network; use https for this address");
            }
        }
        return inner.open(dataSpec);
    }

    @Override
    public int read(@NonNull byte[] buffer, int offset, int length) throws IOException {
        return inner.read(buffer, offset, length);
    }

    @Nullable
    @Override
    public Uri getUri() {
        return inner.getUri();
    }

    @NonNull
    @Override
    public Map<String, List<String>> getResponseHeaders() {
        return inner.getResponseHeaders();
    }

    @Override
    public void close() throws IOException {
        inner.close();
    }

    /** True when every address the host name resolves to is private, loopback or link-local. Mirrors LanUrlPolicy.cs. */
    static boolean isPrivateHost(@Nullable String host) {
        if (host == null || host.isEmpty()) {
            return false;
        }
        try {
            InetAddress[] all = InetAddress.getAllByName(host);
            if (all.length == 0) {
                return false;
            }
            for (InetAddress a : all) {
                if (!isPrivate(a)) {
                    return false;
                }
            }
            return true;
        } catch (IOException e) {
            return false;
        }
    }

    private static boolean isPrivate(InetAddress a) {
        if (a.isLoopbackAddress() || a.isLinkLocalAddress() || a.isSiteLocalAddress()) {
            return true;
        }
        byte[] b = a.getAddress();
        if (a instanceof Inet6Address) {
            return (b[0] & 0xFE) == 0xFC; // fc00::/7 unique local
        }
        return (b[0] & 0xFF) == 100 && (b[1] & 0xC0) == 64; // 100.64.0.0/10 (Tailscale, carrier-grade NAT)
    }
}
