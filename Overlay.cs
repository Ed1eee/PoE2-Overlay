using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

public static class Guides
{
    public const string Notes = "notes:"; // Stands in for an address: this tab is our own text box instead of a page.

    // Icons come from the sites themselves, except TRADE and POE2DB: those sites only have small ones, so ours are filled in.
    public const string ChooserHtml = @"<!doctype html><html lang=en><meta charset=utf-8><title>New tab</title>
<style>
body{margin:0;min-height:100vh;box-sizing:border-box;padding:0 max(0px,50% - 340px);display:flex;flex-wrap:wrap;gap:48px;align-content:center;justify-content:center;background:#17171a;font:600 18px 'Segoe UI',sans-serif}
a{display:grid;gap:16px;justify-items:center;padding:28px;width:130px;border-radius:12px;color:#eee;text-decoration:none}
a:hover,a:focus-visible{background:#2b2b31;outline:2px solid #c8a56a}
img{width:96px;height:96px;object-fit:contain}
</style>
<a href='https://mobalytics.gg/poe-2'><img alt='' src='https://mobalytics.gg/favicon/apple-touch-icon.png'>Mobalytics</a>
<a href='https://maxroll.gg/poe2'><img alt='' src='https://assets-ng.maxroll.gg/images/maxroll-mark-icon.svg'>Maxroll</a>
<a href='https://www.pathofexile.com/trade2'><img alt='' src='data:image/png;base64,TRADE'>PoE2 Trade</a>
<a href='https://poe2db.tw/us/'><img alt='' src='data:image/png;base64,POE2DB'>PoE2DB</a>
<a href='https://www.google.com/'><img alt='' src='https://www.gstatic.com/images/branding/product/2x/googleg_96dp.png'>Google</a>
<a href='https://www.youtube.com/'><img alt='' src='https://www.gstatic.com/youtube/img/branding/favicon/favicon_192x192.png'>YouTube</a>
<a href='notes:'><img alt='' src='data:image/svg+xml,<svg xmlns=%22http://www.w3.org/2000/svg%22 viewBox=%220 0 24 24%22><path fill=%22%23e8c46a%22 d=%22M4 2h16v14l-6 6H4z%22/><path fill=%22%23a8853a%22 d=%22M20 16h-6v6z%22/><path stroke=%22%235a4a20%22 stroke-width=%221.5%22 d=%22M7 7h10M7 11h10M7 15h5%22/></svg>'>Notes</a>";

    public static bool IsHttps(string url)
    {
        Uri uri;
        return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == "https";
    }

    // The sites on the chooser, apart from Google and YouTube.
    public static bool IsGuide(string url)
    {
        if (!IsHttps(url)) return false;
        string host = "." + new Uri(url).Host;
        return host.EndsWith(".mobalytics.gg", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".maxroll.gg", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".poe2db.tw", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".pathofexile.com", StringComparison.OrdinalIgnoreCase);
    }

    // Guide sites carry ads, so they may only lead to each other. Google, YouTube and pages found through them may lead anywhere.
    public static bool CanOpen(string from, string to)
    {
        return IsGuide(to) || IsSteamLogin(to) || (!IsGuide(from) && IsHttps(to));
    }

    // While a live search runs, the trade site's address ends in /live.
    public static bool IsLiveSearch(string url)
    {
        if (!IsGuide(url)) return false;
        var uri = new Uri(url);
        return uri.Host.EndsWith("pathofexile.com", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.StartsWith("/trade") && uri.AbsolutePath.TrimEnd('/').EndsWith("/live");
    }

    // The trade site needs a login, and Steam players log in on these Steam pages.
    public static bool IsSteamLogin(string url)
    {
        Uri uri;
        return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == "https"
            && uri.Host == "steamcommunity.com" && (uri.AbsolutePath.StartsWith("/oauth/") || uri.AbsolutePath.StartsWith("/login/"));
    }

    // Reads back numbers like "10,20,300"; null if the text is anything else.
    public static int[] Numbers(string text, int count)
    {
        var numbers = new List<int>();
        int number;
        foreach (string part in text.Split(','))
            if (int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number)) numbers.Add(number);
            else return null;
        return numbers.Count == count ? numbers.ToArray() : null;
    }

    public static bool IsWeb(string url)
    {
        Uri uri;
        return Uri.TryCreate(url, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http");
    }
}

static class Autostart
{
    const string Key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", Name = "PoE2Overlay";

    public static bool Enabled
    {
        get { return Registry.GetValue(Key, Name, null) != null; }
        set
        {
            if (value) Registry.SetValue(Key, Name, "\"" + Application.ExecutablePath + "\" --tray");
            else using (RegistryKey run = Registry.CurrentUser.OpenSubKey(Key.Substring(Key.IndexOf('\\') + 1), true)) run.DeleteValue(Name, false);
        }
    }
}

class Tab
{
    public WebView2 View; // null while unloaded
    public TextBox Notes; // Instead of View when Url is Guides.Notes.
    public Control Page { get { return (Control)Notes ?? View; } }
    public CoreWebView2 Web { get { return View == null ? null : View.CoreWebView2; } }
    public string Url;    // null until a guide page was opened
    public string Scroll = "0";
    public PopOut Window; // Set while the tab is pulled out of the overlay.
    public readonly ToolStripButton Button = new ToolStripButton("New tab");
    public readonly ToolStripButton Close = new ToolStripButton("✕") { ToolTipText = "Close tab" };
}

class DarkColors : ProfessionalColorTable
{
    static readonly Color Lit = Color.FromArgb(62, 62, 70);
    public override Color ButtonCheckedGradientBegin { get { return Lit; } }
    public override Color ButtonCheckedGradientMiddle { get { return Lit; } }
    public override Color ButtonCheckedGradientEnd { get { return Lit; } }
    public override Color ButtonSelectedGradientBegin { get { return Lit; } }
    public override Color ButtonSelectedGradientMiddle { get { return Lit; } }
    public override Color ButtonSelectedGradientEnd { get { return Lit; } }
    public override Color ButtonPressedGradientBegin { get { return Lit; } }
    public override Color ButtonPressedGradientMiddle { get { return Lit; } }
    public override Color ButtonPressedGradientEnd { get { return Lit; } }
    public override Color ButtonSelectedBorder { get { return Lit; } }
    public override Color ToolStripBorder { get { return Lit; } }
}

class Overlay : Form
{
    const string AppTitle = "PoE2 Overlay  (Ctrl+Shift+G to show / hide)";
    const int WM_HOTKEY = 0x0312, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;
    static readonly int WM_REQUEST = RegisterWindowMessage("PoE2Overlay.Request");
    static readonly IntPtr HWND_BROADCAST = (IntPtr)0xFFFF;
    const int EVENT_SYSTEM_FOREGROUND = 3, GA_ROOTOWNER = 3, WS_EX_TOPMOST = 8;
    const int UnloadAfterMs = 10 * 60 * 1000;

    static readonly int ownProcess = Process.GetCurrentProcess().Id;
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PoE2Overlay");
    static readonly string LastPage = Path.Combine(DataDir, "last-page.txt");
    static readonly string NotesFile = Path.Combine(DataDir, "notes.txt");
    static readonly string OpacityFile = Path.Combine(DataDir, "opacity.txt");

    readonly TabStrip strip = new TabStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Color.FromArgb(32, 32, 36), ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 10), Padding = new Padding(4) };
    readonly ToolStripDropDownButton settings = new ToolStripDropDownButton("⚙") { ToolTipText = "Settings", Alignment = ToolStripItemAlignment.Right, ShowDropDownArrow = false };
    readonly TableLayoutPanel firstStart = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 70, ColumnCount = 1 };
    readonly Timer unload = new Timer { Interval = UnloadAfterMs };
    Task<CoreWebView2Environment> browser;
    Task adBlocker;
    readonly List<PopOut> popOuts = new List<PopOut>();
    readonly string[] saved = File.Exists(LastPage) ? File.ReadAllLines(LastPage) : new string[0]; // From the last time, see SaveTabs.
    readonly Dictionary<string, string> unsaved = new Dictionary<string, string>();
    readonly Timer saveAgain = new Timer { Interval = 1000 };
    Tab active, dragged;
    IntPtr game;
    bool closing; // The whole app, not just a window.
    bool wanted; // Whether the overlay should show while PoE2 is in front.
    readonly WinEventProc foregroundChanged; // Kept here so it is not garbage collected while Windows uses it.
    public event Action WaitingForGame;

    Overlay()
    {
        Text = AppTitle;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        BackColor = Color.FromArgb(23, 23, 26);
        MinimumSize = new Size(400, 300);
        StartPosition = FormStartPosition.Manual;
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Bounds = new Rectangle(area.Left + area.Width / 2, area.Top, area.Width / 2, area.Height);
        string[] shapes = saved.Length > 0 ? saved[0].Split('\t') : new string[0];
        if (shapes.Length > 2)
        {
            int[] b = Guides.Numbers(shapes[1], 4);
            if (b != null && PopOut.IsReachable(new Rectangle(b[0], b[1], b[2], b[3]))) Bounds = new Rectangle(b[0], b[1], b[2], b[3]);
            PopOut.SetLast(shapes[2]);
        }
        saveAgain.Tick += delegate { WriteUnsaved(); };

        strip.Renderer = new ToolStripProfessionalRenderer(new DarkColors()) { RoundedEdges = false };
        var back = new ToolStripButton("←") { ToolTipText = "Back" };
        back.Click += delegate { if (active.Web != null) active.Web.GoBack(); };
        var forward = new ToolStripButton("→") { ToolTipText = "Forward" };
        forward.Click += delegate { if (active.Web != null) active.Web.GoForward(); };
        var popOut = new ToolStripButton("⧉") { ToolTipText = "Pull this tab out into its own window (or drag the tab out)", Alignment = ToolStripItemAlignment.Right };
        popOut.Click += delegate { PullOut(active, Cursor.Position, null); };
        var add = new ToolStripButton("＋") { ToolTipText = "New tab", Alignment = ToolStripItemAlignment.Right };
        add.Click += delegate { OpenTab(null); };
        var autostart = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        autostart.Click += delegate { Autostart.Enabled = autostart.Checked; };
        settings.DropDownOpening += delegate { autostart.Checked = Autostart.Enabled; };
        settings.DropDownItems.Add(autostart);

        int percent;
        if (!File.Exists(OpacityFile) || !int.TryParse(File.ReadAllText(OpacityFile), out percent)) percent = 100;
        percent = Math.Max(30, Math.Min(100, percent));
        var label = new ToolStripLabel();
        TrackBar slider = PopOut.OpacitySlider(percent, 180, SystemColors.Window);
        slider.ValueChanged += delegate { Opacity = slider.Value / 100.0; label.Text = "Opacity: " + slider.Value + "%"; };
        Opacity = percent / 100.0;
        label.Text = "Opacity: " + percent + "%";
        settings.DropDownItems.Add(new ToolStripSeparator());
        settings.DropDownItems.Add(label);
        settings.DropDownItems.Add(new ToolStripControlHost(slider));
        settings.DropDownClosed += delegate { File.WriteAllText(OpacityFile, slider.Value.ToString()); };
        strip.Items.AddRange(new ToolStripItem[] { back, forward, settings, add, popOut });
        Controls.Add(strip);
        strip.Dragged += DragTab;
        strip.Dropped += at =>
        {
            Tab tab = dragged;
            dragged = null;
            strip.Cursor = Cursors.Default;
            if (tab != null && IsPulledOut(at)) PullOut(tab, Cursor.Position, null);
        };

        var choice = new CheckBox { Text = "Start with Windows", Checked = Autostart.Enabled, AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Color.Gainsboro, Font = strip.Font };
        choice.CheckedChanged += delegate { Autostart.Enabled = choice.Checked; };
        firstStart.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        firstStart.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        firstStart.Controls.Add(choice);
        Controls.Add(firstStart);
        firstStart.Visible = !File.Exists(LastPage);
        settings.Visible = File.Exists(LastPage);

        unload.Tick += delegate { UnloadTabs(true); };
        foregroundChanged = delegate { FollowGame(); };
    }

    // url == null opens the chooser.
    void OpenTab(string url)
    {
        Activate(AddTab(url));
    }

    // Adds a tab without loading its page yet.
    Tab AddTab(string url)
    {
        var tab = new Tab { Url = url };
        if (url != null) tab.Button.Text = url == Guides.Notes ? "Notes" : new Uri(url).IdnHost;
        tab.Button.Tag = tab;
        strip.Items.Add(tab.Button);
        strip.Items.Add(tab.Close);
        tab.Button.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { Activate(tab); dragged = tab; } };
        tab.Button.Click += delegate { Activate(tab); };
        tab.Button.MouseUp += (s, e) => { if (e.Button == MouseButtons.Middle) CloseTab(tab); };
        tab.Close.Click += delegate { CloseTab(tab); };
        return tab;
    }

    IEnumerable<Tab> Tabs { get { return strip.Items.Cast<ToolStripItem>().Select(item => item.Tag).OfType<Tab>().ToList(); } }

    bool IsShown(Tab tab)
    {
        return tab.Window != null ? tab.Window.Visible : tab == active && Visible;
    }

    bool IsPulledOut(Point at)
    {
        return !Rectangle.Inflate(strip.ClientRectangle, 30, 30).Contains(at);
    }

    void DragTab(Point at)
    {
        if (dragged == null) return;
        strip.Cursor = IsPulledOut(at) ? Cursors.SizeAll : Cursors.Default;
        ToolStripItem over = strip.GetItemAt(at);
        if (over == null || !(over.Tag is Tab) || over.Tag == dragged) return;
        // Swap only past the middle, otherwise tabs of different widths would jump back and forth.
        int middle = over.Bounds.Left + over.Width / 2;
        bool right = over.Bounds.Left > dragged.Button.Bounds.Left;
        if (right ? at.X < middle : at.X > middle) return;
        strip.Items.Remove(dragged.Button);
        strip.Items.Remove(dragged.Close);
        int index = strip.Items.IndexOf(over) + (right ? 2 : 0); // A tab is two items, its title and its ✕.
        strip.Items.Insert(index, dragged.Button);
        strip.Items.Insert(index + 1, dragged.Close);
        SaveTabs();
    }

    // shape is how the window was left the last time, or null for a new one.
    void PullOut(Tab tab, Point at, int[] shape)
    {
        TakeFromStrip(tab);
        var window = new PopOut(tab, at, shape);
        tab.Window = window;
        popOuts.Add(window);
        window.BackToTabs += delegate { PutBack(window); };
        window.IgnoreMouseChanged += delegate { if (window.ApplyIgnoreMouse(Visible)) SetForegroundWindow(game); };
        window.ShapeChanged += SaveTabs;
        window.FormClosed += (s, e) =>
        {
            if (tab.Window != window) return; // It went back to the tabs.
            popOuts.Remove(window);
            closing = e.CloseReason != CloseReason.UserClosing; // Then it stays saved and comes back the next time.
            if (closing) return;
            Unload(tab);
            SaveTabs();
        };
        if (tab.Page != null)
        {
            window.Controls.Add(tab.Page);
            tab.Page.BringToFront();
        }
        ShowTitle(tab);
        window.Show();
        window.ApplyIgnoreMouse(Visible);
        Wake(tab);
        SaveTabs();
    }

    void PutBack(PopOut window)
    {
        Tab tab = window.Tab;
        popOuts.Remove(window);
        tab.Window = null;
        if (tab.Web != null) { var ignored = tab.Web.ExecuteScriptAsync("document.fullscreenElement&&document.exitFullscreen()"); }
        Controls.Add(tab.Page);
        tab.Page.BringToFront();
        window.Close();
        strip.Items.Add(tab.Button);
        strip.Items.Add(tab.Close);
        Activate(tab);
        if (!Visible) Sleep(tab);
    }

    // Any site can be open, so the title bars show which one it really is.
    void ShowTitle(Tab tab)
    {
        string host = Guides.IsHttps(tab.Url) ? new Uri(tab.Url).IdnHost : null;
        if (tab.Url == Guides.Notes) host = "Notes";
        if (tab.Window != null) tab.Window.ShowTitle(tab.Url == Guides.Notes ? host : host + "  -  " + tab.Button.ToolTipText);
        else if (tab == active) Text = host == null ? AppTitle : host + "  -  " + AppTitle;
    }

    void PageChanged(Tab tab)
    {
        ShowTitle(tab);
        SaveTabs();
        firstStart.Visible = false;
        settings.Visible = true;
    }

    void LoadNotes(Tab tab)
    {
        var box = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, AcceptsTab = true, BackColor = BackColor, ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 11), MaxLength = 0, AccessibleName = "Notes" };
        string text;
        if (!unsaved.TryGetValue(NotesFile, out text)) text = File.Exists(NotesFile) ? File.ReadAllText(NotesFile) : "";
        box.Text = text;
        box.Select(0, 0); // Otherwise everything is selected at first, and the next key would erase it.
        box.HandleCreated += delegate { SetWindowTheme(box.Handle, "DarkMode_Explorer", null); }; // A dark scroll bar.
        box.TextChanged += delegate { Save(NotesFile, box.Text); };
        tab.Notes = box;
        (tab.Window ?? (Form)this).Controls.Add(box);
        box.BringToFront();
    }

    // Chosen on the chooser. There is one set of notes, so if they are open already, that tab or window is used.
    void OpenNotes(Tab chooser)
    {
        PopOut window = popOuts.FirstOrDefault(w => w.Tab.Url == Guides.Notes);
        Tab open = Tabs.FirstOrDefault(tab => tab.Url == Guides.Notes);
        if (window != null || open != null)
        {
            if (window != null) window.Activate();
            else Activate(open);
            if (chooser.Window != null) chooser.Window.Close();
            else CloseTab(chooser);
            return;
        }
        Unload(chooser);
        chooser.Url = Guides.Notes;
        chooser.Button.Text = chooser.Button.ToolTipText = "Notes";
        Wake(chooser);
        PageChanged(chooser);
    }

    async void LoadTab(Tab tab)
    {
        if (tab.Url == Guides.Notes) { LoadNotes(tab); return; }
        var view = new WebView2 { Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = BackColor };
        tab.View = view;
        (tab.Window ?? (Form)this).Controls.Add(view);
        view.BringToFront();

        if (browser == null) browser = StartBrowser();
        try { await view.EnsureCoreWebView2Async(await browser); }
        catch (WebView2RuntimeNotFoundException)
        {
            // Part of Windows 11 and of most Windows 10 PCs, but it can be missing.
            if (MessageBox.Show(this, "The overlay needs the Microsoft Edge WebView2 Runtime, which is missing on this PC.\n\nOpen Microsoft's download page now? Start the overlay again after installing it.", "PoE2 Overlay", MessageBoxButtons.YesNo) == DialogResult.Yes)
                OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/consumer/");
            Application.Exit();
            return;
        }
        catch (Exception) { if (view.IsDisposed) return; throw; }
        if (view.IsDisposed) return;

        CoreWebView2 web = view.CoreWebView2;
        Secure(web);
        if (adBlocker == null) adBlocker = AddAdBlocker(web.Profile);
        await adBlocker;
        if (view.IsDisposed) return;
        web.SourceChanged += delegate
        {
            if (!Guides.IsHttps(web.Source)) return;
            if (tab.Url != web.Source) tab.Scroll = "0";
            tab.Url = web.Source;
            PageChanged(tab);
        };
        web.NavigationStarting += (o, e) =>
        {
            if (tab.Url == null && e.Uri == Guides.Notes) BeginInvoke(new Action(delegate { OpenNotes(tab); })); // Only the chooser has no Url.
        };
        web.DocumentTitleChanged += delegate
        {
            string title = web.DocumentTitle;
            tab.Button.ToolTipText = title;
            ShowTitle(tab);
            tab.Button.Text = (title.Length > 24 ? title.Substring(0, 23) + "…" : title).Replace("&", "&&");
        };
        web.ProcessFailed += (o, e) =>
        {
            if (e.ProcessFailedKind != CoreWebView2ProcessFailedKind.BrowserProcessExited || IsDisposed) return;
            BeginInvoke(new Action(delegate
            {
                if (tab.View != view) return;
                foreach (PopOut window in popOuts.Where(w => w.Tab.View != null).ToList()) PutBack(window);
                UnloadTabs(false);
                if (Visible) Wake(active);
            }));
        };
        if (tab.Scroll != "0") RestoreScroll(web, tab.Scroll);
        if (tab.Url == null) web.NavigateToString(Guides.ChooserHtml
            .Replace("TRADE", Convert.ToBase64String(Program.Resource("trade.png")))
            .Replace("POE2DB", Convert.ToBase64String(Program.Resource("poe2db.png"))));
        else web.Navigate(tab.Url);
        if (!IsShown(tab)) Sleep(tab);
    }

    // Guides fill in their text late and may jump back to the top, so hold the position for 5 seconds or until the user acts.
    static void RestoreScroll(CoreWebView2 web, string scroll)
    {
        EventHandler<CoreWebView2DOMContentLoadedEventArgs> restore = null;
        restore = delegate
        {
            web.DOMContentLoaded -= restore;
            var ignored = web.ExecuteScriptAsync("(()=>{let n=0,t=setInterval(()=>{scrollTo({top:" + scroll + ",behavior:'instant'});if(++n>20)clearInterval(t)},250);"
                + "for(const e of['wheel','keydown','mousedown'])addEventListener(e,()=>clearInterval(t),{once:true})})()");
        };
        web.DOMContentLoaded += restore;
    }

    static async Task<CoreWebView2Environment> StartBrowser()
    {
        // Windows can only load this native library from disk, so it is unpacked from the exe.
        string path = Path.Combine(DataDir, "WebView2Loader.dll");
        byte[] loader = Program.Resource("WebView2Loader.dll");
        if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(loader)) File.WriteAllBytes(path, loader);
        CoreWebView2Environment.SetLoaderDllFolderPath(DataDir);
        if (!AdBlockerCurrent) await Task.Run(new Action(UnpackAdBlocker)); // Before the browser starts, which may have the old files open.
        return await CoreWebView2Environment.CreateAsync(null, DataDir, new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true });
    }

    static readonly string AdBlockerDir = Path.Combine(DataDir, "uBlock"), AdBlockerStamp = Path.Combine(DataDir, "uBlock.txt");
    static readonly string Build = typeof(Overlay).Module.ModuleVersionId.ToString(); // Different in every build, so a new exe brings its own filters.
    static bool AdBlockerCurrent { get { return File.Exists(AdBlockerStamp) && File.ReadAllText(AdBlockerStamp) == Build; } }

    static void UnpackAdBlocker()
    {
        if (Directory.Exists(AdBlockerDir)) Directory.Delete(AdBlockerDir, true);
        using (var zip = new ZipArchive(new MemoryStream(Program.Resource("ublock.zip")))) zip.ExtractToDirectory(AdBlockerDir);
    }

    // The browser remembers the extension, so after the first start of a new exe this only checks that it is there.
    static async Task AddAdBlocker(CoreWebView2Profile profile)
    {
        if (AdBlockerCurrent && (await profile.GetBrowserExtensionsAsync()).Any(x => x.IsEnabled)) return;
        await profile.AddBrowserExtensionAsync(AdBlockerDir);
        File.WriteAllText(AdBlockerStamp, Build);
    }

    void Secure(CoreWebView2 web)
    {
        CoreWebView2Settings s = web.Settings;
        s.AreDevToolsEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsWebMessageEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        web.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.Strict;

        web.PermissionRequested += (o, e) => e.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (o, e) => e.Cancel = true;
        web.LaunchingExternalUriScheme += (o, e) => e.Cancel = true;
        web.ServerCertificateErrorDetected += (o, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        web.NavigationStarting += (o, e) =>
        {
            // data: is the chooser; Chromium itself stops web pages from navigating the top frame to data: URLs.
            if (Guides.CanOpen(web.Source, e.Uri) || e.Uri == "about:blank" || e.Uri.StartsWith("data:text/html")) return;
            if (e.NavigationKind == CoreWebView2NavigationKind.BackOrForward && Guides.IsHttps(e.Uri)) return; // For example back to the Google results.
            e.Cancel = true;
            if (e.IsUserInitiated) OpenExternal(e.Uri);
        };
        web.NewWindowRequested += (o, e) =>
        {
            e.Handled = true;
            if (!e.IsUserInitiated) return;
            if (!Guides.CanOpen(web.Source, e.Uri)) { OpenExternal(e.Uri); return; }
            OpenTab(e.Uri);
            if (Visible) return;
            wanted = true; // Clicked in a pulled out window while the tabs were hidden.
            ShowOverlay(true);
        };
    }

    // Only http(s) may reach the shell; anything else could start a local program.
    static void OpenExternal(string url)
    {
        if (Guides.IsWeb(url)) Process.Start(new ProcessStartInfo(new Uri(url).AbsoluteUri) { UseShellExecute = true });
    }

    void Activate(Tab tab)
    {
        if (tab == active) return;
        Tab previous = active;
        active = tab;
        tab.Button.Checked = true;
        if (Visible) Wake(tab); // Otherwise ShowOverlay does.
        ShowTitle(tab);
        if (previous != null)
        {
            previous.Button.Checked = false;
            if (previous.Page != null) Sleep(previous);
        }
        SaveTabs();
    }

    void CloseTab(Tab tab)
    {
        Unload(tab);
        TakeFromStrip(tab);
        SaveTabs();
    }

    void TakeFromStrip(Tab tab)
    {
        int index = strip.Items.IndexOf(tab.Button);
        strip.Items.Remove(tab.Button);
        strip.Items.Remove(tab.Close);
        if (tab != active) return;
        active = null;
        tab.Button.Checked = false;

        Tab next = null;
        for (int i = 0; i < strip.Items.Count; i++)
            if (strip.Items[i].Tag is Tab && (next == null || i <= index)) next = (Tab)strip.Items[i].Tag;
        if (next != null) Activate(next);
        else OpenTab(null);
    }

    void Wake(Tab tab)
    {
        if (tab.Page == null) LoadTab(tab);
        tab.Page.Visible = true;
        if (tab.Web != null)
        {
            tab.Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            var ignored = tab.Web.ExecuteScriptAsync("document.querySelectorAll('video').forEach(v=>{if(v.overlayPaused){v.overlayPaused=false;v.play()}})");
        }
        if (tab.Page.FindForm() == ActiveForm) tab.Page.Focus(); // Focusing while the game is in front would take the keyboard from it.
    }

    // Stops the page's scripts and video, so a hidden tab costs the game no CPU or GPU.
    // A live search keeps running: hidden, so nothing is drawn, but still receiving and announcing new items.
    async void Sleep(Tab tab)
    {
        Control page = tab.Page;
        page.Visible = false;
        CoreWebView2 web = tab.Web;
        if (web == null || Guides.IsLiveSearch(tab.Url)) return;
        try
        {
            // Videos are paused here rather than by suspending, so that Wake knows which ones to continue.
            tab.Scroll = await web.ExecuteScriptAsync("document.querySelectorAll('video').forEach(v=>{if(!v.paused){v.pause();v.overlayPaused=true}});scrollY");
            SaveTabs();
            if (page.Visible) return;
            web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await web.TrySuspendAsync();
        }
        catch (Exception) { } // Shown again or closed while suspending: nothing to do.
    }

    void Unload(Tab tab)
    {
        if (tab.Page == null) return;
        tab.Page.Dispose();
        tab.View = null;
        tab.Notes = null;
    }

    // Closing every view ends all browser processes. Tabs stay in the strip and load again when shown.
    void UnloadTabs(bool keepLiveSearch)
    {
        unload.Stop();
        foreach (Tab tab in Tabs)
            if (tab.Notes == null && !(keepLiveSearch && Guides.IsLiveSearch(tab.Url))) Unload(tab);
    }

    // One line per tab, in order: address, scroll position and, if it is pulled out, the shape of its window.
    // Before those, one line with the address of the open tab, the shape of the overlay and that of the last pulled out window.
    void SaveTabs()
    {
        if (active == null || closing) return; // Not restored yet, or pulled out windows are already gone.
        List<string> lines = Tabs.Concat(popOuts.Select(window => window.Tab)).Where(tab => tab.Url != null && !Guides.IsSteamLogin(tab.Url))
            .Select(tab => tab.Url + "\t" + tab.Scroll + (tab.Window == null ? "" : "\t" + tab.Window.Shape)).ToList();
        if (lines.Count == 0) return;
        Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        lines.Insert(0, active.Url + "\t" + string.Join(",", b.X, b.Y, b.Width, b.Height) + "\t" + PopOut.Last);
        Save(LastPage, string.Join("\r\n", lines));
    }

    void RestoreTabs()
    {
        string open = saved.Length > 0 ? saved[0].Split('\t')[0] : null;
        var pulledOut = new Dictionary<Tab, int[]>();
        Tab last = null;
        foreach (string[] line in saved.Skip(saved.Length > 1 ? 1 : 0).Select(line => line.Split('\t'))) // The first version only saved one address.
        {
            if (!Guides.IsHttps(line[0]) && line[0] != Guides.Notes) continue;
            Tab tab = AddTab(line[0]);
            double scroll;
            if (line.Length > 1 && double.TryParse(line[1], NumberStyles.Float, CultureInfo.InvariantCulture, out scroll)) tab.Scroll = line[1];
            int[] shape = line.Length > 2 ? Guides.Numbers(line[2], 6) : null;
            if (shape != null) pulledOut.Add(tab, shape);
            else if (last == null || last.Url != open) last = tab;
        }
        if (last != null) Activate(last);
        else OpenTab(null);
        foreach (KeyValuePair<Tab, int[]> window in pulledOut) PullOut(window.Key, Point.Empty, window.Value);
    }

    void Save(string path, string text)
    {
        unsaved[path] = text;
        WriteUnsaved();
    }

    // Writes a new file first and then swaps it in, so a crash or power cut cannot leave half a file.
    void WriteUnsaved()
    {
        saveAgain.Stop();
        try
        {
            foreach (string path in unsaved.Keys.ToList())
            {
                string temporary = path + ".new";
                File.WriteAllText(temporary, unsaved[path]);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                unsaved.Remove(path);
            }
        }
        catch (Exception e)
        {
            if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
            saveAgain.Start(); // For example a virus scanner has the file open.
        }
    }

    // The hotkey only exists while PoE2 or the overlay is in front, see FollowGame.
    void Toggle()
    {
        wanted = !Visible;
        if (wanted) ShowOverlay(true);
        else
        {
            HideOverlay();
            SetForegroundWindow(game);
        }
    }

    // Asked for from outside the game, by starting the exe or clicking the tray icon.
    public void Request()
    {
        wanted = true;
        FollowGame();
        if (!Visible) WaitingForGame();
    }

    // Runs whenever another window comes to the front, so nothing has to be polled.
    void FollowGame()
    {
        if (!IsHandleCreated) return; // Closing our windows brings another one to the front, too.
        IntPtr front = GetForegroundWindow();
        int owner;
        GetWindowThreadProcessId(GetAncestor(front, GA_ROOTOWNER), out owner);
        if (front == IntPtr.Zero || owner == ownProcess) return;
        if (IsGame(front))
        {
            if (active == null) RestoreTabs();
            foreach (PopOut window in popOuts)
                if (!window.Visible) { window.Show(); Wake(window.Tab); }
            game = front;
            RegisterHotKey(Handle, 1, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (int)Keys.G);
            if (wanted && !Visible) ShowOverlay(false);
        }
        else
        {
            UnregisterHotKey(Handle, 1);
            foreach (PopOut window in popOuts)
                if (window.Visible) { Sleep(window.Tab); window.Hide(); }
            if (Visible) HideOverlay();
        }
    }

    // The first Path of Exile uses the same process names, so the title decides; the process name rules out web pages.
    static bool IsGame(IntPtr window)
    {
        var title = new StringBuilder(64);
        GetWindowText(window, title, title.Capacity);
        if (title.ToString() != "Path of Exile 2") return false;
        int id;
        GetWindowThreadProcessId(window, out id);
        try { using (Process process = Process.GetProcessById(id)) return process.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; } // It just closed.
    }

    void ShowOverlay(bool focus)
    {
        unload.Stop();
        Show();
        if (focus) Activate();
        Wake(active);
    }

    void HideOverlay()
    {
        Sleep(active); // Before Hide: WinForms does not tell the view when only its window is hidden, and a visible view cannot be suspended.
        Hide();
        unload.Start();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        foreach (PopOut window in popOuts) window.ApplyIgnoreMouse(Visible);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        SaveTabs();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason != CloseReason.UserClosing) return;
        e.Cancel = true; // The X only hides; the tray icon closes the app.
        if (Visible) Toggle();
    }

    // Always on top. The TopMost property would also take the keyboard focus on startup, while still hidden.
    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= WS_EX_TOPMOST; return p; }
    }

    // Showing the overlay again after switching back to the game must not take the keyboard from it.
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        if (!RegisterHotKey(Handle, 1, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (int)Keys.G))
            MessageBox.Show("Ctrl+Shift+G is already used by another program, so it cannot show or hide the overlay.", "PoE2 Overlay");
        UnregisterHotKey(Handle, 1); // Checked once here; from now on it is only taken while PoE2 is in front.
        SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, foregroundChanged, 0, 0, 0);
        BeginInvoke(new Action(FollowGame));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) Toggle();
        if (m.Msg == WM_REQUEST) Request();
        base.WndProc(ref m);
    }

    public static void Start(bool hidden)
    {
        bool first;
        using (new System.Threading.Mutex(true, "PoE2Overlay", out first))
        {
            if (!first)
            {
                // Already running: let that one open instead.
                if (!hidden) PostMessage(HWND_BROADCAST, WM_REQUEST, IntPtr.Zero, IntPtr.Zero);
                return;
            }
            Application.EnableVisualStyles();
            Directory.CreateDirectory(DataDir);
            if (Autostart.Enabled) Autostart.Enabled = true; // The exe may have been moved.

            using (var overlay = new Overlay())
            using (var menu = new ContextMenuStrip())
            using (var icon = new Icon(new MemoryStream(Program.Resource("app.ico")), SystemInformation.SmallIconSize))
            using (var tray = new NotifyIcon { Icon = icon, Text = "PoE2 Overlay (Ctrl+Shift+G)", ContextMenuStrip = menu, Visible = true })
            {
                menu.Items.Add("Close", null, delegate { Application.Exit(); });
                tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) overlay.Request(); };
                overlay.WaitingForGame += delegate { tray.ShowBalloonTip(5000, "PoE2 Overlay", "Ready. It opens when you switch to Path of Exile 2.", ToolTipIcon.None); };
                overlay.FormClosed += delegate { Application.ExitThread(); }; // For example ended from Task Manager.
                IntPtr handle = overlay.Handle; // Creates the hidden window, which registers the hotkey.
                if (!hidden) overlay.Request();
                Application.Run();
                overlay.WriteUnsaved();
            }
        }
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, int flags);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(int first, int last, IntPtr module, WinEventProc callback, int process, int thread, int flags);
    delegate void WinEventProc(IntPtr hook, int e, IntPtr window, int obj, int child, int thread, int time);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string theme, string ids);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

// Separate from Overlay: the WebView2 libraries inside the exe must be findable before Overlay is touched.
static class Program
{
    public static byte[] Resource(string name)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (stream == null) return null;
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
        {
            byte[] library = Resource(new AssemblyName(e.Name).Name + ".dll");
            return library == null ? null : Assembly.Load(library);
        };
        Overlay.Start(args.Contains("--tray"));
    }
}
