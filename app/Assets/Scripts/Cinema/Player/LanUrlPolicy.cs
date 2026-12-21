using System;
using System.Collections.Generic;
using System.Text;

namespace DiyVr.Movies
{
    /// <summary>
    /// Plain http is allowed only for private network addresses (the home media server). This is the early check with
    /// a friendly message; the player itself enforces the same rule again after the name is looked up
    /// (GuardedDataSource.java), which is the one that cannot be bypassed. https, file and content addresses are fine.
    /// </summary>
    public static class LanUrlPolicy
    {
        /// <summary>Returns null when the address may be opened, otherwise a plain-language reason.</summary>
        public static string Check(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "no address given";
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return "that is not a valid address";
            string scheme = uri.Scheme.ToLowerInvariant();
            if (scheme == "https" || scheme == "file" || scheme == "content") return null;
            if (scheme != "http") return "unsupported address type: " + scheme;
            return IsPrivateHostName(uri.Host) ? null : "plain http is only allowed on the home network; use https for " + uri.Host;
        }

        /// <summary>
        /// True for 10/8, 172.16/12, 192.168/16, 127/8, 169.254/16, 100.64/10, IPv6 loopback, fc00::/7, fe80::/10,
        /// "localhost", "*.local", "*.lan", and single-label names (like "nas" or "jellyfin"). Other names are
        /// undecided here and are accepted by this early check, then judged by the player after the lookup.
        /// </summary>
        public static bool IsPrivateHostName(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            host = host.Trim('[', ']').ToLowerInvariant();
            System.Net.IPAddress ip;
            if (System.Net.IPAddress.TryParse(host, out ip)) return IsPrivateAddress(ip);
            if (host == "localhost" || host.EndsWith(".local") || host.EndsWith(".lan") || host.EndsWith(".home.arpa") || host.EndsWith(".internal"))
                return true;
            if (host.IndexOf('.') < 0) return true; // single label
            return true; // a real DNS name: the player checks what it resolves to
        }

        public static bool IsPrivateAddress(System.Net.IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            if (b.Length == 4)
            {
                if (b[0] == 10 || b[0] == 127) return true;
                if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
                if (b[0] == 192 && b[1] == 168) return true;
                if (b[0] == 169 && b[1] == 254) return true;
                if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;
                return false;
            }
            if (System.Net.IPAddress.IsLoopback(ip)) return true;
            if ((b[0] & 0xFE) == 0xFC) return true;            // fc00::/7
            if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return true; // fe80::/10
            return false;
        }
    }

    /// <summary>Packs request headers into the "Name: value" lines the Java player reads.</summary>
    public static class HeaderCodec
    {
        /// <summary>Lines of "Name: value". Entries with a bad name or a line break in the value are dropped (no header injection).</summary>
        public static string Encode(IDictionary<string, string> headers)
        {
            if (headers == null || headers.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            foreach (var kv in headers)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                if (kv.Key.IndexOfAny(new[] { ':', '\r', '\n' }) >= 0) continue;
                if (kv.Value.IndexOfAny(new[] { '\r', '\n' }) >= 0) continue;
                sb.Append(kv.Key.Trim()).Append(": ").Append(kv.Value.Trim()).Append('\n');
            }
            return sb.ToString();
        }
    }
}
