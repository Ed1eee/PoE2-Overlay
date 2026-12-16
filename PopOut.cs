using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A tab pulled out into its own small window, for example a video that stays next to the game.
class PopOut : Form
{
    const int WM_NCHITTEST = 0x84, WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, WS_EX_TOPMOST = 8, WS_EX_TRANSPARENT = 0x20;
    const int Grip = 5;

    // The next window opens the way the last one was left.
    static Size lastSize = new Size(560, 350);
    static int lastOpacity = 100;
    public static string Last { get { return string.Join(",", lastSize.Width, lastSize.Height, lastOpacity); } }

    public static void SetLast(string text)
    {
        int[] last = Guides.Numbers(text, 3);
        if (last == null) return;
        lastSize = new Size(last[0], last[1]);
        lastOpacity = Math.Max(30, Math.Min(100, last[2]));
    }

    // Whether the title bar is on a screen; a monitor may be gone since the last time.
    public static bool IsReachable(Rectangle window)
    {
        return Screen.AllScreens.Any(screen => { Rectangle bar = Rectangle.Intersect(screen.Bounds, new Rectangle(window.X, window.Y, window.Width, 30)); return bar.Width > 50 && bar.Height > 15; });
    }

    // Position, size, opacity and whether it ignores the mouse, for opening it the same way the next time.
    public string Shape { get { return string.Join(",", Left, Top, Width, Height, opacity.Value, ignoreMouse.Checked ? 1 : 0); } }

    public readonly Tab Tab;
    public event Action BackToTabs, IgnoreMouseChanged, ShapeChanged;
    readonly CheckBox ignoreMouse;
    readonly TrackBar opacity;
    bool clickThrough;
    readonly ToolStripStatusLabel title = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    public PopOut(Tab tab, Point at, int[] shape)
    {
        Tab = tab;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(62, 62, 70);
        Padding = new Padding(Grip);
        MinimumSize = new Size(360, 190);
        StartPosition = FormStartPosition.Manual;
        Rectangle screen = Screen.FromPoint(at).WorkingArea;
        Size = new Size(Math.Min(lastSize.Width, screen.Width), Math.Min(lastSize.Height, screen.Height));
        Location = new Point(
            Math.Max(screen.Left, Math.Min(at.X - Width / 2, screen.Right - Width)),
            Math.Max(screen.Top, Math.Min(at.Y - 15, screen.Bottom - Height)));
        if (shape != null)
        {
            var bounds = new Rectangle(shape[0], shape[1], shape[2], shape[3]);
            if (IsReachable(bounds)) Bounds = bounds;
        }
        int percent = shape == null ? lastOpacity : Math.Max(30, Math.Min(100, shape[4]));
        Opacity = percent / 100.0;

        // A status strip, because only there a label can take up whatever width is left.
        var bar = new PopOutBar { Dock = DockStyle.Top, SizingGrip = false, ShowItemToolTips = true, BackColor = Color.FromArgb(32, 32, 36), ForeColor = Color.Gainsboro, Font = new Font("Segoe UI", 9) };
        bar.Renderer = new ToolStripProfessionalRenderer(new DarkColors()) { RoundedEdges = false };
        opacity = OpacitySlider(percent, 90, bar.BackColor);
        opacity.Height = 22;
        opacity.ValueChanged += delegate { lastOpacity = opacity.Value; Opacity = opacity.Value / 100.0; ShapeChanged(); };
        var back = new ToolStripButton("←") { ToolTipText = "Back" };
        back.Click += delegate { if (Tab.Web != null) Tab.Web.GoBack(); };
        var forward = new ToolStripButton("→") { ToolTipText = "Forward" };
        forward.Click += delegate { if (Tab.Web != null) Tab.Web.GoForward(); };
        var toTabs = new ToolStripButton("⤶") { ToolTipText = "Back to the tabs" };
        toTabs.Click += delegate { BackToTabs(); };
        var close = new ToolStripButton("✕") { ToolTipText = "Close" };
        close.Click += delegate { Close(); };
        ignoreMouse = new CheckBox { Text = "Ignore mouse", AutoSize = true, BackColor = bar.BackColor, ForeColor = bar.ForeColor, Checked = shape != null && shape[5] == 1 };
        ignoreMouse.CheckedChanged += delegate { IgnoreMouseChanged(); ShapeChanged(); };
        var ignoreMouseItem = new ToolStripControlHost(ignoreMouse) { ToolTipText = "Clicks go through this window to the game while the tabs are hidden. Press Ctrl+Shift+G to show the tabs and change it back." };
        bar.Items.AddRange(new ToolStripItem[] { back, forward, title, ignoreMouseItem, new ToolStripControlHost(opacity) { ToolTipText = "Opacity" }, toTabs, close });
        title.MouseDown += (s, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero); // Windows moves the window from here.
        };
        Controls.Add(bar);
    }

    // Below 30% a window is too hard to find again.
    public static TrackBar OpacitySlider(int percent, int width, Color back)
    {
        return new TrackBar { Minimum = 30, Maximum = 100, Value = percent, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Width = width, AutoSize = false, Height = 30, BackColor = back, AccessibleName = "Opacity" };
    }

    // With the tabs showing, the window always takes the mouse, or the box could never be unchecked.
    public bool ApplyIgnoreMouse(bool tabsShown)
    {
        clickThrough = ignoreMouse.Checked && !tabsShown;
        UpdateStyles();
        // Clicks only pass through to other programs while a window is at least slightly see-through.
        Opacity = Math.Min(opacity.Value / 100.0, clickThrough ? 0.998 : 1);
        return clickThrough;
    }

    public void ShowTitle(string text)
    {
        Text = text;
        title.Text = text.Replace("&", "&&");
    }

    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= WS_EX_TOPMOST | (clickThrough ? WS_EX_TRANSPARENT : 0); return p; }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        lastSize = Size;
        ShapeChanged();
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != WM_NCHITTEST) return;
        // Only the thin edge around the content gets here, so this makes the window resizable on all sides.
        Point p = PointToClient(new Point(unchecked((int)(long)m.LParam)));
        int column = p.X < 3 * Grip ? 0 : p.X >= Width - 3 * Grip ? 2 : 1, row = p.Y < 3 * Grip ? 0 : p.Y >= Height - 3 * Grip ? 2 : 1;
        m.Result = (IntPtr)new[] { 13, 12, 14, 10, 1, 11, 16, 15, 17 }[row * 3 + column];
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
}

// While the game is in front, a tool strip would swallow the first click and only activate its window.
static class FirstClick
{
    const int WM_MOUSEACTIVATE = 0x21, MA_ACTIVATE = 1, MA_ACTIVATEANDEAT = 2;

    public static void Keep(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE && m.Result == (IntPtr)MA_ACTIVATEANDEAT) m.Result = (IntPtr)MA_ACTIVATE;
    }
}

class PopOutBar : StatusStrip
{
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        FirstClick.Keep(ref m);
    }
}

// Reports dragging across the whole strip; on its own a tool strip only tells the single item under the mouse.
class TabStrip : ToolStrip
{
    public event Action<Point> Dragged, Dropped;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        FirstClick.Keep(ref m);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left) Dragged(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Dropped(e.Location);
    }
}
