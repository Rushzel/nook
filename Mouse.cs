using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

enum MouseState { Searching, NoReceiver, Asleep, Ready }

delegate WlmouseClient MouseConnector(out bool found);

// Talks to the mouse on its own thread, because a sleeping mouse makes every request wait through its retries.
static class Mouse
{
    const int ReadEveryMs = 60000;
    const int RetryEveryMs = 5000;

    sealed class Change
    {
        public string Key;
        public Action<WlmouseClient> Write;
        public Action<MouseStatus> Apply;
    }

    static readonly object gate = new object();
    static readonly List<Change> pending = new List<Change>();
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static MouseStatus status;
    static MouseState state = MouseState.Searching;
    static string error;
    static bool fullRead = true;
    static WlmouseClient client;
    static Control ui;
    public static MouseConnector Connect = HidPort.Connect;
    public static NotifyIcon Tray;

    public static MouseState State { get { lock (gate) return state; } }
    public static string Error { get { lock (gate) return error; } }
    public static bool Pending { get { lock (gate) return pending.Count > 0; } }

    // A copy with the changes still waiting for the mouse already applied, so the hub shows what was asked for.
    public static MouseStatus Status
    {
        get
        {
            lock (gate)
            {
                if (status == null) return null;
                var copy = status.Copy();
                foreach (var change in pending) change.Apply(copy);
                return copy;
            }
        }
    }

    public static void Start(Control owner)
    {
        ui = owner;
        var worker = new Thread(() =>
        {
            while (true)
            {
                Round();
                wake.WaitOne(Pending ? RetryEveryMs : ReadEveryMs);
            }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    public static void ReadAll()
    {
        lock (gate) fullRead = true;
        wake.Set();
    }

    public static void Send(string key, Action<WlmouseClient> write, Action<MouseStatus> apply)
    {
        lock (gate)
        {
            pending.RemoveAll(c => c.Key == key);
            pending.Add(new Change { Key = key, Write = write, Apply = apply });
            error = null;
        }
        Publish();
        wake.Set();
    }

    static void Publish()
    {
        if (ui == null || !ui.IsHandleCreated) return;
        try { ui.BeginInvoke((Action)Nook.Changed); }
        catch (InvalidOperationException) { }
    }

    // One pass: find the mouse, read it, then send what's waiting. Never throws, so the worker thread can't die.
    public static void Round()
    {
        try
        {
            if (client == null)
            {
                bool found;
                client = Connect(out found);
                if (client == null)
                {
                    lock (gate) state = found ? MouseState.Asleep : MouseState.NoReceiver;
                    return;
                }
                lock (gate) fullRead = true;
            }
            bool full;
            lock (gate) { full = fullRead; fullRead = false; }
            if (full) client.ReadStatus();
            else client.ReadBattery();
            lock (gate) { status = client.Last.Copy(); state = MouseState.Ready; }
            bool refused = false;
            foreach (var change in Waiting())
            {
                try { change.Write(client); }
                catch (MouseException e)
                {
                    if (e.NoAnswer) throw;
                    refused = true;
                    lock (gate) error = e.Message;
                }
                lock (gate)
                {
                    pending.Remove(change);
                    status = client.Last.Copy();
                }
            }
            // The mouse kept something other than what was sent, so show what it really has now.
            if (refused)
            {
                client.ReadStatus();
                lock (gate) status = client.Last.Copy();
            }
        }
        catch (MouseException e)
        {
            if (e.NoAnswer)
            {
                // A sleeping mouse doesn't answer; keep its last level as it is rather than dimming it.
                client.Dispose();
                client = null;
                lock (gate) state = MouseState.Asleep;
            }
            else lock (gate) { error = e.Message; fullRead = true; }
        }
        catch (Exception e)
        {
            if (client != null) client.Dispose();
            client = null;
            lock (gate) { error = e.Message; fullRead = true; }
        }
        finally
        {
            Publish();
        }
    }

    static List<Change> Waiting()
    {
        lock (gate) return pending.ToList();
    }

    public static void ShowState()
    {
        var current = Status;
        int level = current == null ? -1 : current.Battery;
        Tray.Icon = Icons.Replace(Tray.Icon, Icons.ToIcon(Icons.DrawLevel(level, SystemInformation.SmallIconSize.Width, Icons.TaskbarInk())));
        Tray.Text = level < 0 ? "Mouse battery: no reading yet"
            : string.Format("Mouse battery: {0}%{1}", level, current.Charging ? ", charging" : "");
    }

    public static int ReadOnce()
    {
        bool found;
        var mouse = HidPort.Connect(out found);
        if (mouse == null)
        {
            Console.WriteLine(found ? "The WLmouse receiver is there but the mouse didn't answer (asleep, off or out of range)." : "No WLmouse found.");
            return 1;
        }
        using (mouse)
        {
            var s = mouse.ReadStatus();
            Console.WriteLine("{0}, firmware {1}{2}", s.Name, s.Firmware, s.DongleFirmware != null ? ", receiver " + s.DongleFirmware : "");
            Console.WriteLine("Battery {0}%{1}, profile {2}", s.Battery, s.Charging ? " charging" : "", s.Profile);
            Console.WriteLine("DPI stages {0}, active stage {1}", Wlmouse.StagesText(s.Stages), s.ActiveStage + 1);
            Console.WriteLine("Polling {0} Hz, lift-off {1}, debounce {2} ms, sleep {3}", s.PollingHz, s.LiftOff, s.Debounce, s.Sleep < 0 ? "unknown" : Wlmouse.SleepLabel(s.Sleep));
            Console.WriteLine("Motion Sync {0}, high-speed {1}, turbo {2}, angle snapping {3}, ripple {4}, angle {5}, button combinations {6}",
                Flag(s.MotionSync), Flag(s.HighSpeed), Flag(s.Turbo), Flag(s.AngleSnapping), Flag(s.Ripple), s.Angle.HasValue ? s.Angle + "°" : "not supported", Flag(s.ButtonCombos));
        }
        return 0;
    }

    static string Flag(bool? on)
    {
        return on == null ? "not supported" : on.Value ? "on" : "off";
    }
}
