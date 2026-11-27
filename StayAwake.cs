using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Stay awake, carried over from Mouse Nudge, with its two timings now settings.
static class StayAwake
{
    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput { public int dx, dy; public uint data, flags, time; public IntPtr extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct Input { public uint type; public MouseInput mouse; }

    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint size, time; }

    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

    const uint KeepSystemAwake = 0x80000001;
    const uint ReleaseAwake = 0x80000000;
    public const int CheckEveryMs = 500;
    public static readonly int[] NudgeChoices = { 30, 60, 120, 240 };
    public static readonly int[] CoverChoices = { 1, 3, 5, 10 };

    public static NotifyIcon Tray;
    public static bool On;
    static Form cover;
    static uint ownInputTime;
    static uint lastRealInput;
    static int lastNudge;

    public static int NudgeSeconds { get { return Settings.Number("awake.nudge seconds", 60); } }
    public static bool CoverOn { get { return Settings.On("awake.black out", true); } }
    public static int CoverMinutes { get { return Settings.Number("awake.black out minutes", 3); } }
    public static bool StartOn { get { return Settings.On("awake.start on", false); } }

    public static uint IdleMs(uint now, uint lastReal)
    {
        return unchecked(now - lastReal);
    }

    public static bool ShouldCover(bool on, bool coverOn, uint idleMs, int coverAfterMs)
    {
        return on && coverOn && idleMs >= coverAfterMs;
    }

    static uint LastInputTime()
    {
        var info = new LastInput { size = (uint)Marshal.SizeOf(typeof(LastInput)) };
        GetLastInputInfo(ref info);
        return info.time;
    }

    static Input Step(int dx)
    {
        var input = new Input();
        input.mouse.dx = dx;
        input.mouse.flags = 1;
        return input;
    }

    static void Wiggle()
    {
        SendInput(2, new[] { Step(1), Step(-1) }, Marshal.SizeOf(typeof(Input)));
        ownInputTime = LastInputTime();
        lastNudge = Environment.TickCount;
    }

    public static void Start()
    {
        lastRealInput = LastInputTime();
        var timer = new Timer { Interval = CheckEveryMs };
        timer.Tick += (s, e) => Check();
        timer.Start();
        Set(StartOn);
    }

    public static void Stop()
    {
        HideCover();
        SetThreadExecutionState(ReleaseAwake);
    }

    public static void ShowState()
    {
        Tray.Icon = Icons.Replace(Tray.Icon, Icons.ToIcon(Icons.DrawCup(On, SystemInformation.SmallIconSize.Width, Icons.TaskbarInk())));
        Tray.Text = On ? "Stay awake: on, PC stays active" : "Stay awake: off";
        Nook.Changed();
    }

    public static void Set(bool on)
    {
        On = on;
        SetThreadExecutionState(on ? KeepSystemAwake : ReleaseAwake);
        if (on) Wiggle();
        else HideCover();
        ShowState();
    }

    static void ShowCover()
    {
        if (cover != null) return;
        cover = new BlackCover
        {
            FormBorderStyle = FormBorderStyle.None,
            BackColor = Color.Black,
            TopMost = true,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Bounds = SystemInformation.VirtualScreen
        };
        cover.Show();
        Cursor.Hide();
    }

    static void HideCover()
    {
        if (cover == null) return;
        Cursor.Show();
        cover.Close();
        cover.Dispose();
        cover = null;
    }

    static void Check()
    {
        uint last = LastInputTime();
        if (last != ownInputTime) lastRealInput = last;
        if (!On) return;
        if (ShouldCover(On, CoverOn, IdleMs((uint)Environment.TickCount, lastRealInput), CoverMinutes * 60000)) ShowCover();
        else HideCover();
        if (unchecked(Environment.TickCount - lastNudge) >= NudgeSeconds * 1000) Wiggle();
    }
}

class BlackCover : Form
{
    const int NoActivate = 0x08000000;
    const int ToolWindow = 0x00000080;

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= NoActivate | ToolWindow;
            return parameters;
        }
    }
}
