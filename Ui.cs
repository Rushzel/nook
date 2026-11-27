using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The hub's Windows 11 dark look, colours as in docs/hub-mockup.html. The hub is always dark: the native
// controls WinForms has don't follow a light theme either, and one look is less to keep right.
static class Ui
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string appName, string idList);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    const int DarkTitleBar = 20;
    const int CornerPreference = 33;
    const int BorderColour = 34;
    const int CaptionColour = 35;

    public static readonly Color Window = Color.FromArgb(0x1c, 0x1c, 0x1c);
    public static readonly Color Pane = Color.FromArgb(0x20, 0x20, 0x20);
    public static readonly Color Card = Color.FromArgb(0x2b, 0x2b, 0x2b);
    public static readonly Color CardHover = Color.FromArgb(0x32, 0x32, 0x32);
    public static readonly Color NavHover = Color.FromArgb(0x2d, 0x2d, 0x2d);
    public static readonly Color Text = Color.White;
    public static readonly Color Muted = Color.FromArgb(0xa6, 0xa6, 0xa6);
    public static readonly Color Dim = Color.FromArgb(0x5c, 0x5c, 0x5c);
    public static readonly Color Accent = Color.FromArgb(0x60, 0xcd, 0xff);
    public static readonly Color AccentText = Color.Black;
    public static readonly Color Warning = Color.FromArgb(0xfc, 0xe1, 0x00);
    public static readonly Color Field = Color.FromArgb(0x2f, 0x2f, 0x2f);
    public static readonly Color FieldBorder = Color.FromArgb(0x3c, 0x3c, 0x3c);
    public static readonly Color Control = Color.FromArgb(0x37, 0x37, 0x37);
    public static readonly Color ControlBorder = Color.FromArgb(0x44, 0x44, 0x44);
    public static readonly Color Outline = Color.FromArgb(0x9a, 0x9a, 0x9a);
    public static readonly Color Knob = Color.FromArgb(0xcf, 0xcf, 0xcf);

    static int dpi;

    public static int Scaled(int pixels)
    {
        if (dpi == 0) using (var graphics = Graphics.FromHwnd(IntPtr.Zero)) dpi = (int)graphics.DpiX;
        return pixels * dpi / 96;
    }

    static Font Pixels(string family, int size)
    {
        return new Font(family, Scaled(size), FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public static readonly Font TextFont = Pixels("Segoe UI", 14);
    public static readonly Font SmallFont = Pixels("Segoe UI", 12);
    public static readonly Font TinyFont = Pixels("Segoe UI", 11);
    public static readonly Font StrongFont = Pixels("Segoe UI Semibold", 14);
    public static readonly Font NumberFont = Pixels("Segoe UI Semibold", 16);
    public static readonly Font HeroFont = Pixels("Segoe UI Semibold", 18);
    public static readonly Font TitleFont = Pixels("Segoe UI Semibold", 28);
    public static readonly Font LevelFont = Pixels("Segoe UI Semibold", 13);

    public static Font GlyphFont(int size)
    {
        return new Font(Icons.IconFont(), Scaled(size), FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public static void Theme(Control control, string theme)
    {
        if (control.IsHandleCreated) SetWindowTheme(control.Handle, theme, null);
        control.HandleCreated += (s, e) => SetWindowTheme(((Control)s).Handle, theme, null);
    }

    public static void DarkTitle(Form form)
    {
        form.HandleCreated += (s, e) =>
        {
            int on = 1, colour = Window.R | Window.G << 8 | Window.B << 16;
            DwmSetWindowAttribute(form.Handle, DarkTitleBar, ref on, sizeof(int));
            DwmSetWindowAttribute(form.Handle, CaptionColour, ref colour, sizeof(int));
        };
    }

    // Windows 11 rounds the window and draws its border; older Windows ignores both and keeps a square popup.
    public static void RoundPopup(Control popup, Color border)
    {
        popup.HandleCreated += (s, e) =>
        {
            int round = 2, colour = border.R | border.G << 8 | border.B << 16;
            DwmSetWindowAttribute(popup.Handle, CornerPreference, ref round, sizeof(int));
            DwmSetWindowAttribute(popup.Handle, BorderColour, ref colour, sizeof(int));
        };
    }

    public static ComboBox DropDown(int width)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FormattingEnabled = true, Width = width, BackColor = Field, ForeColor = Text, Font = TextFont };
        Theme(box, "DarkMode_CFD");
        return box;
    }

    public static Button DialogButton(string text)
    {
        var button = new Button { Text = text, FlatStyle = FlatStyle.System, AutoSize = true, MinimumSize = new Size(Scaled(96), Scaled(30)) };
        Theme(button, "DarkMode_Explorer");
        return button;
    }

    static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var grandchild in AllControls(child)) yield return grandchild;
        }
    }

    public static void DarkDialog(Form form)
    {
        form.BackColor = Window;
        form.ForeColor = Text;
        DarkTitle(form);
        foreach (var control in AllControls(form))
        {
            if (control is TextBox)
            {
                control.BackColor = Field;
                control.ForeColor = Text;
                Theme(control, "DarkMode_CFD");
            }
            else if (control is CheckBox) Theme(control, "DarkMode_Explorer");
        }
    }

    public static GraphicsPath Rounded(Rectangle box, int radius)
    {
        return Icons.Rounded(new RectangleF(box.X, box.Y, box.Width, box.Height), radius);
    }

    public static void Fill(Graphics graphics, Rectangle box, int radius, Color colour)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Rounded(box, radius))
        using (var brush = new SolidBrush(colour))
            graphics.FillPath(brush, path);
    }

    public static void Stroke(Graphics graphics, Rectangle box, int radius, Color colour, float width)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Rounded(box, radius))
        using (var pen = new Pen(colour, width))
            graphics.DrawPath(pen, path);
    }

    public static void Glyph(Graphics graphics, string glyph, Font font, Color colour, Rectangle box)
    {
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var brush = new SolidBrush(colour))
        using (var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            graphics.DrawString(glyph, font, brush, box, format);
    }

    public static Size Measure(string text, Font font, int width)
    {
        return TextRenderer.MeasureText(text, font, new Size(Math.Max(width, 1), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
    }

    public static void Write(Graphics graphics, string text, Font font, Color colour, Rectangle box)
    {
        TextRenderer.DrawText(graphics, text, font, box, colour, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}

// Base for the hub's own controls: double-buffered, keyboard reachable, Space or Enter clicks, visible focus.
class Painted : Control
{
    protected bool Hover;

    public Painted()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        TabStop = true;
        Font = Ui.TextFont;
        ForeColor = Ui.Text;
    }

    protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (CanSelect) Focus();
        base.OnMouseDown(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
    }

    protected void FocusRing(Graphics graphics, Rectangle box, int radius)
    {
        if (Focused && ShowFocusCues) Ui.Stroke(graphics, Rectangle.Inflate(box, -1, -1), radius, Ui.Text, 2);
    }

    // Screen readers get the role, name and checked state from here.
    protected virtual AccessibleStates States { get { return AccessibleStates.Focusable | (Focused ? AccessibleStates.Focused : 0) | (Enabled ? 0 : AccessibleStates.Unavailable); } }
    protected virtual string AccessibleText { get { return null; } }

    protected override AccessibleObject CreateAccessibilityInstance()
    {
        return new PaintedAccessible(this);
    }

    sealed class PaintedAccessible : ControlAccessibleObject
    {
        readonly Painted owner;
        public PaintedAccessible(Painted owner) : base(owner) { this.owner = owner; }
        public override AccessibleStates State { get { return owner.States; } }
        public override string Value { get { return owner.AccessibleText ?? base.Value; } set { } }
        public override void DoDefaultAction() { if (owner.Enabled) owner.OnClick(EventArgs.Empty); }
        public override string DefaultAction { get { return "Press"; } }
    }
}

sealed class TextBlock : Painted
{
    public TextBlock(string text, Font font, Color colour, Padding margin)
    {
        Text = text;
        Font = font;
        ForeColor = colour;
        Margin = margin;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.StaticText;
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    public override Size GetPreferredSize(Size proposed)
    {
        return Text.Length == 0 ? Size.Empty : new Size(proposed.Width, Ui.Measure(Text, Font, proposed.Width).Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Ui.Write(e.Graphics, Text, Font, ForeColor, ClientRectangle);
    }
}

// The page is a vertical stack of full-width children, each as tall as it asks to be.
sealed class Page : Panel
{
    // Not Controls: WinForms reorders that to match the windows' stacking when a child that started hidden is first shown,
    // which moved headers and cards out of place.
    readonly List<Control> order = new List<Control>();

    public Page()
    {
        AutoScroll = true;
        BackColor = Ui.Pane;
        Padding = new Padding(Ui.Scaled(32), Ui.Scaled(24), Ui.Scaled(32), Ui.Scaled(32));
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        Ui.Theme(this, "DarkMode_Explorer");
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Only the top-left corner is round, as in Windows 11 Settings; the others meet the window edge.
        int r = Ui.Scaled(8);
        using (var path = new GraphicsPath())
        {
            path.AddArc(0, 0, r * 2, r * 2, 180, 90);
            path.AddLine(r, 0, Width, 0);
            path.AddLine(Width, 0, Width, Height);
            path.AddLine(Width, Height, 0, Height);
            path.CloseFigure();
            Region = new Region(path);
        }
    }

    protected override void OnControlAdded(ControlEventArgs e) { order.Add(e.Control); base.OnControlAdded(e); }
    protected override void OnControlRemoved(ControlEventArgs e) { order.Remove(e.Control); base.OnControlRemoved(e); }

    // Adds a child just above another, such as a new mode card above "Add a mode".
    public void Insert(Control child, Control before)
    {
        Controls.Add(child);
        order.Remove(child);
        order.Insert(order.IndexOf(before), child);
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        int width = ClientSize.Width - Padding.Horizontal;
        int y = Padding.Top;
        for (int i = 0; i < order.Count; i++)
        {
            var child = order[i];
            child.TabIndex = i;
            if (!child.Visible) continue;
            y += child.Margin.Top;
            int height = child.GetPreferredSize(new Size(width, 0)).Height;
            child.SetBounds(Padding.Left + AutoScrollPosition.X, y + AutoScrollPosition.Y, width, height);
            y += height + child.Margin.Bottom;
        }
        var wanted = new Size(0, y + Padding.Bottom);
        if (AutoScrollMinSize != wanted) AutoScrollMinSize = wanted;
        // The base layout is what shows the scroll bar and sets how far the page can scroll.
        base.OnLayout(e);
    }
}

// A row card: an optional glyph, a title and a muted line under it, with its controls on the right.
class Card : Painted
{
    public string Glyph, Subtitle;
    public Font GlyphFont;
    public bool Marked;
    Control leading;
    public readonly List<Control> Accessories = new List<Control>();
    static readonly Font DefaultGlyphFont = Ui.GlyphFont(18);

    public Card(string title, string subtitle, params Control[] accessories)
    {
        Text = title;
        Subtitle = subtitle;
        BackColor = Ui.Card;
        Margin = new Padding(0, 0, 0, Ui.Scaled(3));
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = title;
        foreach (var control in accessories) Add(control);
    }

    public void Add(Control control)
    {
        Accessories.Add(control);
        Controls.Add(control);
        if (string.IsNullOrEmpty(control.AccessibleName)) control.AccessibleName = Text;
        if (string.IsNullOrEmpty(control.AccessibleDescription)) control.AccessibleDescription = Subtitle;
    }

    // A card that is itself a choice: clicking it, or Space on it, picks it, and Marked shows the one picked.
    public void MakePickable()
    {
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.RadioButton;
    }

    bool Pickable { get { return GetStyle(ControlStyles.Selectable); } }

    protected override AccessibleStates States { get { return base.States | (Marked ? AccessibleStates.Checked : 0); } }

    // A control in the glyph's place, such as the radio on a display mode.
    public Control Leading
    {
        get { return leading; }
        set
        {
            leading = value;
            Controls.Add(value);
            if (string.IsNullOrEmpty(value.AccessibleName)) value.AccessibleName = Text;
        }
    }

    protected int Pad { get { return Ui.Scaled(16); } }

    int TextLeft { get { return Pad + (Glyph != null || leading != null ? Ui.Scaled(24) + Pad : 0); } }

    int AccessoriesWidth()
    {
        return Accessories.Where(a => a.Visible).Sum(a => a.Width + Ui.Scaled(12));
    }

    int TextHeight(int width)
    {
        int available = width - TextLeft - AccessoriesWidth() - Pad;
        int height = Ui.Measure(Text, Font, available).Height;
        if (!string.IsNullOrEmpty(Subtitle)) height += Ui.Scaled(2) + Ui.Measure(Subtitle, Ui.SmallFont, available).Height;
        return height;
    }

    public override Size GetPreferredSize(Size proposed)
    {
        int content = Math.Max(TextHeight(proposed.Width), Accessories.Where(a => a.Visible).Select(a => a.Height).DefaultIfEmpty(0).Max());
        return new Size(proposed.Width, Math.Max(content + Ui.Scaled(28), Ui.Scaled(string.IsNullOrEmpty(Subtitle) ? 52 : 68)));
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (leading != null) leading.Location = new Point(Pad, (Height - leading.Height) / 2);
        int x = Width - Pad;
        foreach (var control in Accessories.Where(a => a.Visible).Reverse())
        {
            x -= control.Width;
            control.Location = new Point(x, (Height - control.Height) / 2);
            x -= Ui.Scaled(12);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : Ui.Pane);
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        Ui.Fill(g, box, Ui.Scaled(6), Pickable && Hover ? Ui.CardHover : BackColor);
        if (Marked) Ui.Fill(g, new Rectangle(0, Ui.Scaled(12), Ui.Scaled(3), Height - Ui.Scaled(24)), Ui.Scaled(2), Ui.Accent);
        if (Pickable) FocusRing(g, box, Ui.Scaled(6));
        if (Glyph != null)
            Ui.Glyph(g, Glyph, GlyphFont ?? DefaultGlyphFont, Ui.Text, new Rectangle(Pad, 0, Ui.Scaled(24), Height));
        int available = Width - TextLeft - AccessoriesWidth() - Pad;
        int top = (Height - TextHeight(Width)) / 2;
        var title = Ui.Measure(Text, Font, available);
        Ui.Write(g, Text, Font, Ui.Text, new Rectangle(TextLeft, top, available, title.Height));
        if (!string.IsNullOrEmpty(Subtitle))
            Ui.Write(g, Subtitle, Ui.SmallFont, Ui.Muted, new Rectangle(TextLeft, top + title.Height + Ui.Scaled(2), available, Height));
    }
}

sealed class Toggle : Painted
{
    bool on;
    readonly string onText, offText;
    public event EventHandler Toggled;

    public Toggle(string onText, string offText)
    {
        this.onText = onText;
        this.offText = offText;
        AccessibleRole = AccessibleRole.CheckButton;
        Size = new Size(Ui.Scaled(40) + Ui.Scaled(10) + Math.Max(TextRenderer.MeasureText(onText, Font).Width, TextRenderer.MeasureText(offText, Font).Width), Ui.Scaled(28));
    }

    public bool On
    {
        get { return on; }
        set { if (on != value) { on = value; Invalidate(); } }
    }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;
        On = !On;
        if (Toggled != null) Toggled(this, e);
        base.OnClick(e);
    }

    protected override AccessibleStates States { get { return base.States | (on ? AccessibleStates.Checked : 0); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int w = Ui.Scaled(40), h = Ui.Scaled(20);
        var track = new Rectangle(Width - w - 2, (Height - h) / 2, w, h);
        TextRenderer.DrawText(g, on ? onText : offText, Font, new Rectangle(0, 0, track.X - Ui.Scaled(10), Height), Enabled ? Ui.Muted : Ui.Dim,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        int knob = Ui.Scaled(Hover && Enabled ? 14 : 12);
        int knobY = track.Y + (h - knob) / 2;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (on && Enabled)
        {
            Ui.Fill(g, track, h / 2, Ui.Accent);
            using (var brush = new SolidBrush(Ui.AccentText)) g.FillEllipse(brush, track.Right - Ui.Scaled(4) - knob, knobY, knob, knob);
        }
        else
        {
            Ui.Stroke(g, track, h / 2, Enabled ? Ui.Outline : Ui.Dim, 1);
            using (var brush = new SolidBrush(Enabled ? Ui.Knob : Ui.Dim))
                g.FillEllipse(brush, on ? track.Right - Ui.Scaled(4) - knob : track.X + Ui.Scaled(4), knobY, knob, knob);
        }
        FocusRing(g, Rectangle.Inflate(track, 3, 3), h / 2 + 3);
    }
}

// A slider that stops only on its options and skips those in Off. Like Slider, it sends Picked when a drag ends or a key moves it.
sealed class Steps : Painted
{
    public readonly string[] Options;
    public readonly HashSet<int> Off = new HashSet<int>();
    readonly int edge;
    int selected = -1, start;
    bool dragging;
    public event EventHandler Picked;

    public Steps(params string[] options)
    {
        Options = options;
        AccessibleRole = AccessibleRole.Slider;
        edge = Math.Max(Ui.Scaled(10), options.Max(o => TextRenderer.MeasureText(o, Ui.SmallFont).Width) / 2 + Ui.Scaled(2));
        Size = new Size(Ui.Scaled(options.Length > 3 ? 320 : 200) + 2 * edge, Ui.Scaled(48));
    }

    public int Selected
    {
        get { return selected; }
        set { if (!dragging && selected != value) { selected = value; Invalidate(); } }
    }

    protected override string AccessibleText { get { return selected >= 0 ? Options[selected] : ""; } }

    int TrackY { get { return Ui.Scaled(14); } }

    int X(int index) { return Options.Length < 2 ? Width / 2 : edge + index * (Width - 2 * edge) / (Options.Length - 1); }

    // The option nearest x that isn't in Off, or -1 when every option is off.
    public static int Nearest(int[] positions, ICollection<int> off, int x)
    {
        int best = -1;
        for (int i = 0; i < positions.Length; i++)
            if (!off.Contains(i) && (best < 0 || Math.Abs(positions[i] - x) < Math.Abs(positions[best] - x))) best = i;
        return best;
    }

    int Nearest(int x) { return Nearest(Enumerable.Range(0, Options.Length).Select(X).ToArray(), Off, x); }

    void Set(int index, bool commit)
    {
        if (index < 0 || index == selected) return;
        selected = index;
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        if (commit && Picked != null) Picked(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        dragging = true;
        start = selected;
        Set(Nearest(e.X), false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) Set(Nearest(e.X), false);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            Set(Nearest(e.X), false);
            if (selected != start && Picked != null) Picked(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = e.KeyCode == Keys.Left || e.KeyCode == Keys.Down ? -1 : e.KeyCode == Keys.Right || e.KeyCode == Keys.Up ? 1 : 0;
        if (e.KeyCode == Keys.Home) Set(Nearest(int.MinValue / 2), true);
        else if (e.KeyCode == Keys.End) Set(Nearest(int.MaxValue / 2), true);
        for (int i = selected + step; step != 0 && i >= 0 && i < Options.Length; i += step)
            if (!Off.Contains(i)) { Set(i, true); break; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int y = TrackY, bar = Ui.Scaled(4), tick = Ui.Scaled(10), last = Options.Length - 1;
        var accent = Enabled ? Ui.Accent : Ui.Dim;
        Ui.Fill(g, new Rectangle(X(0), y - bar / 2, X(last) - X(0), bar), bar / 2, Ui.Outline);
        if (selected > 0) Ui.Fill(g, new Rectangle(X(0), y - bar / 2, X(selected) - X(0), bar), bar / 2, accent);
        for (int i = 0; i <= last; i++)
        {
            using (var brush = new SolidBrush(i <= selected ? accent : Ui.Outline)) g.FillRectangle(brush, X(i) - Ui.Scaled(1), y - tick / 2, Ui.Scaled(2), tick);
            var label = new Rectangle(X(i) - edge, y + Ui.Scaled(14), 2 * edge, Ui.Scaled(18));
            TextRenderer.DrawText(g, Options[i], Ui.SmallFont, label, i == selected ? Ui.Text : Off.Contains(i) ? Ui.Dim : Ui.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPadding);
        }
        if (selected < 0) return;
        int at = X(selected), knob = Ui.Scaled(20), inner = Ui.Scaled(Hover || dragging ? 14 : 12);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(Ui.Control)) g.FillEllipse(brush, at - knob / 2, y - knob / 2, knob, knob);
        using (var brush = new SolidBrush(accent)) g.FillEllipse(brush, at - inner / 2, y - inner / 2, inner, inner);
        FocusRing(g, new Rectangle(at - knob / 2 - 3, y - knob / 2 - 3, knob + 6, knob + 6), knob / 2 + 3);
    }
}

// A drop-down shown as plain text and a chevron; clicking opens a Windows 11 style list over it. Setting Value never
// sends Picked, so a sync can't write anything. A value missing from the list (hand-edited, or set by other software)
// is added in order so it still shows.
sealed class Choice : Painted
{
    readonly List<int> values;
    readonly Func<int, string> label;
    readonly ChoiceList list;
    int value;
    bool closedByThisClick;
    public event EventHandler Picked;

    public Choice(IEnumerable<int> values, Func<int, string> label)
    {
        this.values = values.ToList();
        this.label = label;
        value = this.values[0];
        AccessibleRole = AccessibleRole.ComboBox;
        list = new ChoiceList(this);
        // The click that closes the list by landing on this control would otherwise open it again.
        list.Closed += (s, e) => closedByThisClick = e.CloseReason == ToolStripDropDownCloseReason.AppClicked && ClientRectangle.Contains(PointToClient(MousePosition));
        Fit();
    }

    public IList<int> Values { get { return values; } }
    public string Label(int v) { return label(v); }

    public int Value
    {
        get { return value; }
        set
        {
            if (!values.Contains(value)) values.Insert(values.Count(v => v < value), value);
            if (this.value == value) return;
            this.value = value;
            Fit();
        }
    }

    internal void Pick(int v)
    {
        if (v == value) return;
        Value = v;
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        if (Picked != null) Picked(this, EventArgs.Empty);
    }

    void Fit()
    {
        Size = new Size(TextRenderer.MeasureText(label(value), Font).Width + Ui.Scaled(40), Ui.Scaled(32));
        Invalidate();
    }

    protected override string AccessibleText { get { return label(value); } }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (closedByThisClick) closedByThisClick = false;
        else if (!list.Visible) list.Open();
    }

    protected override void OnMouseLeave(EventArgs e) { closedByThisClick = false; base.OnMouseLeave(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) list.Dispose();
        base.Dispose(disposing);
    }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int at = values.IndexOf(value);
        if (e.KeyCode == Keys.Down && e.Alt) list.Open();
        else if (e.KeyCode == Keys.Up && at > 0) Pick(values[at - 1]);
        else if (e.KeyCode == Keys.Down && at < values.Count - 1) Pick(values[at + 1]);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        if (Hover || list.Visible) Ui.Fill(g, box, Ui.Scaled(4), ChoiceList.Row);
        TextRenderer.DrawText(g, label(value), Font, new Rectangle(Ui.Scaled(10), 0, Width, Height), Enabled ? Ui.Text : Ui.Dim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        using (var font = Ui.GlyphFont(12))
            Ui.Glyph(g, "", font, Ui.Muted, new Rectangle(Width - Ui.Scaled(28), 0, Ui.Scaled(20), Height));
        FocusRing(g, box, Ui.Scaled(4));
    }
}

// The open list, placed so the current value sits right over the closed control, as Windows 11 does.
sealed class ChoiceList : ToolStripDropDown
{
    public static readonly Color Back = Color.FromArgb(0x2c, 0x2c, 0x2c);
    public static readonly Color Border = Color.FromArgb(0x3d, 0x3d, 0x3d);
    public static readonly Color Row = Color.FromArgb(0x38, 0x38, 0x38);
    readonly Choice owner;
    int hot = -1;

    public ChoiceList(Choice owner)
    {
        this.owner = owner;
        AutoSize = false;
        Padding = Padding.Empty;
        DoubleBuffered = true;
        Font = Ui.TextFont;
        Ui.RoundPopup(this, Border);
    }

    static int Inset { get { return Ui.Scaled(4); } }
    static int RowHeight { get { return Ui.Scaled(34); } }
    static int TextLeft { get { return Inset + Ui.Scaled(16); } }

    public void Open()
    {
        var values = owner.Values;
        int width = values.Max(v => TextRenderer.MeasureText(owner.Label(v), Font).Width) + TextLeft + Ui.Scaled(28);
        Size = new Size(Math.Max(width, owner.Width), values.Count * RowHeight + 2 * Inset);
        hot = values.IndexOf(owner.Value);
        Show(owner, new Point(Ui.Scaled(10) - TextLeft, (owner.Height - RowHeight) / 2 - Inset - hot * RowHeight));
    }

    // A ToolStripDropDown with no items cancels its own opening; this one paints its rows itself instead of using items.
    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = false;
        base.OnOpening(e);
    }

    protected override void OnClosed(ToolStripDropDownClosedEventArgs e) { base.OnClosed(e); owner.Invalidate(); }

    int RowAt(Point point)
    {
        int row = (point.Y - Inset) / RowHeight;
        return point.Y >= Inset && row < owner.Values.Count ? row : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int row = RowAt(e.Location);
        if (row >= 0 && row != hot) { hot = row; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int row = RowAt(e.Location);
        if (e.Button == MouseButtons.Left && row >= 0) Choose(row);
    }

    void Choose(int row)
    {
        Close(ToolStripDropDownCloseReason.ItemClicked);
        owner.Pick(owner.Values[row]);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        int count = owner.Values.Count;
        if (key == Keys.Up || key == Keys.Down) { hot = Math.Max(0, Math.Min(count - 1, hot + (key == Keys.Up ? -1 : 1))); Invalidate(); return true; }
        if ((key == Keys.Enter || key == Keys.Space) && hot >= 0) { Choose(hot); return true; }
        return base.ProcessCmdKey(ref message, key);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Back); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var values = owner.Values;
        for (int i = 0; i < values.Count; i++)
        {
            var row = new Rectangle(Inset, Inset + i * RowHeight + Ui.Scaled(1), Width - 2 * Inset, RowHeight - Ui.Scaled(2));
            bool current = values[i] == owner.Value;
            if (current || i == hot) Ui.Fill(g, row, Ui.Scaled(4), Row);
            if (current) Ui.Fill(g, new Rectangle(row.X, row.Y + row.Height / 2 - Ui.Scaled(8), Ui.Scaled(3), Ui.Scaled(16)), Ui.Scaled(2), Ui.Accent);
            TextRenderer.DrawText(g, owner.Label(values[i]), Font, new Rectangle(TextLeft, row.Y, Width - TextLeft, row.Height), Ui.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}

// Sends its value when the drag ends or a key moves it, so a drag doesn't queue a write for every step.
sealed class Slider : Painted
{
    readonly int min, max, track, snap;
    readonly Func<int, string> format;
    readonly bool showValue;
    int value, start;
    bool dragging;
    public event EventHandler Changed, Committed;

    // A drag lands on multiples of snap; the arrow keys still move one step at a time.
    public Slider(int min, int max, Func<int, string> format, int track = 0, int snap = 1, bool showValue = true)
    {
        this.min = min;
        this.max = max;
        this.format = format;
        this.track = track > 0 ? track : Ui.Scaled(220);
        this.snap = snap;
        this.showValue = showValue;
        AccessibleRole = AccessibleRole.Slider;
        Size = new Size(this.track + (showValue ? Ui.Scaled(64) : 0), Ui.Scaled(32));
    }

    public int Value
    {
        get { return value; }
        set { if (!dragging && this.value != value) { this.value = Math.Max(min, Math.Min(max, value)); Invalidate(); } }
    }

    protected override string AccessibleText { get { return format(value); } }

    Rectangle Track { get { int knob = Ui.Scaled(20); return new Rectangle(knob / 2, Height / 2 - Ui.Scaled(2), track - knob, Ui.Scaled(4)); } }

    int X(int v) { return Track.X + (int)((long)(v - min) * Track.Width / (max - min)); }

    void Set(int v, bool commit)
    {
        v = Math.Max(min, Math.Min(max, v));
        bool changed = v != value;
        value = v;
        Invalidate();
        if (changed) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        if (changed && Changed != null) Changed(this, EventArgs.Empty);
        if (commit && changed && Committed != null) Committed(this, EventArgs.Empty);
    }

    int FromX(int x)
    {
        int v = min + (int)Math.Round((double)(x - Track.X) * (max - min) / Track.Width);
        return (int)Math.Round((double)v / snap) * snap;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        dragging = true;
        start = value;
        Set(FromX(e.X), false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) Set(FromX(e.X), false);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            Set(FromX(e.X), false);
            // A click that lands back where it started writes nothing, so it can't flatten a separate X and Y DPI.
            if (value != start && Committed != null) Committed(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = e.KeyCode == Keys.Left || e.KeyCode == Keys.Down ? -1 : e.KeyCode == Keys.Right || e.KeyCode == Keys.Up ? 1
            : e.KeyCode == Keys.PageDown ? -5 : e.KeyCode == Keys.PageUp ? 5 : 0;
        if (step != 0) Set(value + step, true);
        else if (e.KeyCode == Keys.Home) Set(min, true);
        else if (e.KeyCode == Keys.End) Set(max, true);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var track = Track;
        int at = X(value);
        Ui.Fill(g, track, track.Height / 2, Ui.Outline);
        int zero = X(Math.Max(min, Math.Min(max, 0)));
        Ui.Fill(g, Rectangle.FromLTRB(Math.Min(zero, at), track.Y, Math.Max(zero, at), track.Bottom), track.Height / 2, Enabled ? Ui.Accent : Ui.Dim);
        int knob = Ui.Scaled(20), inner = Ui.Scaled(Hover || dragging ? 14 : 12);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(Ui.Control)) g.FillEllipse(brush, at - knob / 2, Height / 2 - knob / 2, knob, knob);
        using (var brush = new SolidBrush(Enabled ? Ui.Accent : Ui.Dim)) g.FillEllipse(brush, at - inner / 2, Height / 2 - inner / 2, inner, inner);
        if (showValue)
            TextRenderer.DrawText(g, format(value), Font, new Rectangle(this.track, 0, Width - this.track, Height), Ui.Text,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        FocusRing(g, new Rectangle(at - knob / 2 - 3, Height / 2 - knob / 2 - 3, knob + 6, knob + 6), knob / 2 + 3);
    }
}

// A number field in the Windows 11 look. Enter or leaving the field sends the number; Escape puts the last one back.
sealed class NumberBox : Painted
{
    readonly TextBox field;
    readonly int min, max, step;
    int value;
    public event EventHandler Committed;

    public NumberBox(int min, int max, int step)
    {
        this.min = min;
        this.max = max;
        this.step = step;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        Size = new Size(Ui.Scaled(84), Ui.Scaled(32));
        field = new TextBox { BorderStyle = BorderStyle.None, BackColor = Ui.Field, ForeColor = Ui.Text, Font = Ui.TextFont, TextAlign = HorizontalAlignment.Right };
        field.SetBounds(Ui.Scaled(10), (Height - field.PreferredHeight) / 2, Width - Ui.Scaled(20), field.PreferredHeight);
        field.Leave += (s, e) => Commit();
        field.GotFocus += (s, e) => Invalidate();
        field.LostFocus += (s, e) => Invalidate();
        Controls.Add(field);
    }

    // Screen readers land on the text field, so it carries the name.
    protected override void OnCreateControl()
    {
        field.AccessibleName = AccessibleName;
        base.OnCreateControl();
    }

    public int Value
    {
        get { return value; }
        set { this.value = value; if (!field.Focused) field.Text = value.ToString("N0"); }
    }

    // Digits only, so "1,200" and "1200 DPI" both work; rounded to the step and kept within the limits.
    public static int Parse(string text, int min, int max, int step, int fallback)
    {
        string digits = new string(text.Where(char.IsDigit).ToArray());
        long number;
        if (digits.Length == 0 || !long.TryParse(digits, out number)) return fallback;
        number = (long)Math.Round((double)number / step) * step;
        return (int)Math.Max(min, Math.Min(max, number));
    }

    void Commit()
    {
        int typed = Parse(field.Text, min, max, step, value);
        field.Text = typed.ToString("N0");
        if (typed == value) return;
        value = typed;
        if (Committed != null) Committed(this, EventArgs.Empty);
    }

    // Caught here, before the hub's Escape closes the window.
    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == Keys.Enter) { Commit(); field.SelectAll(); return true; }
        if (key == Keys.Escape) { field.Text = value.ToString("N0"); field.SelectAll(); return true; }
        return base.ProcessCmdKey(ref message, key);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : Ui.Card);
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        Ui.Fill(g, box, Ui.Scaled(4), Ui.Field);
        Ui.Stroke(g, box, Ui.Scaled(4), Ui.FieldBorder, 1);
        bool focused = field.Focused;
        using (var brush = new SolidBrush(focused ? Ui.Accent : Ui.Outline))
            g.FillRectangle(brush, Ui.Scaled(2), Height - (focused ? Ui.Scaled(2) : 1), Width - Ui.Scaled(4), focused ? Ui.Scaled(2) : 1);
    }
}

sealed class FlatButton : Painted
{
    public FlatButton(string text)
    {
        Text = text;
        AccessibleRole = AccessibleRole.PushButton;
        Size = new Size(TextRenderer.MeasureText(text, Font).Width + Ui.Scaled(28), Ui.Scaled(32));
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Width = TextRenderer.MeasureText(Text, Font).Width + Ui.Scaled(28);
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        int r = Ui.Scaled(4);
        Ui.Fill(e.Graphics, box, r, Hover && Enabled ? Color.FromArgb(0x3d, 0x3d, 0x3d) : Ui.Control);
        Ui.Stroke(e.Graphics, box, r, Ui.ControlBorder, 1);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? Ui.Text : Ui.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        FocusRing(e.Graphics, box, r);
    }
}

sealed class GlyphButton : Painted
{
    readonly string glyph;
    static readonly Font Font14 = Ui.GlyphFont(14);

    public GlyphButton(string glyph, string name)
    {
        this.glyph = glyph;
        AccessibleName = name;
        AccessibleRole = AccessibleRole.PushButton;
        Size = new Size(Ui.Scaled(32), Ui.Scaled(32));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        if (Hover && Enabled) Ui.Fill(e.Graphics, box, Ui.Scaled(4), Ui.CardHover);
        Ui.Glyph(e.Graphics, glyph, Font14, !Enabled ? Ui.Dim : Hover ? Ui.Text : Ui.Muted, ClientRectangle);
        FocusRing(e.Graphics, box, Ui.Scaled(4));
    }
}

sealed class Radio : Painted
{
    bool on;

    public Radio()
    {
        AccessibleRole = AccessibleRole.RadioButton;
        Size = new Size(Ui.Scaled(24), Ui.Scaled(24));
    }

    public bool On
    {
        get { return on; }
        set { if (on != value) { on = value; Invalidate(); } }
    }

    protected override AccessibleStates States { get { return base.States | (on ? AccessibleStates.Checked : 0); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int d = Ui.Scaled(18);
        var circle = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (on)
        {
            using (var brush = new SolidBrush(Ui.Accent)) g.FillEllipse(brush, circle);
            var dot = Rectangle.Inflate(circle, -Ui.Scaled(5), -Ui.Scaled(5));
            using (var brush = new SolidBrush(BackColor)) g.FillEllipse(brush, dot);
        }
        else
        {
            if (Hover) using (var brush = new SolidBrush(Ui.CardHover)) g.FillEllipse(brush, circle);
            using (var pen = new Pen(Ui.Outline)) g.DrawEllipse(pen, circle);
        }
        FocusRing(g, ClientRectangle, Width / 2);
    }
}

sealed class NavButton : Painted
{
    readonly string glyph;
    bool active;
    static readonly Font Font16 = Ui.GlyphFont(16);

    public NavButton(string glyph, string text)
    {
        this.glyph = glyph;
        Text = text;
        AccessibleRole = AccessibleRole.PageTab;
        BackColor = Ui.Window;
        Height = Ui.Scaled(36);
    }

    public bool Active
    {
        get { return active; }
        set { if (active != value) { active = value; Invalidate(); } }
    }

    protected override AccessibleStates States { get { return base.States | (active ? AccessibleStates.Selected : 0); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        if (active || Hover) Ui.Fill(g, box, Ui.Scaled(4), Ui.NavHover);
        if (active) Ui.Fill(g, new Rectangle(0, Ui.Scaled(10), Ui.Scaled(3), Height - Ui.Scaled(20)), Ui.Scaled(1), Ui.Accent);
        Ui.Glyph(g, glyph, Font16, Ui.Text, new Rectangle(Ui.Scaled(12), 0, Ui.Scaled(20), Height));
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Ui.Scaled(44), 0, Width - Ui.Scaled(44), Height), Ui.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        FocusRing(g, box, Ui.Scaled(4));
    }
}
