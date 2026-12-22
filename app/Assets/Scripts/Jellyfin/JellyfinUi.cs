using System;
using System.Collections.Generic;
using DiyVr.Interaction;
using DiyVr.Keyboard;
using DiyVr.Ui;
using UnityEngine;
using DiyVr.Core;

namespace DiyVr.Jellyfin
{
    /// <summary>Finds the head to place panels in front of (the gaze pointer's object, else the main camera).</summary>
    public static class HeadFinder
    {
        private static GazePointer _gaze;
        private static float _next;

        public static Transform Get()
        {
            if (_gaze == null && Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + 1f;
                _gaze = UnityEngine.Object.FindFirstObjectByType<GazePointer>();
            }
            if (_gaze != null) return _gaze.transform;
            return Camera.main != null ? Camera.main.transform : null;
        }
    }

    /// <summary>One line of the browse list.</summary>
    public sealed class BrowseRow
    {
        public string Main;
        public string Second;
        public ItemDto Item;     // null for the fixed rows
        public Action Action;    // for the fixed rows
        public bool Header;
    }

    public enum NodeKind { Root, Continue, NextUp, Children, Search }

    /// <summary>One screen of the browser (what the Back button goes back to).</summary>
    public sealed class BrowseNode
    {
        public NodeKind Kind;
        public string ParentId;
        public string Title;
        public string SortBy = "SortName";
        public string SearchTerm;    // Search only; kept in memory only
        public readonly PagedItems Paged = new PagedItems();
        public List<ItemDto> Views;  // Root only
    }

    /// <summary>
    /// The Jellyfin screens in VR: choose server, Quick Connect code, browse lists and the item page. Everything is controlled
    /// with the gaze + A or pinch; a search or a server address is typed on the VR keyboard. Panels are built once and re-used.
    /// </summary>
    public sealed class JellyfinUi : MonoBehaviour
    {
        public const float PanelWidth = 1.9f;
        public const int VisibleRows = 5;
        public const int OverviewLines = 3;

        public static JellyfinUi Instance { get; private set; }

        public UiPanel ConnectPanel { get; private set; }
        public UiPanel CodePanel { get; private set; }
        public UiPanel BrowsePanel { get; private set; }
        public UiPanel ItemPanel { get; private set; }
        public bool IsOpen { get { return _active != null && _active.IsShown; } }

        private JellyfinService _svc;
        private JellyfinPlayback _play;
        private UiPanel _active;
        private Vector3 _anchorPos, _anchorFwd = Vector3.forward;
        private bool _anchored;

        // connect
        private UiList _serverList;
        private UiLabel _connectStatus;
        private readonly List<FoundServer> _serverRows = new List<FoundServer>();

        // code
        private UiLabel _codeBig, _codeLine1, _codeLine2, _codeStatus;
        private UiButton _codeRetry;
        private QcState _shownQc = QcState.Idle;

        // browse
        private UiLabel _browseTitle, _browseStatus;
        private UiList _browseList;
        private readonly List<BrowseNode> _stack = new List<BrowseNode>();
        private readonly List<BrowseRow> _fixedRows = new List<BrowseRow>();
        private readonly List<BrowseRow> _rows = new List<BrowseRow>();
        private string _browseMessage = string.Empty;

        // item
        private UiLabel _itemTitle, _itemFacts, _itemStatus;
        private readonly UiLabel[] _itemOverview = new UiLabel[OverviewLines];
        private UiButton _itemPlay, _itemFromStart, _itemAudio, _itemSubs;
        private MeshRenderer _poster;
        private Material _posterMat;
        private ItemDto _item;
        private TrackChoices _choices = new TrackChoices();
        private int _itemRequest;

        private void Awake() { Instance = this; }
        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_posterMat != null) Destroy(_posterMat);
        }

        public void Init(JellyfinService service, JellyfinPlayback playback)
        {
            Instance = this;
            _svc = service;
            _play = playback;
            _svc.SessionLost += OnSessionLost;
        }

        /// <summary>Builds every panel (hidden). Public so an EditMode test can run it.</summary>
        public void BuildPanels()
        {
            if (ConnectPanel != null) return;
            BuildConnect();
            BuildCode();
            BuildBrowse();
            BuildItem();
        }

        // ---- opening ---------------------------------------------------------------------------------------------

        /// <summary>The "Movies (Jellyfin)" tile: connect, sign in, or go straight to the browser.</summary>
        public void Open()
        {
            BuildPanels();
            _anchored = false;
            var head = HeadFinder.Get();
            if (head != null) { _anchorPos = head.position; _anchorFwd = head.forward; _anchored = true; }
            if (_svc == null) return;
            if (_svc.SignedIn) ShowBrowser();
            else if (!string.IsNullOrEmpty(_svc.State.ServerUrl)) ShowCode();
            else ShowConnect();
        }

        public void Close() { _paused = null; HideAll(); }

        private void HideAll()
        {
            if (_typing) { _typing = false; VrKeyboard.Close(); }
            if (ConnectPanel != null) ConnectPanel.Hide();
            if (CodePanel != null) CodePanel.Hide();
            if (BrowsePanel != null) BrowsePanel.Hide();
            if (ItemPanel != null) ItemPanel.Hide();
            _active = null;
            if (_svc != null) _svc.ClearPosters();
        }

        private void Activate(UiPanel p)
        {
            if (_active != null && _active != p) _active.Hide();
            _active = p;
            p.Show();
            if (_anchored) p.PlaceInFront(_anchorPos, _anchorFwd);
            else
            {
                var h = HeadFinder.Get();
                if (h != null) p.PlaceInFront(h.position, h.forward);
            }
        }

        // The panel makes way for the keyboard and comes back when it closes.
        private bool _typing;

        private void Type(string title, string text, VrKeyboardOptions options, Action<string> done)
        {
            var back = _active;
            if (back != null) back.Hide();
            Action<string> finish = t =>
            {
                if (!_typing) return; // Jellyfin was closed or re-opened meanwhile
                _typing = false;
                if (back != null && _active == back) Activate(back);
                if (t != null && t.Trim().Length > 0) done(t.Trim());
            };
            VrKeyboard.Open(title, text, options, finish, () => finish(null));
            _typing = true; // after Open: it cancels an older keyboard of ours first
        }

        private void TypeAddress()
        {
            Type("Jellyfin server address", _svc.State.ServerUrl, new VrKeyboardOptions { Layout = VrKeyboardLayout.Address, MaxLength = 200 }, TryServer);
        }

        private void TypeSearch()
        {
            if (ItemPanel != null && ItemPanel.IsShown) return;
            Type("Search films and series", string.Empty, new VrKeyboardOptions { MaxLength = 60 }, Search);
        }

        /// <summary>Shows the matches for a name (tests call it directly).</summary>
        public void Search(string term)
        {
            if (Top != null && Top.Kind == NodeKind.Search) _stack.RemoveAt(_stack.Count - 1);
            Push(new BrowseNode { Kind = NodeKind.Search, Title = "Search: " + term, SearchTerm = term });
        }

        private void OnSessionLost()
        {
            if (IsOpen) { _stack.Clear(); ShowCode(); }
        }

        // ---- connect ---------------------------------------------------------------------------------------------

        private void BuildConnect()
        {
            var p = UiPanel.Create("Jellyfin server", PanelWidth);
            p.AddTitle("Choose your Jellyfin server");
            _serverList = p.AddList(4, BindServer, OnServerSelected);
            _connectStatus = p.AddLabel(string.Empty, true);
            p.AddButton("Type the server address", TypeAddress);
            p.AddButton("Use the address I copied on the phone", UseClipboard);
            p.AddButton("Search again", () => { _svc.StartDiscovery(); RebuildServerRows(); }, 2, 0);
            p.AddButton("Close", Close, 2, 1);
            p.Finish();
            p.Hide();
            ConnectPanel = p;
        }

        private void ShowConnect()
        {
            _svc.StartDiscovery();
            RebuildServerRows();
            _connectStatus.Text = "Looking for servers on your network. Or type the address.";
            Activate(ConnectPanel);
        }

        private void RebuildServerRows()
        {
            _serverRows.Clear();
            foreach (var r in _svc.State.Recent) if (r != null && !string.IsNullOrEmpty(r.Url)) _serverRows.Add(new FoundServer { Url = r.Url, Name = r.Name, Id = "recent" });
            foreach (var f in _svc.Found)
            {
                bool dup = false;
                foreach (var s in _serverRows) if (s.Url == f.Url) dup = true;
                if (!dup) _serverRows.Add(f);
            }
            _serverList.SetCount(_serverRows.Count);
            _shownFound = _svc.Found.Count;
        }

        private int _shownFound;

        private void BindServer(int index, UiListRow row)
        {
            if (index < 0 || index >= _serverRows.Count) return;
            var s = _serverRows[index];
            row.SetContent(string.IsNullOrEmpty(s.Name) ? s.Url : s.Name, s.Id == "recent" ? "last used" : "found", false, true);
        }

        private void OnServerSelected(int index)
        {
            if (index < 0 || index >= _serverRows.Count) return;
            TryServer(_serverRows[index].Url);
        }

        private void UseClipboard()
        {
            string text = GUIUtility.systemCopyBuffer;
            string err;
            string url = ServerAddress.Normalize(text, out err);
            if (url == null) { _connectStatus.Text = "Copied text is not usable: " + err; return; }
            TryServer(url);
        }

        private void TryServer(string url)
        {
            string err;
            string clean = ServerAddress.Normalize(url, out err);
            if (clean == null) { _connectStatus.Text = err; return; }
            _connectStatus.Text = "Contacting the server...";
            var probe = new JellyfinApi(clean, _svc.Identity);
            _svc.Send(probe.PublicInfo(), r =>
            {
                var info = r.Ok ? JellyfinJson.ParsePublicInfo(r.Text) : null;
                if (info == null || string.IsNullOrEmpty(info.ServerName)) { _connectStatus.Text = r.Error != null ? "Could not reach that server." : "That is not a Jellyfin server."; return; }
                _svc.UseServer(clean, info.ServerName);
                if (_svc.SignedIn) ShowBrowser(); else ShowCode();
            });
        }

        // ---- Quick Connect code ----------------------------------------------------------------------------------

        private void BuildCode()
        {
            var p = UiPanel.Create("Jellyfin sign in", PanelWidth);
            p.AddTitle("Sign in with Quick Connect");
            p.AddSpace(0.12f);
            _codeBig = p.AddLabel(string.Empty);
            _codeBig.MainText.transform.localScale = Vector3.one * 2.6f;
            p.AddSpace(0.14f);
            _codeLine1 = p.AddLabel("On a phone or computer open Jellyfin, then", true);
            _codeLine2 = p.AddLabel("user menu > Quick Connect, and type this code.", true);
            _codeStatus = p.AddLabel(string.Empty, true);
            _codeRetry = p.AddButton("New code", StartCode, 2, 0);
            p.AddButton("Other server", () => ShowConnect(), 2, 1);
            p.AddButton("Close", Close);
            p.Finish();
            p.Hide();
            CodePanel = p;
        }

        private void ShowCode()
        {
            Activate(CodePanel);
            StartCode();
        }

        private void StartCode()
        {
            _shownQc = QcState.Idle;
            _codeBig.Text = string.Empty;
            _svc.StartQuickConnect();
            RefreshCode();
        }

        private void RefreshCode()
        {
            var qc = _svc.QuickConnect;
            string code = qc.Code;
            if (!string.IsNullOrEmpty(code) && code.Length == 6) code = code.Substring(0, 3) + " " + code.Substring(3);
            switch (qc.State)
            {
                case QcState.CheckingEnabled:
                case QcState.Initiating: _codeBig.Text = string.Empty; _codeStatus.Text = "Asking the server for a code..."; break;
                case QcState.Waiting: _codeBig.Text = code ?? string.Empty; _codeStatus.Text = "Waiting for you to approve the code..."; break;
                case QcState.Authorizing: _codeBig.Text = code ?? string.Empty; _codeStatus.Text = "Approved. Signing in..."; break;
                case QcState.Disabled: _codeBig.Text = string.Empty; _codeStatus.Text = "Quick Connect is switched off on the server (Dashboard > General)."; break;
                case QcState.Expired: _codeBig.Text = string.Empty; _codeStatus.Text = "The code ran out. Choose New code."; break;
                case QcState.Failed: _codeBig.Text = string.Empty; _codeStatus.Text = qc.Error ?? "Sign-in failed."; break;
                case QcState.Done: _codeStatus.Text = "Signed in."; break;
            }
            _codeRetry.Interactable = qc.State != QcState.Authorizing;
            if (qc.State == QcState.Done && _shownQc != QcState.Done) { _shownQc = qc.State; ShowBrowser(); return; }
            _shownQc = qc.State;
        }

        // ---- browse ----------------------------------------------------------------------------------------------

        private void BuildBrowse()
        {
            var p = UiPanel.Create("Jellyfin", PanelWidth);
            _browseTitle = p.AddTitle("Movies");
            _browseList = p.AddList(VisibleRows, BindBrowse, OnBrowseSelected);
            _browseStatus = p.AddLabel(string.Empty, true);
            p.AddButton("Back", Back, 4, 0);
            p.AddButton("Home", () => ShowBrowser(), 4, 1);
            p.AddButton("Search", TypeSearch, 4, 2);
            p.AddButton("Close", Close, 4, 3);
            p.Finish();
            p.Hide();
            BrowsePanel = p;
        }

        public void ShowBrowser()
        {
            BuildPanels();
            _stack.Clear();
            Push(new BrowseNode { Kind = NodeKind.Root, Title = _svc.ServerLabel });
            Activate(BrowsePanel);
        }

        private BrowseNode Top { get { return _stack.Count > 0 ? _stack[_stack.Count - 1] : null; } }

        private void Push(BrowseNode node)
        {
            _stack.Add(node);
            EnterNode(node);
        }

        private void Back()
        {
            if (ItemPanel != null && ItemPanel.IsShown) { Activate(BrowsePanel); RebuildRows(); return; }
            if (_stack.Count <= 1) { Close(); return; }
            _stack.RemoveAt(_stack.Count - 1);
            EnterNode(Top);
        }

        private void EnterNode(BrowseNode node)
        {
            _browseMessage = string.Empty;
            _browseTitle.Text = node.Title ?? string.Empty;
            _browseList.ScrollBy(-_browseList.Model.Offset);
            if (node.Kind == NodeKind.Root) { BuildRootRows(node); LoadViews(node); }
            else if (node.Paged.Loaded == 0 && !node.Paged.Loading) LoadMore(node);
            RebuildRows();
        }

        private void BuildRootRows(BrowseNode node)
        {
            _fixedRows.Clear();
            _fixedRows.Add(new BrowseRow { Main = "Continue watching", Second = ">", Action = () => Push(new BrowseNode { Kind = NodeKind.Continue, Title = "Continue watching" }) });
            _fixedRows.Add(new BrowseRow { Main = "Next up", Second = ">", Action = () => Push(new BrowseNode { Kind = NodeKind.NextUp, Title = "Next up" }) });
        }

        private void LoadViews(BrowseNode node, bool legacy = false)
        {
            _browseMessage = "Loading libraries...";
            _svc.Send(_svc.Api.Views(legacy), r =>
            {
                if (Top != node) return;
                if (!legacy && r.Status == 404) { LoadViews(node, true); return; }
                var res = r.Ok ? JellyfinJson.ParseItems(r.Text) : null;
                if (res == null) { _browseMessage = r.Error != null ? "Could not reach the server." : "The libraries could not be read."; }
                else { node.Views = res.Items; _browseMessage = res.Items.Count == 0 ? "No libraries found." : string.Empty; }
                RebuildRows();
            });
        }

        private void LoadMore(BrowseNode node)
        {
            var paged = node.Paged;
            if (paged.Loading) return;
            int gen = paged.Generation;
            int start = paged.BeginLoad();
            HttpSpec spec;
            switch (node.Kind)
            {
                case NodeKind.Continue: spec = _svc.Api.ContinueWatching(start); break;
                case NodeKind.NextUp: spec = _svc.Api.NextUp(start); break;
                case NodeKind.Search: spec = _svc.Api.Search(node.SearchTerm, start); break;
                default: spec = _svc.Api.Children(node.ParentId, start, PagedItems.PageSize, node.SortBy); break;
            }
            _browseMessage = "Loading...";
            _svc.Send(spec, r =>
            {
                var res = r.Ok ? JellyfinJson.ParseItems(r.Text) : null;
                if (res == null) { paged.LoadFailed(gen); if (Top == node) _browseMessage = r.Error != null ? "Could not reach the server." : "The list could not be read."; }
                else { paged.AddPage(gen, res); if (Top == node) _browseMessage = paged.Loaded == 0 ? "Nothing here." : string.Empty; }
                if (Top == node) RebuildRows();
            });
        }

        private void RebuildRows()
        {
            var node = Top;
            _rows.Clear();
            if (node == null) { _browseList.SetCount(0); return; }
            if (node.Kind == NodeKind.Root)
            {
                _rows.AddRange(_fixedRows);
                if (node.Views != null)
                {
                    _rows.Add(new BrowseRow { Main = "Libraries", Header = true });
                    foreach (var v in node.Views) _rows.Add(new BrowseRow { Main = v.Name, Second = ">", Item = v });
                }
                _rows.Add(new BrowseRow { Main = "Account", Header = true });
                _rows.Add(new BrowseRow { Main = "Sign out", Second = _svc.State.UserName, Action = DoSignOut });
                _rows.Add(new BrowseRow { Main = "Change server", Action = () => ShowConnect() });
            }
            else
            {
                bool withSeries = node.Kind != NodeKind.Children;
                foreach (var it in node.Paged.Items) _rows.Add(new BrowseRow { Item = it, Main = RowTitle(it, withSeries), Second = RowSecond(it) });
                if (node.Paged.HasMore || node.Paged.Failed)
                    _rows.Add(new BrowseRow { Main = node.Paged.Failed ? "Could not load more. Select to try again." : "Loading more...", Action = () => { node.Paged.Retry(); LoadMore(node); } });
            }
            _browseList.SetCount(_rows.Count);
            _browseList.Refresh();
            _browseStatus.Text = _browseMessage;
        }

        public static string RowTitle(ItemDto it, bool withSeries)
        {
            if (it.Type == "Episode" && withSeries && !string.IsNullOrEmpty(it.SeriesName)) return it.SeriesName + " - " + it.DisplayName;
            return it.DisplayName;
        }

        public static string RowSecond(ItemDto it)
        {
            if (it.UserData != null && it.ResumeSeconds > 30 && it.IsPlayable) return "resume " + JfText.Clock(it.ResumeSeconds);
            if (it.UserData != null && it.UserData.Played && it.IsPlayable) return "watched";
            if (it.IsPlayable) return it.Type == "Movie" && it.ProductionYear > 0 ? it.ProductionYear.ToString() : JfText.Length(it.RuntimeSeconds);
            if (it.ChildCount > 0) return it.ChildCount.ToString();
            return ">";
        }

        private void BindBrowse(int index, UiListRow row)
        {
            if (index < 0 || index >= _rows.Count) return;
            var r = _rows[index];
            row.SetContent(r.Main, r.Second ?? string.Empty, r.Header, !r.Header);
            var node = Top;
            if (node != null && node.Kind != NodeKind.Root && node.Paged.NeedsPage(index)) LoadMore(node);
        }

        private void OnBrowseSelected(int index)
        {
            if (index < 0 || index >= _rows.Count) return;
            var r = _rows[index];
            if (r.Action != null) { r.Action(); return; }
            if (r.Item == null) return;
            if (r.Item.IsPlayable) ShowItem(r.Item);
            else Push(new BrowseNode { Kind = NodeKind.Children, ParentId = r.Item.Id, Title = r.Item.Name, SortBy = SortFor(r.Item) });
        }

        private static string SortFor(ItemDto parent)
        {
            return parent.Type == "Season" ? "ParentIndexNumber,IndexNumber,SortName" : parent.Type == "Series" ? "IndexNumber,SortName" : "SortName";
        }

        private void DoSignOut()
        {
            _svc.SignOut();
            _stack.Clear();
            _browseMessage = string.Empty;
            ShowCode();
        }

        // ---- item page -------------------------------------------------------------------------------------------

        private void BuildItem()
        {
            var p = UiPanel.Create("Jellyfin item", PanelWidth);
            _itemTitle = p.AddTitle(string.Empty);
            _itemFacts = p.AddLabel(string.Empty, true);
            for (int i = 0; i < OverviewLines; i++) _itemOverview[i] = p.AddLabel(string.Empty, true);
            _itemPlay = p.AddButton("Play", () => StartPlay(true), 2, 0);
            _itemFromStart = p.AddButton("From the start", () => StartPlay(false), 2, 1);
            _itemAudio = p.AddButton("Sound", () => { _choices.NextAudio(); RefreshItemButtons(); });
            _itemSubs = p.AddButton("Subtitles", () => { _choices.NextSubtitle(); RefreshItemButtons(); });
            _itemStatus = p.AddLabel(string.Empty, true);
            p.AddButton("Back", Back, 2, 0);
            p.AddButton("Close", Close, 2, 1);
            p.Finish();
            p.Hide();
            ItemPanel = p;

            // The poster floats beside the panel so it never covers a button. The browser works without it.
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _posterMat = new Material(shader) { name = "JellyfinPosterMat" };
                var go = new GameObject("Poster");
                go.transform.SetParent(p.transform, false);
                go.transform.localPosition = new Vector3(PanelWidth * 0.5f + 0.28f, -0.5f, UiTheme.FaceZ);
                go.transform.localScale = new Vector3(0.48f, 0.72f, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = UiVisuals.QuadMesh;
                _poster = go.AddComponent<MeshRenderer>();
                _poster.sharedMaterial = _posterMat;
                _poster.enabled = false;
            }
        }

        private void ShowItem(ItemDto brief)
        {
            int req = ++_itemRequest;
            _item = brief;
            _choices = new TrackChoices();
            HidePoster(); // only a new item hides it: the details arriving later must not
            FillItem(brief, false);
            Activate(ItemPanel);
            _svc.Send(_svc.Api.ItemDetail(brief.Id), r =>
            {
                if (req != _itemRequest) return;
                var res = r.Ok ? JellyfinJson.ParseItems(r.Text) : null;
                if (res == null || res.Items.Count == 0) { _itemStatus.Text = r.Error != null ? "Could not reach the server." : "Could not load the details."; return; }
                _item = res.Items[0];
                _choices = TrackChoices.From(_item.MediaSources.Count > 0 ? _item.MediaSources[0] : null);
                FillItem(_item, true);
            });
            if (brief.HasPoster)
                _svc.GetPoster(brief, tex =>
                {
                    if (req != _itemRequest || tex == null || _poster == null) return;
                    ApplyPoster(tex);
                });
        }

        public bool PosterVisible { get { return _poster != null && _poster.enabled; } }

        public void HidePoster() { if (_poster != null) _poster.enabled = false; }

        public void ApplyPoster(Texture2D tex)
        {
            if (_poster == null || tex == null) return;
            _posterMat.mainTexture = tex;
            _poster.enabled = true;
        }

        /// <summary>Fills the item page texts. Leaves the poster alone.</summary>
        public void FillItem(ItemDto it, bool detailed)
        {
            _itemTitle.Text = it.Type == "Episode" && !string.IsNullOrEmpty(it.SeriesName) ? it.SeriesName : it.Name;
            string facts = JfText.Facts(it);
            if (it.Type == "Episode") facts = (it.ParentIndexNumber > 0 ? "S" + it.ParentIndexNumber + " " : string.Empty) + (it.IndexNumber > 0 ? "E" + it.IndexNumber + "  " : string.Empty) + it.Name + (facts.Length > 0 ? "  -  " + facts : string.Empty);
            _itemFacts.Text = facts;
            var lines = JfText.Wrap(it.Overview, UiTextFit.MaxChars(PanelWidth - UiTheme.Padding * 2f, UiTheme.SmallEm), OverviewLines);
            for (int i = 0; i < OverviewLines; i++) _itemOverview[i].Text = i < lines.Count ? lines[i] : string.Empty;
            bool resume = it.ResumeSeconds > 30;
            _itemPlay.Text = resume ? "Resume " + JfText.Clock(it.ResumeSeconds) : "Play";
            _itemFromStart.Text = "From the start";
            _itemFromStart.Interactable = resume;
            _itemPlay.Interactable = detailed;
            _itemStatus.Text = detailed ? string.Empty : "Loading details...";
            RefreshItemButtons();
        }

        private void RefreshItemButtons()
        {
            _itemAudio.Text = _choices.AudioLabel();
            _itemAudio.Interactable = _choices.Audio.Count > 1;
            _itemSubs.Text = _choices.SubtitleLabel();
            _itemSubs.Interactable = _choices.Subtitles.Count > 0;
        }

        private void StartPlay(bool resumeIfPossible)
        {
            if (_item == null || _play == null) return;
            _play.Play(_item, _choices, resumeIfPossible && _item.ResumeSeconds > 30);
            _itemStatus.Text = _play.Message;
            _closeAfterPlay = true;
        }

        private bool _closeAfterPlay;

        // ---- per frame -------------------------------------------------------------------------------------------

        private UiPanel _paused;

        private void Update() { RunUpdate(); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate()
        {
            // While a PC game is on screen the browser is hidden, and the same page comes back afterwards.
            if (PcPicture.Shown)
            {
                if (IsOpen) { _paused = _active; _active.Hide(); }
                return;
            }
            if (_paused != null)
            {
                if (_paused == _active) _paused.Show();
                _paused = null;
            }
            if (_svc == null || _active == null || !_active.IsShown) return;
            if (_active == ConnectPanel)
            {
                if (_svc.Found.Count != _shownFound) RebuildServerRows();
                if (_svc.Searching) _connectStatus.Text = "Looking for servers on your network..."; 
            }
            else if (_active == CodePanel) RefreshCode();
            else if (_active == ItemPanel && _play != null)
            {
                if (_closeAfterPlay)
                {
                    _itemStatus.Text = _play.Message;
                    if (!_play.Busy)
                    {
                        _closeAfterPlay = false;
                        if (_play.Current != null) HideAll(); // the film is starting: leave the screen to it
                    }
                }
            }
        }
    }
}
