using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

ApplicationConfiguration.Initialize();
Application.Run(new Browser());

class Tab { public string Url = Browser.Start; public string Title = "Start"; public WebView2 View; public Task Ready; public Button Head; public long Used; }

class Browser : Form
{
    public const string Start = "https://wander.start/start.html";
    static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wander");
    static readonly string HistoryFile = Path.Combine(Data, "history.txt");
    static readonly string[] Ads = { "doubleclick.net", "googlesyndication.com", "googleadservices.com", "adservice.google.com", "taboola.com", "outbrain.com" };

    readonly FlowLayoutPanel strip = new() { Dock = DockStyle.Top, Height = 36, WrapContents = false, AutoScroll = true };
    readonly TableLayoutPanel bar = new() { Dock = DockStyle.Top, Height = 38, ColumnCount = 7 };
    readonly Panel host = new() { Dock = DockStyle.Fill };
    readonly TextBox address = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.Black, ForeColor = Color.White };
    readonly List<Tab> tabs = new();
    Tab current; CoreWebView2Environment env; Button liteButton; bool lite; long clock;

    public Browser()
    {
        Text = "Wander"; BackColor = Color.Black; ForeColor = Color.White; Size = new Size(1280, 720); WindowState = FormWindowState.Maximized; KeyPreview = true;
        Directory.CreateDirectory(Data);
        Button B(string text, Action act) { var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat }; b.FlatAppearance.BorderSize = 0; b.Click += (_, _) => act(); return b; }
        foreach (var c in new Control[] { B("Back", () => current.View?.CoreWebView2?.GoBack()), B("Forward", () => current.View?.CoreWebView2?.GoForward()), B("Reload", () => current.View?.CoreWebView2?.Reload()) }) bar.Controls.Add(c);
        bar.Controls.Add(address);
        bar.Controls.Add(B("History", ShowHistory));
        bar.Controls.Add(B("Clear passwords", ClearPasswords));
        bar.Controls.Add(liteButton = B("Lite mode off", ToggleLite));
        for (int i = 0; i < 7; i++) bar.ColumnStyles.Add(i == 3 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        strip.Controls.Add(B("New tab", () => _ = Open(Start)));
        Controls.Add(host); Controls.Add(bar); Controls.Add(strip);

        address.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        address.AutoCompleteSource = AutoCompleteSource.CustomSource;
        address.AutoCompleteCustomSource.AddRange(new[] { "youtube.com", "facebook.com", "mail.google.com", "wikipedia.org" });
        if (File.Exists(HistoryFile)) address.AutoCompleteCustomSource.AddRange(File.ReadLines(HistoryFile).Select(l => l.Split('\t')[^1]).Distinct().ToArray());
        address.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; current.View?.CoreWebView2?.Navigate(ToUrl(address.Text)); } };
        KeyDown += Shortcuts;
        Load += async (_, _) =>
        {
            try
            {
                env = await CoreWebView2Environment.CreateAsync(null, Data);
                await Open(Start);
            }
            catch (WebView2RuntimeNotFoundException) { MessageBox.Show("Install the Microsoft Edge WebView2 Runtime, then start Wander again."); Close(); }
        };
    }

    static string ToUrl(string s)
    {
        s = s.Trim();
        if (s.StartsWith("http://") || s.StartsWith("https://")) return s;
        return s.Contains('.') && !s.Contains(' ') ? "https://" + s : "https://duckduckgo.com/?q=" + Uri.EscapeDataString(s);
    }

    async Task<Tab> Open(string url)
    {
        var t = new Tab { Url = url };
        t.Head = new Button { Width = 170, Height = 28, FlatStyle = FlatStyle.Flat, Text = t.Title, AutoEllipsis = true };
        t.Head.Click += (_, _) => _ = Show(t);
        t.Head.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) CloseTab(t); };
        tabs.Add(t); strip.Controls.Add(t.Head);
        await Show(t);
        return t;
    }

    async Task Show(Tab t, bool navigate = true)
    {
        current = t; t.Used = ++clock;
        if (t.View == null) { t.View = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black }; host.Controls.Add(t.View); t.Ready = Init(t, navigate); }
        await t.Ready;
        if (current != t || t.View?.CoreWebView2 == null) return;
        t.View.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        t.View.Visible = true; t.View.BringToFront(); t.View.Focus();
        address.Text = t.Url == Start ? "" : t.Url;
        foreach (var x in tabs) x.Head.ForeColor = x == t ? Color.White : Color.Gray;
        if (!lite) _ = t.View.CoreWebView2.ExecuteScriptAsync("document.body&&document.body.animate([{opacity:0,transform:'scale(.96)'},{opacity:1,transform:'none'}],{duration:350,easing:'cubic-bezier(.16,1,.3,1)'})");
        await Trim();
    }

    // Keep few tabs alive: suspend the recent ones, unload the rest.
    async Task Trim()
    {
        var others = tabs.Where(x => x != current && x.View?.CoreWebView2 != null).OrderByDescending(x => x.Used).ToList();
        for (int i = 0; i < others.Count; i++)
        {
            var x = others[i]; var v = x.View;
            if (v == null || x == current) continue;
            v.Visible = false;
            if (i >= (lite ? 0 : 2)) { x.View = null; v.Dispose(); continue; }
            v.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await v.CoreWebView2.TrySuspendAsync();
        }
    }

    async Task Init(Tab t, bool navigate)
    {
        var v = t.View;
        await v.EnsureCoreWebView2Async(env);
        var w = v.CoreWebView2;
        w.SetVirtualHostNameToFolderMapping("wander.start", Path.Combine(AppContext.BaseDirectory, "app"), CoreWebView2HostResourceAccessKind.DenyCors);
        w.Settings.IsPasswordAutosaveEnabled = true;
        v.KeyDown += Shortcuts;
        w.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        w.WebResourceRequested += (_, e) =>
        {
            var h = new Uri(e.Request.Uri).Host;
            bool heavy = lite && h != "wander.start" && (e.ResourceContext == CoreWebView2WebResourceContext.Image || e.ResourceContext == CoreWebView2WebResourceContext.Font);
            if (heavy || Ads.Any(a => h == a || h.EndsWith("." + a))) e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
        };
        w.NavigationCompleted += (_, _) => { if (lite) _ = w.ExecuteScriptAsync("document.head.insertAdjacentHTML('beforeend','<style>*{animation:none!important;transition:none!important}</style>')"); };
        w.DocumentTitleChanged += (_, _) => { t.Title = w.DocumentTitle; t.Head.Text = t.Title; };
        w.SourceChanged += (_, _) =>
        {
            t.Url = w.Source;
            if (t == current) address.Text = t.Url == Start ? "" : t.Url;
            if (t.Url.StartsWith("http") && t.Url != Start) { File.AppendAllText(HistoryFile, $"{DateTime.Now:g}\t{t.Url}\n"); address.AutoCompleteCustomSource.Add(t.Url); }
        };
        w.NewWindowRequested += async (_, e) =>
        {
            var wait = e.GetDeferral();
            var n = new Tab { Url = e.Uri };
            n.Head = new Button { Width = 170, Height = 28, FlatStyle = FlatStyle.Flat, Text = "Loading", AutoEllipsis = true };
            n.Head.Click += (_, _) => _ = Show(n);
            n.Head.MouseUp += (_, m) => { if (m.Button == MouseButtons.Middle) CloseTab(n); };
            tabs.Add(n); strip.Controls.Add(n.Head);
            // the opener stays alive while its popup starts, so sign-in windows work
            current = n; n.Used = ++clock;
            n.View = new WebView2 { Dock = DockStyle.Fill }; host.Controls.Add(n.View); n.Ready = Init(n, false);
            await n.Ready;
            e.NewWindow = n.View.CoreWebView2; e.Handled = true; wait.Complete();
            n.View.BringToFront();
        };
        w.WindowCloseRequested += (_, _) => CloseTab(t);
        if (navigate) w.Navigate(t.Url);
    }

    void CloseTab(Tab t)
    {
        int i = tabs.IndexOf(t); if (i < 0) return;
        tabs.RemoveAt(i); t.Head.Dispose(); t.View?.Dispose(); t.View = null;
        if (tabs.Count == 0) _ = Open(Start);
        else if (current == t) _ = Show(tabs[Math.Min(i, tabs.Count - 1)]);
    }

    void Shortcuts(object s, KeyEventArgs e)
    {
        if (!e.Control) return;
        if (e.KeyCode == Keys.T) _ = Open(Start);
        else if (e.KeyCode == Keys.W) CloseTab(current);
        else if (e.KeyCode == Keys.L) { address.Focus(); address.SelectAll(); }
        else if (e.KeyCode == Keys.H) ShowHistory();
        else return;
        e.Handled = true;
    }

    void ToggleLite()
    {
        lite = !lite; liteButton.Text = "Lite mode " + (lite ? "on" : "off");
        current.View?.CoreWebView2?.Reload(); _ = Trim();
    }

    async void ClearPasswords()
    {
        if (current.View?.CoreWebView2 == null || MessageBox.Show("Delete all saved passwords?", "Wander", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        await current.View.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
    }

    void ShowHistory()
    {
        var f = new Form { Text = "History (double-click to open)", Size = new Size(700, 500), StartPosition = FormStartPosition.CenterParent };
        var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        if (File.Exists(HistoryFile)) list.Items.AddRange(File.ReadLines(HistoryFile).Reverse().Take(500).ToArray<object>());
        list.DoubleClick += (_, _) => { if (list.SelectedItem is string line) { current.View?.CoreWebView2?.Navigate(line.Split('\t')[^1]); f.Close(); } };
        var clear = new Button { Text = "Clear history", Dock = DockStyle.Bottom, Height = 32 };
        clear.Click += (_, _) => { File.Delete(HistoryFile); list.Items.Clear(); };
        f.Controls.Add(list); f.Controls.Add(clear); f.ShowDialog(this);
    }
}
