using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Nook")]
[assembly: AssemblyProduct("Nook")]
[assembly: AssemblyDescription("Display modes, stay awake and WLmouse settings in the Windows tray")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

static class Nook
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();

    [StructLayout(LayoutKind.Sequential)]
    struct MenuItemInfo
    {
        public int size, mask, type, state, id;
        public IntPtr subMenu, checkedBitmap, uncheckedBitmap, data, typeData;
        public int length;
        public IntPtr bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MenuInfo
    {
        public int size, mask, style, maxHeight;
        public IntPtr background;
        public int contextHelpId;
        public IntPtr data;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfoHeader
    {
        public int size, width, height;
        public short planes, bitCount;
        public int compression, sizeImage, xPerMeter, yPerMeter, colorsUsed, colorsImportant;
    }

    [DllImport("user32.dll")] static extern bool SetMenuItemInfo(IntPtr menu, int item, bool byPosition, ref MenuItemInfo info);
    [DllImport("user32.dll")] static extern bool SetMenuInfo(IntPtr menu, ref MenuInfo info);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader header, int usage, out IntPtr bits, IntPtr section, int offset);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);

    public const string Version = "1.0.1";
    const int ForceDarkMenus = 2, ForceLightMenus = 3;
    const int MaskBitmap = 0x80, MaskStyle = 0x10, CheckOrBitmap = 0x04000000;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "Nook";
    static readonly string[] OldRunValues = { "ResolutionSwitch", "MouseNudge", "MouseBattery" };

    static bool lightTaskbar;
    static ContextMenu menu;
    static IntPtr[] menuBitmaps = new IntPtr[0];

    public static void Changed()
    {
        Hub.Sync();
        if (Mouse.Tray != null) Mouse.ShowState();
    }

    static string RunCommand()
    {
        return "\"" + Application.ExecutablePath + "\"";
    }

    public static bool StartsWithWindows()
    {
        var value = Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, RunValue, null) as string;
        return RunCommand().Equals(value, StringComparison.OrdinalIgnoreCase);
    }

    public static void SetStartWithWindows(bool on)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) key.SetValue(RunValue, RunCommand());
            else key.DeleteValue(RunValue, false);
        }
    }

    public static bool TrayShown(string name)
    {
        return Settings.On("tray." + name, true);
    }

    public static void ShowTrays()
    {
        Display.Tray.Visible = TrayShown("display");
        StayAwake.Tray.Visible = TrayShown("cup");
        Mouse.Tray.Visible = TrayShown("battery");
    }

    static void FollowTheme()
    {
        lightTaskbar = Icons.TaskbarIsLight();
        SetPreferredAppMode(lightTaskbar ? ForceLightMenus : ForceDarkMenus);
        FlushMenuThemes();
        Display.DrawIcons(Icons.TaskbarInk());
    }

    static void ThemeMayHaveChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Icons.TaskbarIsLight() == lightTaskbar) return;
        FollowTheme();
        Display.ShowState();
        StayAwake.ShowState();
    }

    // A 32-bit DIB with premultiplied alpha is the only menu bitmap Windows draws with soft edges in both themes.
    static IntPtr MenuBitmap(Bitmap image)
    {
        var header = new BitmapInfoHeader { size = Marshal.SizeOf(typeof(BitmapInfoHeader)), width = image.Width, height = -image.Height, planes = 1, bitCount = 32 };
        IntPtr bits;
        var dib = CreateDIBSection(IntPtr.Zero, ref header, 0, out bits, IntPtr.Zero, 0);
        var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var pixels = new byte[data.Stride * image.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        Marshal.Copy(pixels, 0, bits, pixels.Length);
        image.UnlockBits(data);
        return dib;
    }

    static void DrawMenuIcons(object sender, EventArgs e)
    {
        int size = SystemInformation.MenuCheckSize.Height;
        var ink = Icons.TaskbarInk();
        var old = menuBitmaps;
        using (var logo = Icons.DrawLogo(size, ink))
        using (var exit = Icons.DrawGlyph(Icons.Power, size, ink))
            menuBitmaps = new[] { MenuBitmap(logo), MenuBitmap(exit) };
        var positions = new[] { 0, 2 };
        for (int i = 0; i < positions.Length; i++)
        {
            var info = new MenuItemInfo { size = Marshal.SizeOf(typeof(MenuItemInfo)), mask = MaskBitmap, bitmap = menuBitmaps[i] };
            SetMenuItemInfo(menu.Handle, positions[i], true, ref info);
        }
        foreach (var bitmap in old) DeleteObject(bitmap);
    }

    static NotifyIcon NewTray(MouseEventHandler click)
    {
        var tray = new NotifyIcon { ContextMenu = menu };
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) click(s, e); };
        return tray;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--self-test")) return SelfTest.Run();
        if (args.Contains("--check")) return Display.Check();
        if (args.Contains("--read")) return Mouse.ReadOnce();
        bool firstCopy;
        using (var openHub = new EventWaitHandle(false, EventResetMode.AutoReset, "NookOpenHub"))
        using (new Mutex(true, "NookTray", out firstCopy))
        {
            // Starting Nook again opens the hub, which is the way back when every icon is hidden.
            if (!firstCopy)
            {
                openHub.Set();
                return 0;
            }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool firstStart = !Directory.Exists(Settings.Folder);
            FollowTheme();
            var ui = new Control();
            ui.CreateControl();
            var handle = ui.Handle;

            menu = new ContextMenu();
            menu.MenuItems.Add(new MenuItem("Open Nook", (s, e) => Hub.Open("Display")) { DefaultItem = true });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("Exit", (s, e) => Application.Exit());
            var style = new MenuInfo { size = Marshal.SizeOf(typeof(MenuInfo)), mask = MaskStyle, style = CheckOrBitmap };
            SetMenuInfo(menu.Handle, ref style);
            menu.Popup += DrawMenuIcons;

            // Created in taskbar order: display, cup, battery.
            Display.Tray = NewTray((s, e) => Display.Next());
            StayAwake.Tray = NewTray((s, e) => StayAwake.Set(!StayAwake.On));
            Mouse.Tray = NewTray((s, e) => Hub.Open("Mouse"));
            SystemEvents.DisplaySettingsChanged += (s, e) => { Display.KeepModeRate(); Display.ShowState(); };
            SystemEvents.UserPreferenceChanged += ThemeMayHaveChanged;
            Display.LoadModes();
            Display.KeepModeRate();
            Display.ShowState();
            StayAwake.Start();
            Mouse.ShowState();
            ShowTrays();
            // The old apps each started with Windows; Nook takes that over the first time it runs.
            if (firstStart && OldRunValues.Any(v => Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, v, null) != null)) SetStartWithWindows(true);
            new Thread(() =>
            {
                while (openHub.WaitOne())
                    try { ui.BeginInvoke((Action)(() => Hub.Open(null))); }
                    catch (InvalidOperationException) { return; }
            }) { IsBackground = true }.Start();
            Mouse.Start(ui);
            Application.Run();
            Display.Tray.Visible = StayAwake.Tray.Visible = Mouse.Tray.Visible = false;
            StayAwake.Stop();
        }
        return 0;
    }
}
