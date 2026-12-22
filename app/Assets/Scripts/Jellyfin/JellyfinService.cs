using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace DiyVr.Jellyfin
{
    public struct HttpResult
    {
        public long Status;
        public string Text;
        public string Error;   // null when the request itself worked (a 404 is not an Error, check Status)
        public bool Ok { get { return Error == null && Status >= 200 && Status < 300; } }
    }

    public sealed class FoundServer
    {
        public string Url;
        public string Name;
        public string Id;
    }

    /// <summary>
    /// Everything that touches the network or the phone: sending requests (UnityWebRequest), the plain-http-only-on-the-home-network
    /// rule, the remembered server and sign-in, discovery, Quick Connect, sign-out and poster downloads. The logic itself
    /// (what to ask, how to read the answer) is in the Client folder and is tested without a phone.
    /// </summary>
    public sealed class JellyfinService : MonoBehaviour
    {
        public static JellyfinService Instance { get; private set; }

        private const float LanCacheSeconds = 60f;
        private const int PosterCap = 16;

        public StoredState State { get; private set; }
        public JellyfinApi Api { get; private set; }
        public ClientIdentity Identity { get; private set; }
        public readonly QuickConnectFlow QuickConnect = new QuickConnectFlow();
        public readonly List<FoundServer> Found = new List<FoundServer>();
        public bool Searching { get; private set; }
        public string ServerLabel { get { return State == null ? string.Empty : string.IsNullOrEmpty(State.ServerName) ? "server" : State.ServerName; } }
        public bool SignedIn { get { return State != null && State.SignedIn; } }
        /// <summary>A short, token-free sentence for the home tile and the panels.</summary>
        public string Status { get; private set; } = "Not connected";

        /// <summary>The server said the token is no longer valid (signed out elsewhere).</summary>
        public event Action SessionLost;

        private JellyfinStore _store;
        private readonly Dictionary<string, float> _lanOk = new Dictionary<string, float>();
        private readonly ConcurrentQueue<string> _discoveryReplies = new ConcurrentQueue<string>();
        private readonly Dictionary<string, Texture2D> _posters = new Dictionary<string, Texture2D>();
        private readonly HashSet<string> _posterPending = new HashSet<string>();
        private readonly LruKeys _posterLru = new LruKeys(PosterCap);
        private volatile bool _discoveryRunning;
        private bool _qcBusy;

        public int PosterCount { get { return _posters.Count; } }

        private void Awake() { Instance = this; }
        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearPosters();
        }

        /// <summary>Loads what was remembered. <paramref name="privateRoot"/> null = the app's private folder. Called once by the bootstrap; tests pass a temp folder.</summary>
        public void Init(string privateRoot = null)
        {
            _store = new JellyfinStore(privateRoot ?? PrivateRoot());
            State = _store.Load();
            Identity = new ClientIdentity { Device = SafeDeviceName(), DeviceId = State.DeviceId, Version = Application.version };
            Api = new JellyfinApi(State.ServerUrl, Identity) { Token = State.Token, UserId = State.UserId };
            Status = State.SignedIn ? "Signed in" : string.IsNullOrEmpty(State.ServerUrl) ? "Not connected" : "Sign in needed";
            _store.Save(State); // keeps the device id
        }

        private static string SafeDeviceName()
        {
            string m = SystemInfo.deviceModel;
            return string.IsNullOrEmpty(m) || m == "n/a" ? "Phone" : m;
        }

        /// <summary>The app's own folder that other apps cannot read. On Android the internal files folder (the default persistent folder is on shared storage).</summary>
        public static string PrivateRoot()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var dir = activity.Call<AndroidJavaObject>("getFilesDir"))
                    return dir.Call<string>("getAbsolutePath");
            }
            catch (Exception) { /* fall through */ }
#endif
            return Application.persistentDataPath;
        }

        // ---- server and sign-in state ------------------------------------------------------------------------

        public void UseServer(string baseUrl, string name)
        {
            bool different = State.ServerUrl != baseUrl;
            if (different) State.ClearSession();
            State.ServerUrl = baseUrl;
            State.ServerName = name ?? State.ServerName;
            State.Remember(baseUrl, name);
            _store.Save(State);
            Api = new JellyfinApi(baseUrl, Identity) { Token = State.Token, UserId = State.UserId };
            Status = State.SignedIn ? "Signed in" : "Sign in needed";
        }

        /// <summary>Forgets the sign-in here and ends the session on the server (best effort; the local sign-out always happens).</summary>
        public void SignOut(Action done = null)
        {
            if (State.SignedIn) Send(Api.Logout(), r => { });
            State.ClearSession();
            Api.Token = null; Api.UserId = null;
            _store.Save(State);
            Status = "Signed out";
            if (done != null) done();
        }

        // ---- sending --------------------------------------------------------------------------------------------

        /// <summary>Sends a request and calls <paramref name="done"/> on the main thread. Never throws; never logs the address or token.</summary>
        public void Send(HttpSpec spec, Action<HttpResult> done)
        {
            string auth = spec.Auth && Api != null ? Api.AuthHeader() : null; // read now: a sign-out right after must not drop it
            bool hadToken = Api != null && !string.IsNullOrEmpty(Api.Token);
            StartCoroutine(SendRoutine(spec, auth, hadToken, done));
        }

        private IEnumerator SendRoutine(HttpSpec spec, string auth, bool hadToken, Action<HttpResult> done)
        {
            string refusal = null;
            yield return CheckLan(spec.Url, r => refusal = r);
            if (refusal != null) { Finish(done, new HttpResult { Status = 0, Error = refusal }); yield break; }

            using (var req = new UnityWebRequest(spec.Url, spec.Method))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                if (spec.Body != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(spec.Body)) { contentType = "application/json" };
                    req.SetRequestHeader("Content-Type", "application/json");
                }
                req.SetRequestHeader("Accept", "application/json");
                if (auth != null) req.SetRequestHeader("Authorization", auth);
                req.timeout = 20;
                yield return req.SendWebRequest();

                var res = new HttpResult { Status = req.responseCode };
                if (req.result == UnityWebRequest.Result.ConnectionError || req.result == UnityWebRequest.Result.DataProcessingError)
                    res.Error = Redactor.Clean(req.error, Api != null ? Api.Token : null);
                else res.Text = req.downloadHandler.text;
                if (res.Status == 401 && hadToken && spec.Auth && State.SignedIn && !spec.Url.EndsWith("/Sessions/Logout"))
                {
                    State.ClearSession(); Api.Token = null; Api.UserId = null; _store.Save(State);
                    Status = "Signed out by the server";
                    if (SessionLost != null) SessionLost();
                }
                Finish(done, res);
            }
        }

        private static void Finish(Action<HttpResult> done, HttpResult r)
        {
            if (done == null) return;
            try { done(r); } catch (Exception e) { Debug.LogWarning("Jellyfin callback failed: " + e.GetType().Name); }
        }

        // Plain http only to the home network. The name is looked up here and every address it gives must be private.
        private IEnumerator CheckLan(string url, Action<string> result)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) { result("That is not a valid address."); yield break; }
            if (uri.Scheme == "https") { result(null); yield break; }
            if (uri.Scheme != "http") { result("Only http and https addresses work."); yield break; }
            string host = uri.Host.Trim('[', ']');
            float until;
            if (_lanOk.TryGetValue(host, out until) && Time.unscaledTime < until) { result(null); yield break; }
            IPAddress ip;
            IList<IPAddress> addresses;
            if (IPAddress.TryParse(host, out ip)) addresses = new[] { ip };
            else
            {
                var task = Task.Run(() => Dns.GetHostAddresses(host));
                while (!task.IsCompleted) yield return null;
                if (task.IsFaulted) { result("The server's name could not be found."); yield break; }
                addresses = task.Result;
            }
            if (!ServerAddress.AllPrivate(addresses)) { result("Plain http is only allowed on the home network."); yield break; }
            _lanOk[host] = Time.unscaledTime + LanCacheSeconds;
            result(null);
        }

        // ---- posters --------------------------------------------------------------------------------------------

        /// <summary>Gets a small poster. The texture is owned by the cache and destroyed when evicted: use it right away, do not keep it.</summary>
        public void GetPoster(ItemDto item, Action<Texture2D> done)
        {
            if (item == null || !item.HasPoster || Api == null) { done(null); return; }
            string key = item.Id + "/" + item.ImageTags.Primary;
            Texture2D t;
            if (_posters.TryGetValue(key, out t) && t != null) { _posterLru.Touch(key); done(t); return; }
            if (!_posterPending.Add(key)) { done(null); return; }
            HttpSpec spec = Api.Poster(item);
            StartCoroutine(PosterRoutine(key, spec, Api.AuthHeader(), done));
        }

        private IEnumerator PosterRoutine(string key, HttpSpec spec, string auth, Action<Texture2D> done)
        {
            string refusal = null;
            yield return CheckLan(spec.Url, r => refusal = r);
            Texture2D tex = null;
            if (refusal == null)
            {
                using (var req = UnityWebRequest.Get(spec.Url))
                {
                    req.SetRequestHeader("Authorization", auth);
                    req.timeout = 15;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        byte[] bytes = req.downloadHandler.data;
                        // Small poster only; a huge answer is refused. markNonReadable frees the CPU copy.
                        if (bytes != null && bytes.Length > 0 && bytes.Length < 2000000)
                        {
                            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                            if (t.LoadImage(bytes, true)) tex = t; else Destroy(t);
                        }
                    }
                }
            }
            _posterPending.Remove(key);
            if (tex != null)
            {
                tex.name = "JellyfinPoster";
                _posters[key] = tex;
                var dropped = _posterLru.Touch(key);
                if (dropped != null)
                    foreach (string k in dropped)
                    {
                        Texture2D old;
                        if (_posters.TryGetValue(k, out old)) { _posters.Remove(k); if (old != null) Destroy(old); }
                    }
            }
            done(tex);
        }

        public void ClearPosters()
        {
            foreach (var kv in _posters) if (kv.Value != null) Destroy(kv.Value);
            _posters.Clear();
            _posterLru.Clear();
        }

        // ---- discovery ------------------------------------------------------------------------------------------

        /// <summary>Broadcasts "Who is JellyfinServer?" on port 7359 and collects the answers for about 3 seconds. Replies are unicast, so Android needs no multicast lock.</summary>
        public void StartDiscovery()
        {
            if (_discoveryRunning) return;
            Found.Clear();
            _discoveryRunning = true;
            Searching = true;
            Task.Run(() => DiscoveryWork());
        }

        private void DiscoveryWork()
        {
            try
            {
                using (var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)))
                {
                    udp.EnableBroadcast = true;
                    byte[] msg = Encoding.UTF8.GetBytes(DiscoveryMath.Question);
                    var targets = new List<IPAddress> { IPAddress.Broadcast };
                    try
                    {
                        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                        {
                            if (ni.OperationalStatus != OperationalStatus.Up) continue;
                            foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                            {
                                if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                                var b = DiscoveryMath.BroadcastOf(ua.Address, ua.IPv4Mask);
                                if (b != null && !targets.Contains(b)) targets.Add(b);
                            }
                        }
                    }
                    catch (Exception) { /* the plain broadcast address still works */ }

                    long end = Environment.TickCount + 3000;
                    int sends = 0;
                    long nextSend = Environment.TickCount;
                    Task<UdpReceiveResult> rx = null; // one receive at a time: a timed-out receive would swallow the next reply
                    while (Environment.TickCount < end)
                    {
                        if (sends < 2 && Environment.TickCount >= nextSend)
                        {
                            foreach (var t in targets) { try { udp.Send(msg, msg.Length, new IPEndPoint(t, DiscoveryMath.Port)); } catch (Exception) { } }
                            sends++; nextSend = Environment.TickCount + 900;
                        }
                        if (rx == null) rx = udp.ReceiveAsync();
                        if (!rx.Wait(300)) continue;
                        _discoveryReplies.Enqueue(Encoding.UTF8.GetString(rx.Result.Buffer));
                        rx = null;
                    }
                    if (rx != null) rx.ContinueWith(t => { var ignored = t.Exception; }); // the socket closes under it
                }
            }
            catch (Exception) { /* no network: the list stays empty */ }
            finally { _discoveryRunning = false; }
        }

        // ---- Quick Connect --------------------------------------------------------------------------------------

        public void StartQuickConnect()
        {
            if (Api == null || string.IsNullOrEmpty(State.ServerUrl)) return;
            QuickConnect.Start(Time.unscaledTime);
            _qcBusy = true;
            Send(Api.QuickConnectEnabled(), r =>
            {
                _qcBusy = false;
                bool? on = r.Ok ? JellyfinJson.ParseBool(r.Text) : null;
                if (on == null) { QuickConnect.OnEnabled(true); } // an old or odd server: just try
                else QuickConnect.OnEnabled(on.Value);
                if (QuickConnect.State == QcState.Initiating) InitiateQuickConnect();
            });
        }

        private void InitiateQuickConnect()
        {
            _qcBusy = true;
            Send(Api.QuickConnectInitiate(), r =>
            {
                _qcBusy = false;
                var d = r.Ok ? JellyfinJson.ParseQuickConnect(r.Text) : null;
                if (d == null)
                {
                    if (r.Status == 401 || r.Status == 403) QuickConnect.OnDisabledWhileInitiating();
                    QuickConnect.OnFailedIfInitiating(r.Error ?? "The server did not give a code.");
                }
                else QuickConnect.OnInitiated(d.Code, d.Secret, Time.unscaledTime);
            });
        }

        private void PumpQuickConnect()
        {
            var qc = QuickConnect;
            qc.Tick(Time.unscaledTime);
            if (_qcBusy) return;
            if (qc.ShouldPoll(Time.unscaledTime))
            {
                _qcBusy = true;
                Send(Api.QuickConnectCheck(qc.Secret), r =>
                {
                    _qcBusy = false;
                    var d = r.Ok ? JellyfinJson.ParseQuickConnect(r.Text) : null;
                    if (d == null) qc.OnPollFailed(r.Status);
                    else qc.OnPolled(d.Authenticated);
                });
            }
            else if (qc.State == QcState.Authorizing)
            {
                _qcBusy = true;
                Send(Api.AuthenticateWithQuickConnect(qc.Secret), r =>
                {
                    _qcBusy = false;
                    var auth = r.Ok ? JellyfinJson.ParseAuth(r.Text) : null;
                    if (auth == null || string.IsNullOrEmpty(auth.User.Id)) { qc.OnFailed("The server did not accept the sign-in."); return; }
                    State.Token = auth.AccessToken; State.UserId = auth.User.Id; State.UserName = auth.User.Name;
                    Api.Token = State.Token; Api.UserId = State.UserId;
                    _store.Save(State);
                    Status = "Signed in";
                    qc.OnAuthorized();
                });
            }
        }

        // ---- per frame ------------------------------------------------------------------------------------------

        private void Update()
        {
            string reply;
            while (_discoveryReplies.TryDequeue(out reply))
            {
                string url = ServerAddress.FromDiscovery(JellyfinJson.ParseDiscovery(reply));
                if (url == null) continue;
                bool dup = false;
                foreach (var f in Found) if (f.Url == url) dup = true;
                if (!dup)
                {
                    var d = JellyfinJson.ParseDiscovery(reply);
                    Found.Add(new FoundServer { Url = url, Name = string.IsNullOrEmpty(d.Name) ? url : d.Name, Id = d.Id });
                }
            }
            if (Searching && !_discoveryRunning && _discoveryReplies.IsEmpty) Searching = false;
            if (Api != null && QuickConnect.State != QcState.Idle && !QuickConnect.Finished) PumpQuickConnect();
        }
    }
}
