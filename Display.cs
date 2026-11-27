using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Display modes, carried over from Resolution Switch.
sealed class Mode
{
    public string Name;
    public int Width, Height, Hz;
    public bool Stretch;
    public string Icon;
}

sealed class IconChoice
{
    public readonly string Key, Glyph, Label;

    public IconChoice(string key, string glyph, string label)
    {
        Key = key;
        Glyph = glyph;
        Label = label;
    }
}

static class Display
{
    const int EnumCurrentSettings = -1;
    const int FieldWidth = 0x80000;
    const int FieldHeight = 0x100000;
    const int FieldFrequency = 0x400000;
    const int FieldFixedOutput = 0x20000000;
    const int FixedOutputStretch = 1;
    const int SaveToRegistry = 1;
    const int TestOnly = 2;
    const int TooltipLimit = 63;
    public const string NativeGlyph = "";
    public const string StretchGlyph = "";
    public const string UnknownGlyph = "";

    static readonly string ModesFile = Path.Combine(Settings.Folder, "modes.txt");
    static readonly string OldModesFile = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Resolution Switch\modes.txt");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode devMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ChangeDisplaySettingsExW(string device, ref DevMode devMode, IntPtr window, int flags, IntPtr param);

    public static readonly IconChoice[] IconChoices =
    {
        new IconChoice("corners", NativeGlyph, "Screen corners"),
        new IconChoice("sides", StretchGlyph, "Stretched sides"),
        new IconChoice("monitor", "", "Monitor"),
        new IconChoice("laptop", "", "Laptop"),
        new IconChoice("fullscreen", "", "Full screen"),
        new IconChoice("game", "", "Game controller"),
        new IconChoice("video", "", "Video camera"),
        new IconChoice("windows", "", "Windows"),
    };

    public static List<Mode> Modes = new List<Mode>();
    public static List<string> SkippedLines = new List<string>();
    public static NotifyIcon Tray;
    static string lastApplied;
    static string lastWarning = "";
    static Dictionary<string, Icon> trayIcons = new Dictionary<string, Icon>();

    public static Mode ParseMode(string line)
    {
        var parts = line.Split('|').Select(p => p.Trim()).ToArray();
        if (parts.Length < 2 || parts.Length > 5 || parts[0].Length == 0) return null;
        var size = parts[1].Split('x', 'X', '×');
        int width, height;
        if (size.Length != 2 || !int.TryParse(size[0], out width) || !int.TryParse(size[1], out height)) return null;
        if (width <= 0 || height <= 0) return null;
        var mode = new Mode { Name = parts[0], Width = width, Height = height };
        return parts.Skip(2).All(option => ReadOption(mode, option)) ? mode : null;
    }

    static bool ReadOption(Mode mode, string option)
    {
        if (option.Equals("stretch", StringComparison.OrdinalIgnoreCase) && !mode.Stretch)
        {
            mode.Stretch = true;
            return true;
        }
        if (option.StartsWith("icon ", StringComparison.OrdinalIgnoreCase))
        {
            string key = option.Substring(5).Trim().ToLowerInvariant();
            if (mode.Icon != null || !IconChoices.Any(c => c.Key == key)) return false;
            mode.Icon = key;
            return true;
        }
        int hz;
        if (mode.Hz != 0 || !option.EndsWith("hz", StringComparison.OrdinalIgnoreCase)) return false;
        if (!int.TryParse(option.Substring(0, option.Length - 2), out hz) || hz <= 0) return false;
        mode.Hz = hz;
        return true;
    }

    public static List<Mode> ParseModes(string[] lines, List<string> skipped)
    {
        var parsed = new List<Mode>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            var mode = ParseMode(lines[i]);
            if (mode != null) parsed.Add(mode);
            else skipped.Add(string.Format("line {0}: {1}", i + 1, lines[i].Trim()));
        }
        return parsed;
    }

    public static string ToLine(Mode mode)
    {
        return string.Format("{0} | {1}x{2}{3}{4}{5}", mode.Name, mode.Width, mode.Height,
            mode.Hz > 0 ? " | " + mode.Hz + " Hz" : "", mode.Stretch ? " | stretch" : "", mode.Icon != null ? " | icon " + mode.Icon : "");
    }

    public static string AutomaticIcon(bool stretch)
    {
        return stretch ? "sides" : "corners";
    }

    public static string GlyphFor(Mode mode)
    {
        string key = mode.Icon ?? AutomaticIcon(mode.Stretch);
        return IconChoices.First(c => c.Key == key).Glyph;
    }

    public static List<Mode> DefaultModes(IList<Size> sizes)
    {
        var defaults = new List<Mode>();
        if (sizes.Count == 0) return defaults;
        var native = sizes.OrderByDescending(s => s.Width * s.Height).ThenByDescending(s => s.Width).First();
        defaults.Add(new Mode { Name = "Native", Width = native.Width, Height = native.Height });
        var fourByThree = new Size(native.Height * 4 / 3, native.Height);
        if (fourByThree != native && sizes.Contains(fourByThree))
            defaults.Add(new Mode { Name = "4:3 stretched", Width = fourByThree.Width, Height = fourByThree.Height, Stretch = true });
        return defaults;
    }

    public static int TargetHz(int wanted, IList<int> listed)
    {
        if (wanted == 0) return listed.DefaultIfEmpty(0).Max();
        return listed.Contains(wanted) ? wanted : 0;
    }

    static DevMode NewDevMode()
    {
        var devMode = new DevMode();
        devMode.dmSize = (short)Marshal.SizeOf(typeof(DevMode));
        return devMode;
    }

    static DevMode Current()
    {
        var devMode = NewDevMode();
        EnumDisplaySettingsW(null, EnumCurrentSettings, ref devMode);
        return devMode;
    }

    static IEnumerable<DevMode> DisplayModes()
    {
        var devMode = NewDevMode();
        for (int i = 0; EnumDisplaySettingsW(null, i, ref devMode); i++)
            if (devMode.dmBitsPerPel == 32) yield return devMode;
    }

    public static List<Size> DisplaySizes()
    {
        return DisplayModes()
            .Select(d => new Size(d.dmPelsWidth, d.dmPelsHeight))
            .Distinct()
            .OrderByDescending(s => s.Width * s.Height)
            .ThenByDescending(s => s.Width)
            .ToList();
    }

    public static List<int> RatesFor(Size size)
    {
        return DisplayModes()
            .Where(d => d.dmPelsWidth == size.Width && d.dmPelsHeight == size.Height)
            .Select(d => d.dmDisplayFrequency)
            .Distinct()
            .OrderByDescending(hz => hz)
            .ToList();
    }

    public static int RateFor(Mode mode)
    {
        return TargetHz(mode.Hz, RatesFor(new Size(mode.Width, mode.Height)));
    }

    static int Apply(Mode mode, int flags)
    {
        int hz = RateFor(mode);
        if (hz == 0) return -2;
        var devMode = Current();
        devMode.dmPelsWidth = mode.Width;
        devMode.dmPelsHeight = mode.Height;
        devMode.dmDisplayFrequency = hz;
        devMode.dmFields = FieldWidth | FieldHeight | FieldFrequency;
        if (mode.Stretch)
        {
            devMode.dmDisplayFixedOutput = FixedOutputStretch;
            devMode.dmFields |= FieldFixedOutput;
        }
        return ChangeDisplaySettingsExW(null, ref devMode, IntPtr.Zero, flags, IntPtr.Zero);
    }

    static void Balloon(string text)
    {
        if (Tray != null) Tray.ShowBalloonTip(5000, "Nook", text, ToolTipIcon.Warning);
    }

    static void Warn(string warning)
    {
        if (warning.Length > 0 && warning != lastWarning) Balloon(warning);
        lastWarning = warning;
    }

    // Resolution Switch's modes come across on first start; its own file is never touched.
    public static void LoadModes()
    {
        try
        {
            if (!File.Exists(ModesFile))
            {
                if (File.Exists(OldModesFile))
                {
                    Directory.CreateDirectory(Settings.Folder);
                    File.Copy(OldModesFile, ModesFile);
                }
                else WriteModes(DefaultModes(DisplaySizes()));
            }
            var skipped = new List<string>();
            Modes = ParseModes(File.ReadAllLines(ModesFile), skipped);
            SkippedLines = skipped;
            Warn(skipped.Count == 0 ? "" : "Skipped in modes.txt:\n" + string.Join("\n", skipped));
        }
        catch (IOException e)
        {
            Warn("Could not read modes.txt: " + e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            Warn("Could not read modes.txt: " + e.Message);
        }
    }

    static void WriteModes(IEnumerable<Mode> list)
    {
        Directory.CreateDirectory(Settings.Folder);
        File.WriteAllLines(ModesFile, list.Select(ToLine));
    }

    public static void SaveModes(List<Mode> list)
    {
        try
        {
            WriteModes(list);
            Modes = new List<Mode>(list);
            SkippedLines = new List<string>();
            lastWarning = "";
            ShowState();
        }
        catch (IOException e)
        {
            Balloon("Could not save modes.txt: " + e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            Balloon("Could not save modes.txt: " + e.Message);
        }
    }

    public static Mode Active()
    {
        var current = Current();
        var matches = Modes.Where(m => m.Width == current.dmPelsWidth && m.Height == current.dmPelsHeight).ToList();
        return matches.FirstOrDefault(m => m.Name == lastApplied) ?? matches.FirstOrDefault();
    }

    public static void SwitchTo(Mode mode)
    {
        lastApplied = mode.Name;
        int result = Apply(mode, SaveToRegistry);
        if (result != 0) Balloon(string.Format("Windows refused {0} (code {1}).", mode.Name, result));
        ShowState();
    }

    public static void Next()
    {
        LoadModes();
        if (Modes.Count == 0) Balloon("No modes yet. Right-click and choose Open Nook to add one.");
        else SwitchTo(Modes[(Modes.IndexOf(Active()) + 1) % Modes.Count]);
    }

    public static void KeepModeRate()
    {
        var active = Active();
        if (active == null) return;
        int hz = RateFor(active);
        if (hz > 0 && Current().dmDisplayFrequency != hz) Apply(active, SaveToRegistry);
    }

    public static void DrawIcons(Color colour)
    {
        foreach (var glyph in IconChoices.Select(c => c.Glyph).Concat(new[] { UnknownGlyph }))
        {
            Icon old;
            trayIcons.TryGetValue(glyph, out old);
            trayIcons[glyph] = Icons.Replace(old, Icons.ToIcon(Icons.DrawGlyph(glyph, SystemInformation.SmallIconSize.Width, colour)));
        }
    }

    public static void ShowState()
    {
        var current = Current();
        var active = Active();
        Tray.Icon = trayIcons[active == null ? UnknownGlyph : GlyphFor(active)];
        string detail = string.Format("\n{0} × {1} · {2} Hz", current.dmPelsWidth, current.dmPelsHeight, current.dmDisplayFrequency);
        string name = active != null ? active.Name : "Other resolution";
        Tray.Text = name.Substring(0, Math.Min(name.Length, TooltipLimit - detail.Length)) + detail;
        Nook.Changed();
    }

    public static string Describe(Mode mode)
    {
        int hz = RateFor(mode);
        return string.Format("{0} × {1} · {2}{3}", mode.Width, mode.Height,
            hz > 0 ? hz + " Hz" : "not available on this display", mode.Stretch ? " · stretched to fill" : "");
    }

    public static int Check()
    {
        LoadModes();
        if (lastWarning.Length > 0) Console.WriteLine(lastWarning);
        bool allApply = true;
        foreach (var mode in Modes)
        {
            int result = Apply(mode, TestOnly);
            Console.WriteLine("{0}: {1}", ToLine(mode), result == 0 ? "ok" : "refused, code " + result);
            allApply &= result == 0;
        }
        return allApply ? 0 : 1;
    }

    static void FillRates(ComboBox rate, Size size, int wanted)
    {
        var listed = RatesFor(size);
        rate.Tag = listed.DefaultIfEmpty(0).Max();
        rate.Items.Clear();
        rate.Items.Add(0);
        foreach (var hz in listed) rate.Items.Add(hz);
        rate.SelectedItem = listed.Contains(wanted) ? wanted : 0;
    }

    static Label TextLabel(string text)
    {
        return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(Ui.Scaled(3), Ui.Scaled(6), Ui.Scaled(12), Ui.Scaled(6)) };
    }

    static Label HintLabel(string text, int width)
    {
        return new Label { Text = text, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = Ui.Muted, Margin = new Padding(Ui.Scaled(3), Ui.Scaled(8), Ui.Scaled(3), Ui.Scaled(3)) };
    }

    static Form ModeDialog(Mode start)
    {
        var sizes = DisplaySizes();
        var startSize = new Size(start.Width, start.Height);
        if (!sizes.Contains(startSize)) sizes.Insert(0, startSize);

        var form = new Form
        {
            Text = start.Name.Length == 0 ? "Add mode" : "Edit mode",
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
        };

        var name = new TextBox { Text = start.Name, Width = Ui.Scaled(220) };
        var resolution = Ui.DropDown(Ui.Scaled(220));
        resolution.Format += (s, e) => e.Value = string.Format("{0} × {1}", ((Size)e.ListItem).Width, ((Size)e.ListItem).Height);
        foreach (var size in sizes) resolution.Items.Add(size);
        var rate = Ui.DropDown(Ui.Scaled(220));
        rate.Format += (s, e) =>
        {
            int hz = (int)e.ListItem, highest = (int)rate.Tag;
            e.Value = hz > 0 ? hz + " Hz" : highest > 0 ? "Highest (" + highest + " Hz)" : "Highest";
        };
        resolution.SelectedIndexChanged += (s, e) => FillRates(rate, (Size)resolution.SelectedItem, rate.SelectedItem is int ? (int)rate.SelectedItem : start.Hz);
        rate.Tag = 0;
        rate.Items.Add(start.Hz);
        rate.SelectedIndex = 0;
        resolution.SelectedItem = startSize;
        var stretch = new CheckBox { Text = "Stretch to fill the screen", Checked = start.Stretch, AutoSize = true, Margin = new Padding(Ui.Scaled(3), Ui.Scaled(8), Ui.Scaled(3), Ui.Scaled(3)) };
        var picker = IconPicker(start.Icon ?? AutomaticIcon(start.Stretch));
        stretch.CheckedChanged += (s, e) =>
        {
            if (ChosenIcon(picker) == AutomaticIcon(!stretch.Checked)) SelectIcon(picker, AutomaticIcon(stretch.Checked));
        };
        var hint = HintLabel("", Ui.Scaled(300));

        var ok = Ui.DialogButton("OK");
        var cancel = Ui.DialogButton("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        ok.Click += (s, e) =>
        {
            string text = name.Text.Trim();
            if (text.Length == 0 || text.Contains("|"))
            {
                hint.Text = "Give the mode a name, without the | character.";
                name.Focus();
                return;
            }
            var size = (Size)resolution.SelectedItem;
            string icon = ChosenIcon(picker);
            form.Tag = new Mode { Name = text, Width = size.Width, Height = size.Height, Hz = (int)rate.SelectedItem, Stretch = stretch.Checked,
                Icon = icon == AutomaticIcon(stretch.Checked) ? null : icon };
            form.DialogResult = DialogResult.OK;
        };
        form.AcceptButton = ok;
        form.CancelButton = cancel;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        grid.Controls.Add(TextLabel("Name"), 0, 0);
        grid.Controls.Add(name, 1, 0);
        grid.Controls.Add(TextLabel("Resolution"), 0, 1);
        grid.Controls.Add(resolution, 1, 1);
        grid.Controls.Add(TextLabel("Refresh rate"), 0, 2);
        grid.Controls.Add(rate, 1, 2);
        grid.Controls.Add(stretch, 1, 3);
        var iconLabel = TextLabel("Icon");
        iconLabel.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        iconLabel.Margin = new Padding(Ui.Scaled(3), Ui.Scaled(14), Ui.Scaled(12), Ui.Scaled(6));
        grid.Controls.Add(iconLabel, 0, 4);
        grid.Controls.Add(picker, 1, 4);
        grid.Controls.Add(hint, 0, 5);
        grid.SetColumnSpan(hint, 2);
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        buttons.Anchor = AnchorStyles.Right;
        buttons.Margin = new Padding(0, Ui.Scaled(12), 0, 0);
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        grid.Controls.Add(buttons, 0, 6);
        grid.SetColumnSpan(buttons, 2);
        form.Controls.Add(grid);
        Ui.DarkDialog(form);
        return form;
    }

    // Windows doesn't theme an owner-drawn ComboBox, so the icon picker is flat radio buttons coloured in code.
    static FlowLayoutPanel IconPicker(string selected)
    {
        int side = Ui.Scaled(34), glyphSize = Ui.Scaled(16);
        var picker = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(Ui.Scaled(228), 0), Margin = new Padding(Ui.Scaled(1), Ui.Scaled(6), 0, 0) };
        var name = HintLabel("", Ui.Scaled(220));
        name.Margin = new Padding(Ui.Scaled(2), Ui.Scaled(2), 0, 0);
        var tips = new ToolTip();
        var glyphFont = new Font(Icons.IconFont(), glyphSize, FontStyle.Regular, GraphicsUnit.Pixel);
        picker.Disposed += (s, e) => { tips.Dispose(); glyphFont.Dispose(); };
        foreach (var choice in IconChoices)
        {
            var button = new RadioButton
            {
                Appearance = Appearance.Button,
                FlatStyle = FlatStyle.Flat,
                Tag = choice.Key,
                AccessibleName = choice.Label,
                Size = new Size(side, side),
                Margin = new Padding(Ui.Scaled(2)),
                BackColor = Ui.Field,
                ForeColor = Color.White,
            };
            button.FlatAppearance.BorderColor = Ui.FieldBorder;
            button.FlatAppearance.MouseOverBackColor = Ui.CardHover;
            button.FlatAppearance.CheckedBackColor = Ui.Accent;
            button.CheckedChanged += (s, e) =>
            {
                button.ForeColor = button.Checked ? Ui.AccentText : Color.White;
                if (button.Checked) name.Text = choice.Label;
            };
            button.Paint += (s, e) =>
            {
                e.Graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var brush = new SolidBrush(button.ForeColor))
                    e.Graphics.DrawString(choice.Glyph, glyphFont, brush, (side - glyphSize) / 2, (side - glyphSize) / 2, StringFormat.GenericTypographic);
            };
            tips.SetToolTip(button, choice.Label);
            picker.Controls.Add(button);
        }
        picker.SetFlowBreak(picker.Controls[picker.Controls.Count - 1], true);
        picker.Controls.Add(name);
        SelectIcon(picker, selected);
        return picker;
    }

    static string ChosenIcon(Control picker)
    {
        return (string)picker.Controls.OfType<RadioButton>().First(b => b.Checked).Tag;
    }

    static void SelectIcon(Control picker, string key)
    {
        picker.Controls.OfType<RadioButton>().First(b => (string)b.Tag == key).Checked = true;
    }

    public static Mode EditMode(IWin32Window owner, Mode start)
    {
        using (var dialog = ModeDialog(start))
            return dialog.ShowDialog(owner) == DialogResult.OK ? (Mode)dialog.Tag : null;
    }
}
