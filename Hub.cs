using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// The one window: Display, Stay awake, Mouse and General, as in docs/hub-mockup.html.
sealed class Hub : Form
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    const int SetIcon = 0x80;
    const int SmallIcon = 0, BigIcon = 1;
    public const string Repository = "https://github.com/Rushzel/nook";
    const string LatestRelease = "https://api.github.com/repos/Rushzel/nook/releases/latest";
    public static readonly string[] PageNames = { "Display", "Stay awake", "Mouse", "General" };
    static readonly string[] PageGlyphs = { "\uE7F4", Icons.Cup, Icons.Mouse, "\uE713" };
    static readonly int[] PollingChoices = { 125, 250, 500, 1000, 2000, 4000, 8000 };

    static Hub open;

    readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
    readonly Dictionary<string, NavButton> nav = new Dictionary<string, NavButton>();
    readonly List<Action> syncs = new List<Action>();
    readonly Icon smallIcon, bigIcon;
    string shown;

    public static void Open(string page)
    {
        if (open == null)
        {
            open = new Hub();
            open.Show();
        }
        if (page != null) open.ShowPage(page);
        if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal;
        open.Activate();
    }

    // Deferred, because a click on a mode card can rebuild the cards while that click is still running.
    public static void Sync()
    {
        if (open != null && open.IsHandleCreated) open.BeginInvoke((Action)open.SyncAll);
    }

    public Hub()
    {
        Text = "Nook";
        Font = Ui.TextFont;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Ui.Window;
        ForeColor = Ui.Text;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Ui.Scaled(980), Ui.Scaled(700));
        MinimumSize = new Size(Ui.Scaled(640), Ui.Scaled(420));
        KeyPreview = true;
        Ui.DarkTitle(this);
        bigIcon = Icons.ToIcon(Icons.DrawTile(SystemInformation.IconSize.Width));
        smallIcon = Icons.ToIcon(Icons.DrawLogo(SystemInformation.SmallIconSize.Width, Color.White));
        Icon = bigIcon;
        // The title bar is always dark, so it takes the white mark; the taskbar keeps the tile, which shows on either theme.
        // Sent after the form has set its own icons, which would otherwise replace it.
        HandleCreated += (s, e) => BeginInvoke((Action)(() => SendMessage(Handle, SetIcon, (IntPtr)SmallIcon, smallIcon.Handle)));
        FormClosed += (s, e) =>
        {
            open = null;
            Icons.Replace(smallIcon, null);
            Icons.Replace(bigIcon, null);
        };

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Window };
        pages["Display"] = DisplayPage();
        pages["Stay awake"] = AwakePage();
        pages["Mouse"] = MousePage();
        pages["General"] = GeneralPage();
        foreach (var page in pages.Values)
        {
            page.Visible = false;
            body.Controls.Add(page);
        }

        var side = new Panel { Dock = DockStyle.Left, Width = Ui.Scaled(220), BackColor = Ui.Window, Padding = new Padding(Ui.Scaled(8), Ui.Scaled(4), Ui.Scaled(8), 0) };
        for (int i = PageNames.Length - 1; i >= 0; i--)
        {
            string name = PageNames[i];
            var button = new NavButton(PageGlyphs[i], name) { Dock = DockStyle.Top, TabIndex = i };
            button.Click += (s, e) => ShowPage(name);
            nav[name] = button;
            side.Controls.Add(button);
            side.Controls.Add(new Panel { Dock = DockStyle.Top, Height = Ui.Scaled(2), BackColor = Ui.Window });
        }
        Controls.Add(body);
        Controls.Add(side);
        ShowPage("Display");
    }

    public void ShowPage(string name)
    {
        if (!pages.ContainsKey(name)) name = "Display";
        if (name == "Display") Display.LoadModes();
        if (name == "Mouse") Mouse.ReadAll();
        shown = name;
        foreach (var page in pages) page.Value.Visible = page.Key == name;
        foreach (var button in nav) button.Value.Active = button.Key == name;
        SyncAll();
    }

    bool syncing;

    void SyncAll()
    {
        if (IsDisposed) return;
        syncing = true;
        try { foreach (var sync in syncs) sync(); }
        finally { syncing = false; }
        if (shown != null) pages[shown].PerformLayout();
    }

    static Page NewPage(string title)
    {
        var page = new Page();
        page.Controls.Add(new TextBlock(title, Ui.TitleFont, Ui.Text, new Padding(0, 0, 0, Ui.Scaled(18))));
        return page;
    }

    static TextBlock Group(string text)
    {
        return new TextBlock(text, Ui.StrongFont, Ui.Text, new Padding(0, Ui.Scaled(22), 0, Ui.Scaled(8)));
    }

    static TextBlock Note(string text)
    {
        return new TextBlock(text, Ui.SmallFont, Ui.Muted, new Padding(0, Ui.Scaled(18), 0, 0));
    }

    Toggle NewToggle(Action<bool> changed)
    {
        return NewToggle("On", "Off", changed);
    }

    Toggle NewToggle(string onText, string offText, Action<bool> changed)
    {
        var toggle = new Toggle(onText, offText);
        toggle.Toggled += (s, e) => { if (!syncing) changed(toggle.On); };
        return toggle;
    }

    // A drop-down of whole numbers; a value not in the list (hand-edited, or set by other software) is added so it still shows.
    ComboBox Choices(int[] values, Func<int, string> label, Action<int> picked)
    {
        var box = Ui.DropDown(Ui.Scaled(150));
        box.Format += (s, e) => e.Value = label((int)e.ListItem);
        foreach (var value in values) box.Items.Add(value);
        box.SelectionChangeCommitted += (s, e) => { if (box.SelectedItem is int) picked((int)box.SelectedItem); };
        return box;
    }

    static void Choose(ComboBox box, int value)
    {
        if (!box.Items.Contains(value))
        {
            int at = 0;
            while (at < box.Items.Count && (int)box.Items[at] < value) at++;
            box.Items.Insert(at, value);
        }
        if (!value.Equals(box.SelectedItem)) box.SelectedItem = value;
    }

    // Display

    readonly List<Control> modeCards = new List<Control>();
    string shownModes;

    Page DisplayPage()
    {
        var page = NewPage("Display");
        page.Controls.Add(Group("Modes"));
        var add = new FlatButton("Add");
        add.Click += (s, e) => AddMode();
        var addCard = new Card("Add a mode", "Pick a resolution, refresh rate and whether to stretch", add) { Glyph = "\uE710" };
        page.Controls.Add(addCard);
        page.Controls.Add(Note("Each left-click on the display icon goes to the next mode in this list, top to bottom, then back to the first."));
        var skipped = new TextBlock("", Ui.SmallFont, Ui.Warning, new Padding(0, Ui.Scaled(12), 0, 0));
        page.Controls.Add(skipped);
        syncs.Add(() =>
        {
            var active = Display.Active();
            string state = string.Join("\n", Display.Modes.Select(m => Display.ToLine(m) + (m == active ? " *" : "")));
            if (state != shownModes)
            {
                shownModes = state;
                foreach (var card in modeCards) { page.Controls.Remove(card); card.Dispose(); }
                modeCards.Clear();
                for (int i = 0; i < Display.Modes.Count; i++)
                {
                    var card = ModeCard(i, Display.Modes[i] == active);
                    modeCards.Add(card);
                    page.Controls.Add(card);
                    page.Controls.SetChildIndex(card, page.Controls.IndexOf(addCard));
                }
            }
            skipped.Text = Display.SkippedLines.Count == 0 ? "" : "Skipped in modes.txt, fix or remove these lines by hand:\n" + string.Join("\n", Display.SkippedLines);
        });
        return page;
    }

    Card ModeCard(int index, bool active)
    {
        var mode = Display.Modes[index];
        var radio = new Radio { On = active, AccessibleName = "Use " + mode.Name };
        radio.Click += (s, e) => Display.SwitchTo(mode);
        var edit = new GlyphButton("\uE70F", "Edit " + mode.Name);
        edit.Click += (s, e) => EditMode(index);
        var up = new GlyphButton("\uE70E", "Move " + mode.Name + " up") { Enabled = index > 0 };
        up.Click += (s, e) => MoveMode(index, -1);
        var down = new GlyphButton("\uE70D", "Move " + mode.Name + " down") { Enabled = index < Display.Modes.Count - 1 };
        down.Click += (s, e) => MoveMode(index, 1);
        var delete = new GlyphButton("\uE74D", "Delete " + mode.Name);
        delete.Click += (s, e) =>
        {
            var list = new List<Mode>(Display.Modes);
            list.RemoveAt(index);
            Display.SaveModes(list);
        };
        var card = new Card(mode.Name, Display.Describe(mode), edit, up, down, delete) { Leading = radio };
        card.DoubleClick += (s, e) => EditMode(index);
        return card;
    }

    void AddMode()
    {
        var native = Display.DisplaySizes().FirstOrDefault();
        var mode = Display.EditMode(this, new Mode { Name = "", Width = native.Width, Height = native.Height });
        if (mode == null) return;
        var list = new List<Mode>(Display.Modes) { mode };
        Display.SaveModes(list);
    }

    void EditMode(int index)
    {
        var mode = Display.EditMode(this, Display.Modes[index]);
        if (mode == null) return;
        var list = new List<Mode>(Display.Modes);
        list[index] = mode;
        Display.SaveModes(list);
    }

    void MoveMode(int index, int step)
    {
        var list = new List<Mode>(Display.Modes);
        var mode = list[index];
        list.RemoveAt(index);
        list.Insert(index + step, mode);
        Display.SaveModes(list);
    }

    // Stay awake

    Page AwakePage()
    {
        var page = NewPage("Stay awake");
        var on = NewToggle(StayAwake.Set);
        page.Controls.Add(new Card("Keep the PC awake", "Same as clicking the cup", on) { Glyph = Icons.Cup });
        page.Controls.Add(Group("While it's on"));
        var nudge = Choices(StayAwake.NudgeChoices, Seconds, v => Settings.Set("awake.nudge seconds", v));
        page.Controls.Add(new Card("Nudge the mouse every", "Moves it 1 pixel and back so apps see activity", nudge));
        var cover = NewToggle(v => Settings.Set("awake.black out", v));
        page.Controls.Add(new Card("Black out the screens", "Covers every screen and hides the cursor, so an OLED screen doesn't burn in", cover));
        var after = Choices(StayAwake.CoverChoices, m => Seconds(m * 60), v => Settings.Set("awake.black out minutes", v));
        page.Controls.Add(new Card("Black out after", "With no real keyboard or mouse input from you", after));
        var startOn = NewToggle(v => Settings.Set("awake.start on", v));
        page.Controls.Add(new Card("Start on", "Turn the cup on whenever Nook starts", startOn));
        syncs.Add(() =>
        {
            on.On = StayAwake.On;
            Choose(nudge, StayAwake.NudgeSeconds);
            cover.On = StayAwake.CoverOn;
            Choose(after, StayAwake.CoverMinutes);
            startOn.On = StayAwake.StartOn;
        });
        return page;
    }

    static string Seconds(int seconds)
    {
        return Wlmouse.SleepLabel(seconds);
    }

    // Mouse

    Page MousePage()
    {
        var page = NewPage("Mouse");
        var hero = new MouseHero();
        page.Controls.Add(hero);
        var error = new TextBlock("", Ui.SmallFont, Ui.Warning, new Padding(0, Ui.Scaled(8), 0, 0));
        page.Controls.Add(error);

        var stages = new StageCard();
        stages.Edited += (s, e) => EditStage(stages.Status, stages.EditIndex);
        stages.Picked += (s, e) =>
        {
            int index = stages.PickedIndex;
            Mouse.Send("active", c => c.SetActiveStage(index), st => st.ActiveStage = index);
        };
        var dpiGroup = Group("DPI");

        var polling = new Segmented(PollingChoices.Select(r => r.ToString()).ToArray());
        polling.Picked += (s, e) =>
        {
            int hz = PollingChoices[polling.Selected];
            Mouse.Send("polling", c => c.SetPolling(hz), st => st.PollingHz = hz);
        };
        var pollingCard = new Card("Polling rate", "How often the mouse reports. Higher uses more battery", polling);
        var liftOff = new Segmented(Wlmouse.LiftOffNames);
        liftOff.Picked += (s, e) =>
        {
            string name = Wlmouse.LiftOffNames[liftOff.Selected];
            Mouse.Send("lift-off", c => c.SetLiftOff(name), st => st.LiftOff = name);
        };
        var liftOffCard = new Card("Lift-off distance", "How high you can lift it before tracking stops", liftOff);
        var debounce = new Slider(0, Wlmouse.DebounceMax, v => v + " ms");
        debounce.Committed += (s, e) =>
        {
            int ms = debounce.Value;
            Mouse.Send("debounce", c => c.SetDebounce(ms), st => st.Debounce = ms);
        };
        var debounceCard = new Card("Click debounce", "Ignores a second click this soon after the first", debounce);
        var motion = FlagToggle(Wlmouse.MotionSync, (st, v) => st.MotionSync = v);
        var motionCard = new Card("Motion Sync", "Lines sensor reads up with polling for smoother tracking, adds a little delay", motion);
        var highSpeed = FlagToggle(Wlmouse.HighSpeed, (st, v) => st.HighSpeed = v);
        var highSpeedCard = new Card("High-speed mode", "Faster sensor, uses more battery", highSpeed);
        var turbo = FlagToggle(Wlmouse.Turbo, (st, v) => st.Turbo = v);
        var turboCard = new Card("Turbo mode", "Locks the sensor at 20,000 frames a second. Needs high-speed mode on", turbo);
        var performance = Group("Performance");

        var angle = new Slider(-Wlmouse.AngleLimit, Wlmouse.AngleLimit, v => v + "°");
        angle.Committed += (s, e) =>
        {
            int degrees = angle.Value;
            Mouse.Send("angle", c => c.SetAngle(degrees), st => st.Angle = degrees);
        };
        var angleCard = new Card("Sensor angle", "Rotates tracking if you hold the mouse at a slant", angle);
        var snapping = FlagToggle(Wlmouse.AngleSnapping, (st, v) => st.AngleSnapping = v);
        var snappingCard = new Card("Angle snapping", "Straightens near-straight lines", snapping);
        var ripple = FlagToggle(Wlmouse.Ripple, (st, v) => st.Ripple = v);
        var rippleCard = new Card("Ripple control", "Smooths jitter at very high DPI", ripple);
        var sensor = Group("Sensor");

        var sleep = Choices(Wlmouse.SleepChoices.Concat(new[] { Wlmouse.SleepNever }).ToArray(),
            v => v == Wlmouse.SleepNever ? "Never" : Wlmouse.SleepLabel(v),
            v => Mouse.Send("sleep", c => c.SetSleep(v), st => st.Sleep = v == Wlmouse.SleepNever ? 0 : v));
        var sleepCard = new Card("Sleep after", "The mouse sleeps when left alone this long", sleep);
        var combos = FlagToggle(Wlmouse.ButtonCombos, (st, v) => st.ButtonCombos = v);
        var combosCard = new Card("Button combinations", "The mouse's own shortcuts, such as holding two buttons to switch profile", combos);
        var power = Group("Power and buttons");

        var note = Note("Changes go to the mouse straight away and are read back to check the mouse kept them. They're stored in the mouse, " +
            "so they still apply on another PC. The battery is read all the time in the background. While the mouse sleeps, the last level stays shown " +
            "at full brightness. If you change a setting while it's asleep, Nook sends it again when the mouse wakes.");

        var groups = new[]
        {
            new { Header = dpiGroup, Cards = new Control[] { stages } },
            new { Header = performance, Cards = new Control[] { pollingCard, liftOffCard, debounceCard, motionCard, highSpeedCard, turboCard } },
            new { Header = sensor, Cards = new Control[] { angleCard, snappingCard, rippleCard } },
            new { Header = power, Cards = new Control[] { sleepCard, combosCard } },
        };
        foreach (var group in groups)
        {
            page.Controls.Add(group.Header);
            foreach (var card in group.Cards) page.Controls.Add(card);
        }
        page.Controls.Add(note);

        syncs.Add(() =>
        {
            var status = Mouse.Status;
            var state = Mouse.State;
            hero.Show(status, state, Mouse.Pending);
            error.Text = Mouse.Error ?? "";
            bool known = status != null;
            stages.Visible = known;
            note.Visible = known;
            if (known)
            {
                stages.Status = status;
                stages.Invalidate();
                polling.Off.Clear();
                foreach (int i in Enumerable.Range(0, PollingChoices.Length))
                    if (!status.PollingRates.Contains(PollingChoices[i])) polling.Off.Add(i);
                polling.Selected = Array.IndexOf(PollingChoices, status.PollingHz);
                liftOff.Selected = Array.IndexOf(Wlmouse.LiftOffNames, status.LiftOff);
                debounce.Value = Math.Max(0, status.Debounce);
                if (status.Angle.HasValue) angle.Value = status.Angle.Value;
                if (status.Sleep >= 0) Choose(sleep, status.Sleep == 0 ? Wlmouse.SleepNever : status.Sleep);
                SetFlag(motion, status.MotionSync);
                SetFlag(highSpeed, status.HighSpeed);
                SetFlag(turbo, status.Turbo);
                SetFlag(snapping, status.AngleSnapping);
                SetFlag(ripple, status.Ripple);
                SetFlag(combos, status.ButtonCombos);
                turbo.Enabled = status.HighSpeed == true;
            }
            // Controls this model doesn't have are left out rather than shown greyed.
            pollingCard.Visible = known && status.PollingHz > 0;
            liftOffCard.Visible = known && status.LiftOff != null;
            debounceCard.Visible = known && status.Debounce >= 0;
            motionCard.Visible = known && status.MotionSync != null;
            highSpeedCard.Visible = known && status.HighSpeed != null;
            turboCard.Visible = known && status.Turbo != null;
            angleCard.Visible = known && status.Angle != null;
            snappingCard.Visible = known && status.AngleSnapping != null;
            rippleCard.Visible = known && status.Ripple != null;
            sleepCard.Visible = known && status.Sleep >= 0;
            combosCard.Visible = known && status.ButtonCombos != null;
            foreach (var group in groups) group.Header.Visible = group.Cards.Any(c => c.Visible);
        });
        return page;
    }

    Toggle FlagToggle(Wlmouse.Flag flag, Action<MouseStatus, bool> apply)
    {
        return NewToggle(on => Mouse.Send(flag.Label, c => c.SetFlag(flag, on), st => apply(st, on)));
    }

    static void SetFlag(Toggle toggle, bool? on)
    {
        if (on.HasValue) toggle.On = on.Value;
    }

    void EditStage(MouseStatus status, int index)
    {
        if (status == null) return;
        bool adding = index >= status.Stages.Count;
        if (adding && status.Stages.Count >= Wlmouse.StageMax) return;
        int start = status.Stages.Count == 0 ? 800 : status.Stages[Math.Min(index, status.Stages.Count - 1)][0];
        int dpi = StageDialog.Ask(this, index + 1, start, !adding && status.Stages.Count > 1);
        if (dpi < 0) return;
        var table = Wlmouse.WithStage(status.Stages, index, dpi);
        Mouse.Send("stages", c => c.SetStages(table), st =>
        {
            st.Stages = table.Select(t => (int[])t.Clone()).ToList();
            st.ActiveStage = Math.Min(st.ActiveStage, table.Count - 1);
        });
    }

    // General

    Page GeneralPage()
    {
        var page = NewPage("General");
        var start = NewToggle(Nook.SetStartWithWindows);
        page.Controls.Add(new Card("Start with Windows", null, start) { Glyph = Icons.Power });
        page.Controls.Add(Group("Taskbar icons"));
        var display = NewToggle("Shown", "Hidden", v => { Settings.Set("tray.display", v); Nook.ShowTrays(); });
        page.Controls.Add(new Card("Display mode", null, display) { Glyph = Display.NativeGlyph });
        var cup = NewToggle("Shown", "Hidden", v => { Settings.Set("tray.cup", v); Nook.ShowTrays(); });
        page.Controls.Add(new Card("Stay awake cup", null, cup) { Glyph = Icons.Cup });
        var battery = NewToggle("Shown", "Hidden", v => { Settings.Set("tray.battery", v); Nook.ShowTrays(); });
        var batteryCard = new Card("Mouse battery", null, battery) { GlyphFont = Ui.LevelFont };
        page.Controls.Add(batteryCard);
        page.Controls.Add(Note("With every icon hidden, start Nook again to open this window."));
        page.Controls.Add(Group("About"));
        var github = new FlatButton("GitHub");
        github.Click += (s, e) => Process.Start(Repository);
        var update = new FlatButton("Check for updates");
        var about = new Card("Nook " + Nook.Version,
            "Free and open source under AGPL-3.0. Mouse settings come from OpenMouse, battery reading from HaloBattery.", github, update);
        update.Click += (s, e) => CheckForUpdates(about, update);
        page.Controls.Add(about);
        syncs.Add(() =>
        {
            start.On = Nook.StartsWithWindows();
            display.On = Nook.TrayShown("display");
            cup.On = Nook.TrayShown("cup");
            battery.On = Nook.TrayShown("battery");
            var status = Mouse.Status;
            string level = status == null || status.Battery < 0 ? "?" : status.Battery.ToString();
            if (batteryCard.Glyph != level) { batteryCard.Glyph = level; batteryCard.Invalidate(); }
        });
        return page;
    }

    void CheckForUpdates(Card about, FlatButton button)
    {
        button.Enabled = false;
        about.Subtitle = "Checking GitHub for a newer version...";
        about.Invalidate();
        new Thread(() =>
        {
            string answer;
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var web = new WebClient())
                {
                    web.Headers[HttpRequestHeader.UserAgent] = "Nook";
                    var tag = Regex.Match(web.DownloadString(LatestRelease), "\"tag_name\"\\s*:\\s*\"v?([^\"]+)\"").Groups[1].Value;
                    answer = tag.Length == 0 ? "GitHub has no release yet."
                        : Newer(tag, Nook.Version) ? "Nook " + tag + " is out. Choose GitHub to get it."
                        : "You have the latest version.";
                }
            }
            catch (WebException e) { answer = "Could not reach GitHub: " + e.Message; }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    about.Subtitle = answer;
                    button.Enabled = true;
                    PerformLayout();
                    pages[shown].PerformLayout();
                    about.Invalidate();
                }));
            }
            catch (InvalidOperationException) { }
        }) { IsBackground = true }.Start();
    }

    public static bool Newer(string tag, string current)
    {
        Version a, b;
        return Version.TryParse(tag, out a) && Version.TryParse(current, out b) && a > b;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        base.OnKeyDown(e);
    }
}

// The top of the Mouse page: which mouse, how it's connected, and the battery.
sealed class MouseHero : Painted
{
    string title = "", detail = "", level = "", charging = "";
    int percent = -1;
    static readonly Font BigGlyph = Ui.GlyphFont(40);
    static readonly Font LevelFont = new Font("Segoe UI Semibold", Ui.Scaled(28), FontStyle.Regular, GraphicsUnit.Pixel);

    public MouseHero()
    {
        BackColor = Ui.Card;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.StaticText;
        Margin = new Padding(0, 0, 0, Ui.Scaled(3));
    }

    public void Show(MouseStatus status, MouseState state, bool pending)
    {
        if (status == null)
        {
            title = state == MouseState.NoReceiver ? "No WLmouse found" : state == MouseState.Asleep ? "WLmouse receiver found" : "Looking for the mouse";
            detail = state == MouseState.NoReceiver ? "Plug in its receiver or cable. Other mice are not supported."
                : state == MouseState.Asleep ? "The mouse didn't answer. Move it to wake it up." : "";
        }
        else
        {
            title = status.Name;
            string link = status.Wireless ? "Connected through the receiver" : "Connected by cable";
            if (state == MouseState.Asleep) link = pending ? "Asleep, changes go across when it wakes" : "Asleep, showing the last reading";
            if (state == MouseState.NoReceiver) link = "Not connected, showing the last reading";
            detail = string.Format("{0} · Profile {1} · Firmware {2}", link, status.Profile, status.Firmware);
        }
        percent = status == null ? -1 : status.Battery;
        level = percent < 0 ? "" : percent + "%";
        charging = percent < 0 ? "" : status.Charging ? "Charging" : "Not charging";
        AccessibleName = title;
        AccessibleDescription = detail + (level.Length > 0 ? ", battery " + level + ", " + charging.ToLower() : "");
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposed)
    {
        return new Size(proposed.Width, Ui.Scaled(92));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Pane);
        Ui.Fill(g, new Rectangle(0, 0, Width - 1, Height - 1), Ui.Scaled(6), Ui.Card);
        int pad = Ui.Scaled(20);
        Ui.Glyph(g, Icons.Mouse, BigGlyph, Ui.Text, new Rectangle(pad, 0, Ui.Scaled(44), Height));
        int left = pad + Ui.Scaled(44) + pad, right = Width - pad - Ui.Scaled(150);
        int titleHeight = Ui.Measure(title, Ui.HeroFont, right - left).Height;
        int detailHeight = detail.Length == 0 ? 0 : Ui.Measure(detail, Ui.SmallFont, right - left).Height + Ui.Scaled(3);
        int top = (Height - titleHeight - detailHeight) / 2;
        Ui.Write(g, title, Ui.HeroFont, Ui.Text, new Rectangle(left, top, right - left, titleHeight));
        if (detail.Length > 0) Ui.Write(g, detail, Ui.SmallFont, Ui.Muted, new Rectangle(left, top + titleHeight + Ui.Scaled(3), right - left, detailHeight));
        if (percent < 0) return;
        int barWidth = Ui.Scaled(140), x = Width - pad - barWidth, y = Ui.Scaled(16);
        TextRenderer.DrawText(g, level, LevelFont, new Rectangle(x - Ui.Scaled(40), y, barWidth + Ui.Scaled(40), Ui.Scaled(36)), Ui.Text,
            TextFormatFlags.Right | TextFormatFlags.NoPadding);
        var bar = new Rectangle(x, y + Ui.Scaled(40), barWidth, Ui.Scaled(6));
        Ui.Fill(g, bar, bar.Height / 2, Color.FromArgb(0x3a, 0x3a, 0x3a));
        if (percent > 0) Ui.Fill(g, new Rectangle(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * percent / 100), bar.Height), bar.Height / 2, Ui.Text);
        TextRenderer.DrawText(g, charging, Ui.SmallFont, new Rectangle(x - Ui.Scaled(40), bar.Bottom + Ui.Scaled(4), barWidth + Ui.Scaled(40), Ui.Scaled(18)), Ui.Muted,
            TextFormatFlags.Right | TextFormatFlags.NoPadding);
    }
}

// The DPI stage tiles: click makes a stage active, double-click or Enter changes its number, the last tile adds one.
sealed class StageCard : Painted
{
    public MouseStatus Status;
    public int EditIndex, PickedIndex;
    public event EventHandler Edited, Picked;
    int focus;
    const string Help = "Up to 6 stages, 50 to 30,000 in steps of 50. Click a stage to make it active, double-click to change its number. " +
        "The DPI button on the mouse cycles through them.";

    public StageCard()
    {
        BackColor = Ui.Card;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "DPI stages";
        Margin = new Padding(0, 0, 0, Ui.Scaled(3));
    }

    int Count { get { return Status == null ? 0 : Status.Stages.Count; } }
    bool CanAdd { get { return Count < Wlmouse.StageMax; } }
    int TileCount { get { return Count + (CanAdd ? 1 : 0); } }

    static string Value(int[] stage)
    {
        return stage[0] == stage[1] ? stage[0].ToString("N0") : stage[0].ToString("N0") + " × " + stage[1].ToString("N0");
    }

    string Label(int i)
    {
        return "Stage " + (i + 1) + (i == Status.ActiveStage ? " · active" : "");
    }

    List<Rectangle> Tiles(int width)
    {
        var boxes = new List<Rectangle>();
        int pad = Ui.Scaled(16), gap = Ui.Scaled(8), x = pad, y = Ui.Scaled(14), h = Ui.Scaled(52);
        for (int i = 0; i < TileCount; i++)
        {
            int w = i == Count ? Ui.Scaled(52) : Math.Max(Ui.Scaled(96), Math.Max(
                TextRenderer.MeasureText(Value(Status.Stages[i]), Ui.NumberFont).Width, TextRenderer.MeasureText(Label(i), Ui.TinyFont).Width) + Ui.Scaled(24));
            if (x + w > width - pad && x > pad) { x = pad; y += h + gap; }
            boxes.Add(new Rectangle(x, y, w, h));
            x += w + gap;
        }
        return boxes;
    }

    public override Size GetPreferredSize(Size proposed)
    {
        var boxes = Tiles(proposed.Width);
        int bottom = boxes.Count == 0 ? Ui.Scaled(14) : boxes.Max(b => b.Bottom);
        return new Size(proposed.Width, bottom + Ui.Scaled(10) + Ui.Measure(Help, Ui.SmallFont, proposed.Width - Ui.Scaled(32)).Height + Ui.Scaled(14));
    }

    int HitTest(Point point)
    {
        var boxes = Tiles(Width);
        return boxes.FindIndex(b => b.Contains(point));
    }

    void Activate(int i, bool edit)
    {
        if (i < 0 || i >= TileCount) return;
        focus = i;
        Invalidate();
        if (edit || i == Count)
        {
            EditIndex = i;
            if (Edited != null) Edited(this, EventArgs.Empty);
        }
        else if (i != Status.ActiveStage)
        {
            PickedIndex = i;
            if (Picked != null) Picked(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Activate(HitTest(e.Location), false);
        base.OnMouseClick(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        int i = HitTest(e.Location);
        if (i >= 0 && i < Count) Activate(i, true);
        base.OnMouseDoubleClick(e);
    }

    protected override void OnMouseMove(MouseEventArgs e) { Invalidate(); base.OnMouseMove(e); }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Left || key == Keys.Right || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Status == null) return;
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
        {
            focus = Math.Max(0, Math.Min(TileCount - 1, focus + (e.KeyCode == Keys.Left ? -1 : 1)));
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            Invalidate();
        }
        else if (e.KeyCode == Keys.Space) Activate(focus, false);
        else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.F2) Activate(focus, true);
        e.Handled = true;
    }

    protected override string AccessibleText
    {
        get
        {
            if (Status == null || focus >= TileCount) return "";
            return focus == Count ? "Add a stage" : Label(focus) + ", " + Value(Status.Stages[focus]) + " DPI";
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Pane);
        Ui.Fill(g, new Rectangle(0, 0, Width - 1, Height - 1), Ui.Scaled(6), Ui.Card);
        if (Status == null) return;
        var boxes = Tiles(Width);
        var mouse = PointToClient(MousePosition);
        int r = Ui.Scaled(6);
        for (int i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            bool on = i < Count && i == Status.ActiveStage;
            Ui.Fill(g, box, r, Hover && box.Contains(mouse) ? Ui.CardHover : Ui.Field);
            if (on) Ui.Stroke(g, Rectangle.Inflate(box, -1, -1), r, Ui.Accent, 2);
            else if (i == Count)
                using (var pen = new Pen(Ui.Outline) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
                using (var path = Ui.Rounded(box, r))
                    g.DrawPath(pen, path);
            else Ui.Stroke(g, box, r, Ui.FieldBorder, 1);
            if (i == Count)
                Ui.Glyph(g, "\uE710", Ui.GlyphFont(14), Ui.Muted, box);
            else
            {
                TextRenderer.DrawText(g, Label(i), Ui.TinyFont, new Rectangle(box.X + Ui.Scaled(12), box.Y + Ui.Scaled(7), box.Width, Ui.Scaled(16)), Ui.Muted, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Value(Status.Stages[i]), Ui.NumberFont, new Rectangle(box.X + Ui.Scaled(12), box.Y + Ui.Scaled(24), box.Width, Ui.Scaled(22)), Ui.Text, TextFormatFlags.NoPadding);
            }
            if (i == focus) FocusRing(g, Rectangle.Inflate(box, 2, 2), r + 2);
        }
        int top = boxes.Max(b => b.Bottom) + Ui.Scaled(10);
        Ui.Write(g, Help, Ui.SmallFont, Ui.Muted, new Rectangle(Ui.Scaled(16), top, Width - Ui.Scaled(32), Height - top));
    }
}

// Asks for one stage's DPI; returns the number, 0 to remove the stage, or -1 when cancelled.
static class StageDialog
{
    public static int Ask(IWin32Window owner, int stage, int start, bool canRemove)
    {
        using (var form = new Form
        {
            Text = "DPI stage " + stage,
            Font = Ui.TextFont,
            AutoScaleMode = AutoScaleMode.None,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowIcon = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(Ui.Scaled(12)),
            StartPosition = FormStartPosition.CenterParent,
        })
        {
            var box = new TextBox { Text = start.ToString(), Width = Ui.Scaled(140), AccessibleName = "DPI" };
            var hint = new Label { Text = "50 to 30,000, in steps of 50.", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(Ui.Scaled(3), Ui.Scaled(8), Ui.Scaled(3), Ui.Scaled(3)) };
            var ok = Ui.DialogButton("OK");
            var cancel = Ui.DialogButton("Cancel");
            var remove = Ui.DialogButton("Remove stage");
            cancel.DialogResult = DialogResult.Cancel;
            remove.Visible = canRemove;
            int result = -1;
            ok.Click += (s, e) =>
            {
                int dpi;
                if (!int.TryParse(box.Text.Replace(",", "").Trim(), out dpi) || !Wlmouse.ValidDpi(dpi))
                {
                    hint.ForeColor = Ui.Warning;
                    box.Focus();
                    return;
                }
                result = dpi;
                form.DialogResult = DialogResult.OK;
            };
            remove.Click += (s, e) => { result = 0; form.DialogResult = DialogResult.OK; };
            form.AcceptButton = ok;
            form.CancelButton = cancel;
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
            grid.Controls.Add(new Label { Text = "DPI", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(Ui.Scaled(3), Ui.Scaled(6), Ui.Scaled(12), Ui.Scaled(6)) }, 0, 0);
            grid.Controls.Add(box, 1, 0);
            grid.Controls.Add(hint, 1, 1);
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, Ui.Scaled(12), 0, 0) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            buttons.Controls.Add(remove);
            grid.Controls.Add(buttons, 0, 2);
            grid.SetColumnSpan(buttons, 2);
            form.Controls.Add(grid);
            Ui.DarkDialog(form);
            return form.ShowDialog(owner) == DialogResult.OK ? result : -1;
        }
    }
}
