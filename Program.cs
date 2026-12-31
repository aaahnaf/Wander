using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Program
{
    // Windows Forms and WebView2 need a single-threaded (STA) UI thread.
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Browser());
    }
}

class Tab { public string Url = Browser.Start; public string Title = "Start"; public WebView2 View; public Task Ready; public Button Head; public long Used; public Tab Opener; }

class Browser : Form
{
    public const string Start = "https://wander.start/start.html";
    static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wander");
    static readonly string HistoryFile = Path.Combine(Data, "history.txt");
    static readonly string[] Ads = { "doubleclick.net", "googlesyndication.com", "googleadservices.com", "adservice.google.com", "taboola.com", "outbrain.com", "adnxs.com", "adsrvr.org", "criteo.com", "criteo.net", "amazon-adsystem.com", "scorecardresearch.com" };

    readonly FlowLayoutPanel strip = new() { Dock = DockStyle.Top, Height = 36, WrapContents = false, AutoScroll = true };
    readonly TableLayoutPanel bar = new() { Dock = DockStyle.Top, Height = 38, ColumnCount = 7 };
    readonly Panel host = new() { Dock = DockStyle.Fill };
    readonly TextBox address = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.Black, ForeColor = Color.White };
    readonly List<Tab> tabs = new();
    readonly HashSet<string> seen = new() { "youtube.com", "facebook.com", "mail.google.com", "wikipedia.org" };
    static readonly string[] Defaults = { "youtube.com", "facebook.com", "mail.google.com", "wikipedia.org" };
    CoreWebView2 Web => current?.View?.CoreWebView2;
    bool full; FormWindowState oldState;
    Tab current; CoreWebView2Environment env; Button liteButton; bool lite; long clock;

    public Browser()
    {
        Text = "Wander"; BackColor = Color.Black; ForeColor = Color.White; Size = new Size(1280, 720); WindowState = FormWindowState.Maximized; KeyPreview = true;
        Directory.CreateDirectory(Data);
        Button B(string text, Action act) { var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat }; b.FlatAppearance.BorderSize = 0; b.Click += (_, _) => act(); return b; }
        foreach (var c in new Control[] { B("Back", () => Web?.GoBack()), B("Forward", () => Web?.GoForward()), B("Reload", () => Web?.Reload()) }) bar.Controls.Add(c);
        bar.Controls.Add(address);
        bar.Controls.Add(B("History", ShowHistory));
        bar.Controls.Add(B("Clear passwords", ClearPasswords));
        bar.Controls.Add(liteButton = B("Lite mode off", ToggleLite));
        for (int i = 0; i < 7; i++) bar.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        strip.Controls.Add(B("New tab", () => _ = Open(Start)));
        Controls.Add(host); Controls.Add(bar); Controls.Add(strip);

        address.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        address.AutoCompleteSource = AutoCompleteSource.CustomSource;
        seen.UnionWith(History().Select(l => l.Split('\t')[^1]));
        address.AutoCompleteCustomSource.AddRange(seen.ToArray());
        // minimized window: ask the page to give memory back
        Resize += (_, _) => { if (current?.View?.CoreWebView2 is { } w) w.MemoryUsageTargetLevel = WindowState == FormWindowState.Minimized ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal; };
        address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(address.Text); } };
        KeyDown += Shortcuts;
        Load += async (_, _) =>
        {
            try
            {
                env = await CoreWebView2Environment.CreateAsync(null, Data, new CoreWebView2EnvironmentOptions("--process-per-site"));
                await Open(Start);
            }
            catch (WebView2RuntimeNotFoundException) { MessageBox.Show("Install the Microsoft Edge WebView2 Runtime, then start Wander again."); Close(); }
            catch (Exception e) { MessageBox.Show("Wander couldn't start: " + e.Message); Close(); }
        };
    }

    void Go(string text)
    {
        if (Web == null || string.IsNullOrWhiteSpace(text)) return;
        try { Web.Navigate(ToUrl(text)); }
        catch (ArgumentException) { Web.Navigate(Search(text)); }
    }

    static string Search(string s) => "https://duckduckgo.com/?q=" + Uri.EscapeDataString(s);

    static string ToUrl(string s)
    {
        s = s.Trim();
        if (new[] { "http://", "https://", "file:", "about:" }.Any(p => s.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return s;
        if (s.Contains(' ')) return Search(s);
        if (s == "localhost" || s.StartsWith("localhost:") || s.StartsWith("localhost/")) return "http://" + s;
        return s.Contains('.') ? "https://" + s : Search(s);
    }

    Tab AddTab(string url, string title)
    {
        var t = new Tab { Url = url, Title = title };
        t.Head = new Button { Width = 170, Height = 28, FlatStyle = FlatStyle.Flat, Text = title, AutoEllipsis = true, UseMnemonic = false };
        t.Head.Click += (_, _) => _ = Show(t);
        t.Head.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) CloseTab(t); };
        tabs.Add(t); strip.Controls.Add(t.Head);
        return t;
    }

    async Task Open(string url)
    {
        if (env != null) await Show(AddTab(url, "Start"));
    }

    void Create(Tab t, bool navigate)
    {
        t.View = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
        host.Controls.Add(t.View); t.Ready = Init(t, navigate);
    }

    async Task Show(Tab t)
    {
        current = t; t.Used = ++clock;
        address.Text = t.Url == Start ? "" : t.Url;
        foreach (var x in tabs) x.Head.ForeColor = x == t ? Color.White : Color.Gray;
        if (t.View == null) Create(t, true);
        await t.Ready;
        if (current != t || Web == null) return;
        Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        t.View.Visible = true; t.View.BringToFront(); t.View.Focus();
        SetFullScreen(Web.ContainsFullScreenElement);
        if (!lite) _ = Web.ExecuteScriptAsync("document.body&&document.body.animate([{opacity:0,transform:'scale(.96)'},{opacity:1,transform:'none'}],{duration:350,easing:'cubic-bezier(.16,1,.3,1)'})");
        await Trim();
    }

    // Keep few tabs alive: suspend the last one, unload the rest. Tabs playing audio are left alone.
    async Task Trim()
    {
        var others = tabs.Where(x => x != current && x.View?.CoreWebView2 != null).OrderByDescending(x => x.Used).ToList();
        int kept = 0;
        foreach (var x in others)
        {
            var v = x.View;
            if (v?.CoreWebView2 == null || x == current) continue;
            v.Visible = false;
            if (v.CoreWebView2.IsDocumentPlayingAudio) continue;
            if (tabs.Contains(x.Opener) || tabs.Any(p => p.Opener == x)) continue; // sign-in popups
            if (kept++ >= (lite ? 0 : 1)) { x.View = null; v.Dispose(); continue; }
            v.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            try { await v.CoreWebView2.TrySuspendAsync(); } catch (Exception) { }
        }
    }

    async Task Init(Tab t, bool navigate)
    {
        var v = t.View;
        try { await v.EnsureCoreWebView2Async(env); }
        catch (Exception) when (v.IsDisposed) { return; }
        if (v.IsDisposed) return;
        var w = v.CoreWebView2;
        w.SetVirtualHostNameToFolderMapping("wander.start", Path.Combine(AppContext.BaseDirectory, "app"), CoreWebView2HostResourceAccessKind.DenyCors);
        w.Settings.IsPasswordAutosaveEnabled = true;
        v.KeyDown += Shortcuts;
        // only ad hosts (plus images and fonts in Lite mode) pass through the app
        foreach (var a in Ads)
        {
            w.AddWebResourceRequestedFilter($"*://{a}/*", CoreWebView2WebResourceContext.All);
            w.AddWebResourceRequestedFilter($"*://*.{a}/*", CoreWebView2WebResourceContext.All);
        }
        if (lite) LiteFilters(w, true);
        w.WebResourceRequested += (_, e) =>
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var u)) return;
            var h = u.Host;
            bool heavy = lite && h != "wander.start" && (e.ResourceContext == CoreWebView2WebResourceContext.Image || e.ResourceContext == CoreWebView2WebResourceContext.Font);
            if (heavy || Ads.Any(a => h == a || h.EndsWith("." + a))) e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
        };
        w.NavigationCompleted += (_, _) => { if (lite) _ = w.ExecuteScriptAsync("document.head.insertAdjacentHTML('beforeend','<style>*{animation:none!important;transition:none!important}</style>')"); };
        w.DocumentTitleChanged += (_, _) => { t.Title = string.IsNullOrEmpty(w.DocumentTitle) ? t.Url : w.DocumentTitle; t.Head.Text = t.Title; };
        w.SourceChanged += (_, _) =>
        {
            t.Url = w.Source;
            if (t == current) address.Text = t.Url == Start ? "" : t.Url;
            if (t.Url.StartsWith("http") && t.Url != Start) { try { File.AppendAllText(HistoryFile, $"{DateTime.Now:g}\t{t.Url}\n"); } catch (Exception) { } if (seen.Add(t.Url)) address.AutoCompleteCustomSource.Add(t.Url); }
        };
        w.NewWindowRequested += async (_, e) =>
        {
            var wait = e.GetDeferral();
            e.Handled = true;
            var n = AddTab(e.Uri, "Loading");
            if (e.WindowFeatures.HasSize || e.WindowFeatures.HasPosition) n.Opener = t;
            try
            {
                Create(n, false);
                await n.Ready;
                if (n.View?.CoreWebView2 != null) e.NewWindow = n.View.CoreWebView2;
            }
            finally { wait.Complete(); }
            if (tabs.Contains(n)) _ = Show(n);
        };
        w.WindowCloseRequested += (_, _) => BeginInvoke(() => CloseTab(t));
        w.ContainsFullScreenElementChanged += (_, _) => { if (t == current) SetFullScreen(w.ContainsFullScreenElement); };
        if (navigate) w.Navigate(t.Url);
    }

    void CloseTab(Tab t)
    {
        int i = tabs.IndexOf(t); if (i < 0) return;
        tabs.RemoveAt(i); t.Head.Dispose(); t.View?.Dispose(); t.View = null;
        if (tabs.Count == 0) _ = Open(Start);
        else if (current == t) _ = Show(tabs.Contains(t.Opener) ? t.Opener : tabs[Math.Min(i, tabs.Count - 1)]);
    }

    void Shortcuts(object s, KeyEventArgs e)
    {
        if (!e.Control || e.Alt) return; // AltGr is Ctrl+Alt
        if (e.KeyCode == Keys.T) _ = Open(Start);
        else if (e.KeyCode == Keys.W) CloseTab(current);
        else if (e.KeyCode == Keys.L) { address.Focus(); address.SelectAll(); }
        else if (e.KeyCode == Keys.H) ShowHistory();
        else return;
        e.SuppressKeyPress = true;
    }

    void ToggleLite()
    {
        lite = !lite; liteButton.Text = "Lite mode " + (lite ? "on" : "off");
        foreach (var t in tabs) if (t.View?.CoreWebView2 is { } w) LiteFilters(w, lite);
        Web?.Reload(); _ = Trim();
    }

    static void LiteFilters(CoreWebView2 w, bool on)
    {
        foreach (var c in new[] { CoreWebView2WebResourceContext.Image, CoreWebView2WebResourceContext.Font })
            if (on) w.AddWebResourceRequestedFilter("*", c);
            else try { w.RemoveWebResourceRequestedFilter("*", c); } catch (ArgumentException) { }
    }

    async void ClearPasswords()
    {
        if (Web == null || MessageBox.Show("Delete all saved passwords?", "Wander", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        await Web.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
    }

    static string[] History()
    {
        try { return File.ReadLines(HistoryFile).TakeLast(500).ToArray(); }
        catch (Exception) { return Array.Empty<string>(); }
    }

    void ShowHistory()
    {
        using var f = new Form { Text = "History (double-click to open)", Size = new Size(700, 500), StartPosition = FormStartPosition.CenterParent };
        var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        list.Items.AddRange(History().AsEnumerable().Reverse().ToArray<object>());
        list.DoubleClick += (_, _) => { if (list.SelectedItem is string line) { Web?.Navigate(line.Split('\t')[^1]); f.Close(); } };
        var clear = new Button { Text = "Clear history", Dock = DockStyle.Bottom, Height = 32 };
        clear.Click += (_, _) =>
        {
            try { File.Delete(HistoryFile); }
            catch (Exception) { MessageBox.Show("Couldn't clear history."); return; }
            list.Items.Clear(); seen.Clear(); seen.UnionWith(Defaults);
            address.AutoCompleteCustomSource.Clear(); address.AutoCompleteCustomSource.AddRange(Defaults);
        };
        f.Controls.Add(list); f.Controls.Add(clear); f.ShowDialog(this);
    }

    void SetFullScreen(bool on)
    {
        if (on == full) return;
        full = on; strip.Visible = bar.Visible = !on;
        if (on) { oldState = WindowState; WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; }
        else { FormBorderStyle = FormBorderStyle.Sizable; WindowState = oldState; }
    }
}
