using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// --self-test: every check runs on recorded mouse frames and made-up lines, never on the real screen or mouse.
static class SelfTest
{
    static readonly string[] Recorded =
    {
        "00 a1 00 02 06 00 81 01 00 02 07 a8 81",
        "00 a1 00 00 10 00 81 01 00 02 07 00 00 00 00 00 00 00 00 00 00 00 00",
        "00 a1 00 02 02 00 83 00 32",
        "00 a1 00 02 01 00 85 01",
        "00 a1 00 01 06 00 8b 02 01 36 a7 a8 81",
        "00 a1 00 02 03 00 87 01 00 3c",
        "00 a1 00 02 02 00 88 01 00",
        "00 a1 00 02 1a 01 81 01 06 01 90 01 90 03 e8 03 20 06 40 06 40 0f a0 0c 80 19 00 19 00 75 30 75 30",
        "00 a1 00 02 02 01 82 01 02",
        "00 a1 00 02 02 01 80 01 01",
        "00 a1 00 02 02 01 88 01 87",
        "00 a1 00 02 02 01 84 01 01",
        "00 a1 00 02 02 01 89 01 00",
        "00 a1 00 02 02 01 8a 01 00",
        "00 a1 00 02 02 01 8b 01 00",
        "00 a1 00 02 02 01 93 01 00",
        "00 a1 00 02 02 03 81 01 00",
    };

    static byte[] Bytes(string hex)
    {
        var frame = new byte[65];
        var parts = hex.Split(' ');
        for (int i = 0; i < parts.Length; i++) frame[i] = Convert.ToByte(parts[i], 16);
        return frame;
    }

    static string Hex(byte[] bytes, int count)
    {
        return string.Join(" ", bytes.Take(count).Select(b => b.ToString("x2")));
    }

    // A mouse made of recorded replies. A write stores its values as the answer to the matching read, unless Stubborn.
    sealed class FakeMouse
    {
        readonly Dictionary<int, byte[]> replies = new Dictionary<int, byte[]>();
        public readonly List<string> Sent = new List<string>();
        public bool Stubborn, Silent;

        public FakeMouse()
        {
            foreach (var line in Recorded)
            {
                var frame = Bytes(line);
                replies[Key(frame[3], frame[5], frame[6])] = frame;
            }
        }

        static int Key(int target, int page, int command)
        {
            return target << 16 | page << 8 | command;
        }

        public byte[] Transfer(byte[] packet)
        {
            if (Silent) return new byte[65];
            byte target = packet[2], length = packet[3], page = packet[4], command = packet[5];
            if (command < 0x80)
            {
                Sent.Add(Hex(packet, 6 + length));
                var answer = new byte[65];
                answer[1] = 0xa1;
                answer[3] = target;
                answer[4] = length;
                answer[5] = page;
                answer[6] = command;
                Array.Copy(packet, 6, answer, 7, length);
                if (!Stubborn)
                {
                    var stored = (byte[])answer.Clone();
                    stored[6] = (byte)(command + 0x80);
                    replies[Key(target, page, command + 0x80)] = stored;
                }
                return answer;
            }
            byte[] reply;
            return replies.TryGetValue(Key(target, page, command), out reply) ? reply : new byte[65];
        }

        public WlmouseClient Client()
        {
            return new WlmouseClient(Transfer, ms => { }, 0xA880, null);
        }
    }

    static WlmouseClient FixedReply(byte[] reply)
    {
        return new WlmouseClient(packet => reply, ms => { }, 0xA880, null);
    }

    static string Error(Action action)
    {
        try { action(); return "no error"; }
        catch (MouseException e) { return (e.NoAnswer ? "no answer: " : e.Unsupported ? "unsupported: " : "") + e.Message; }
    }

    static List<Size> Sizes(params int[] widthsAndHeights)
    {
        var sizes = new List<Size>();
        for (int i = 0; i < widthsAndHeights.Length; i += 2) sizes.Add(new Size(widthsAndHeights[i], widthsAndHeights[i + 1]));
        return sizes;
    }

    static string Lines(IEnumerable<Mode> list)
    {
        return string.Join("; ", list.Select(Display.ToLine));
    }

    static string Flags(MouseStatus s)
    {
        return string.Join(" ", new[] { s.AngleSnapping, s.MotionSync, s.Ripple, s.HighSpeed, s.Turbo, s.ButtonCombos }
            .Select(f => f == null ? "?" : f.Value ? "on" : "off"));
    }

    public static int Run()
    {
        int checks = 0;
        var failures = new List<string>();
        Action<string, string, string> expect = (what, actual, wanted) =>
        {
            checks++;
            if (actual != wanted) failures.Add(string.Format("{0}: got [{1}], wanted [{2}]", what, actual, wanted));
        };

        // Display modes, carried over from Resolution Switch.
        var skipped = new List<string>();
        var parsed = Display.ParseModes(new[]
        {
            "Native | 2560x1440",
            "",
            "   ",
            " SO2 stretched |1920 X 1440| Stretch ",
            "Wide | 3440×1440",
            "no size",
            "Zero | 0x1440",
            "Squash | 1920x1440 | squash",
            "Half | 1920x",
            " | 1920x1440",
            "Extra | 800x600 | stretch | 60 Hz | more",
            "Words | widexhigh",
            "Fast | 1920x1080 | 144 Hz",
            "Both | 1920x1440 | stretch | 240hz",
            "Twice | 1920x1440 | stretch | stretch",
            "Two rates | 1920x1080 | 60 Hz | 144 Hz",
            "No rate | 1920x1080 | 0 Hz",
            "Bad rate | 1920x1080 | fast Hz",
            "Game | 1920x1080 | Icon Game",
            "All | 1920x1440 | icon laptop | 144 Hz | stretch",
            "Bad icon | 1920x1080 | icon rocket",
            "Two icons | 1920x1080 | icon game | icon laptop",
        }, skipped);
        expect("good lines parse", Lines(parsed),
            "Native | 2560x1440; SO2 stretched | 1920x1440 | stretch; Wide | 3440x1440; Fast | 1920x1080 | 144 Hz; Both | 1920x1440 | 240 Hz | stretch; " +
            "Game | 1920x1080 | icon game; All | 1920x1440 | 144 Hz | stretch | icon laptop");
        expect("bad lines are named", string.Join(", ", skipped.Select(s => s.Substring(0, s.IndexOf(':')))),
            "line 6, line 7, line 8, line 9, line 10, line 11, line 12, line 15, line 16, line 17, line 18, line 21, line 22");
        expect("automatic icons", Display.GlyphFor(parsed[0]) + Display.GlyphFor(parsed[1]), Display.NativeGlyph + Display.StretchGlyph);
        expect("chosen icon wins over stretch", Display.GlyphFor(parsed[6]), "");
        expect("skipped line keeps its text", skipped.FirstOrDefault(), "line 6: no size");
        expect("empty file", Lines(Display.ParseModes(new string[0], new List<string>())), "");

        var monitor = Sizes(2560, 1440, 1920, 1440, 1920, 1080, 1024, 768);
        expect("native and 4:3 stretched", Lines(Display.DefaultModes(monitor)), "Native | 2560x1440; 4:3 stretched | 1920x1440 | stretch");
        expect("order does not matter", Lines(Display.DefaultModes(Sizes(1920, 1440, 1024, 768, 2560, 1440))), "Native | 2560x1440; 4:3 stretched | 1920x1440 | stretch");
        expect("no 4:3 size listed", Lines(Display.DefaultModes(Sizes(1920, 1080, 1280, 720))), "Native | 1920x1080");
        expect("largest by area", Lines(Display.DefaultModes(Sizes(1280, 720, 3840, 2160, 2880, 2160))), "Native | 3840x2160; 4:3 stretched | 2880x2160 | stretch");
        expect("native already 4:3", Lines(Display.DefaultModes(Sizes(1600, 1200, 1024, 768))), "Native | 1600x1200");
        expect("no display sizes", Lines(Display.DefaultModes(Sizes())), "");

        var roundTripSkipped = new List<string>();
        var written = parsed.Select(Display.ToLine).ToArray();
        expect("written lines parse back", Lines(Display.ParseModes(written, roundTripSkipped)) + roundTripSkipped.Count, Lines(parsed) + 0);

        var rates = new List<int> { 240, 144, 60 };
        expect("highest rate by default", Display.TargetHz(0, rates).ToString(), "240");
        expect("chosen rate when listed", Display.TargetHz(144, rates).ToString(), "144");
        expect("chosen rate not listed", Display.TargetHz(165, rates).ToString(), "0");
        expect("no rates listed", Display.TargetHz(0, new List<int>()).ToString(), "0");

        // Stay awake, carried over from Mouse Nudge.
        expect("idle time", StayAwake.IdleMs(5000, 2000).ToString(), "3000");
        expect("idle time across the tick counter wrap", StayAwake.IdleMs(100, uint.MaxValue - 99).ToString(), "200");
        expect("no cover while off", StayAwake.ShouldCover(false, true, 999999, 180000).ToString(), "False");
        expect("no cover before the time", StayAwake.ShouldCover(true, true, 179999, 180000).ToString(), "False");
        expect("cover at the time", StayAwake.ShouldCover(true, true, 180000, 180000).ToString(), "True");
        expect("no cover when black out is off", StayAwake.ShouldCover(true, false, 999999, 180000).ToString(), "False");

        // Settings file.
        var table = Settings.Parse(new[] { "tray.cup = off", "Awake.Nudge Seconds=120", "junk", "= no key", "" });
        expect("settings parse", string.Join("; ", Settings.Lines(table)), "Awake.Nudge Seconds = 120; tray.cup = off");
        expect("settings keys ignore case", table["awake.nudge seconds"], "120");
        expect("settings round trip", string.Join("; ", Settings.Lines(Settings.Parse(Settings.Lines(table)))), string.Join("; ", Settings.Lines(table)));

        // Battery, carried over from Mouse Battery.
        expect("reads a battery reply", FixedReply(Bytes("a1 00 02 02 00 83 00 4d")).ReadBattery().ToString(), "77");
        var charging = FixedReply(Bytes("00 a1 00 02 02 00 83 01 32"));
        expect("reads a reply after a report ID, charging", charging.ReadBattery() + " " + charging.Last.Charging, "50 True");
        expect("unsupported answer", Error(() => FixedReply(Bytes("00 a2 00 02 02 00 83 01 32")).ReadBattery()).Split(':')[0], "unsupported");
        expect("ignores its own query echoed back", Error(() => FixedReply(Wlmouse.Encode(Wlmouse.BatteryRead)).ReadBattery()).Split(':')[0], "no answer");
        expect("ignores a level over 100", FixedReply(Bytes("a1 00 02 02 00 83 00 ff")).ReadBattery().ToString(), "-1");
        Func<Bitmap, int> inkRows = icon => Enumerable.Range(0, 16).Count(y => Enumerable.Range(0, 16).Any(x => icon.GetPixel(x, y).A > 0));
        using (var two = Icons.DrawLevel(77, 16, Color.White))
        using (var three = Icons.DrawLevel(100, 16, Color.White))
            expect("two digits as tall as the cup, 100 still fits", inkRows(two) + " " + (inkRows(three) > 0), "12 True");

        // Mouse settings from recorded frames.
        var fake = new FakeMouse();
        var read = fake.Client().ReadStatus();
        expect("mouse name from the paired product", read.Name, "WLmouse Beast X Max");
        expect("firmware", read.Firmware + " " + read.DongleFirmware, "2.7 2.7");
        expect("battery and profile", read.Battery + " " + read.Charging + " " + read.Profile, "50 False 1");
        expect("DPI stages", Wlmouse.StagesText(read.Stages) + " active " + read.ActiveStage, "400, 1000x800, 1600, 4000x3200, 6400, 30000 active 1");
        expect("polling, lift-off, debounce, sleep", read.PollingHz + " " + read.LiftOff + " " + read.Debounce + " " + read.Sleep, "1000 Low 0 60");
        expect("snapping, motion, ripple, high-speed, turbo, combos", Flags(read), "on off off off off off");
        expect("an angle with no answer is left out", read.Angle.HasValue.ToString(), "False");
        expect("nothing written while reading", fake.Sent.Count.ToString(), "0");

        var client = fake.Client();
        client.ReadStatus();
        client.SetPolling(2000);
        expect("polling write frame", fake.Sent.LastOrDefault(), "00 00 02 02 01 00 01 20");
        expect("polling read back", client.Last.PollingHz.ToString(), "2000");
        client.SetStages(new List<int[]> { new[] { 400, 400 }, new[] { 800, 800 } });
        expect("stages write frame", fake.Sent.LastOrDefault(), "00 00 02 0a 01 01 01 02 01 90 01 90 03 20 03 20");
        expect("stages read back", Wlmouse.StagesText(client.Last.Stages), "400, 800");
        client.SetAngle(-5);
        expect("negative angle frame", fake.Sent.LastOrDefault(), "00 00 02 02 01 14 01 fb");
        expect("negative angle read back", client.Last.Angle.ToString(), "-5");
        client.SetSleep(300);
        expect("sleep frame", fake.Sent.LastOrDefault(), "00 00 02 03 00 07 01 01 2c");
        expect("sleep read back", client.Last.Sleep.ToString(), "300");
        client.SetFlag(Wlmouse.MotionSync, true);
        expect("flag frame", fake.Sent.LastOrDefault(), "00 00 02 02 01 09 01 01");
        expect("flag read back", client.Last.MotionSync.ToString(), "True");
        client.SetActiveStage(0);
        expect("active stage frame", fake.Sent.LastOrDefault(), "00 00 02 02 01 02 01 01");
        expect("stage edits", Wlmouse.StagesText(Wlmouse.WithStage(client.Last.Stages, 2, 1600)) + "; " + Wlmouse.StagesText(Wlmouse.WithStage(client.Last.Stages, 0, 0)),
            "400, 800, 1600; 800");
        expect("stage edit sets both axes", Wlmouse.StagesText(Wlmouse.WithStage(read.Stages, 1, 1200)), "400, 1200, 1600, 4000x3200, 6400, 30000");
        expect("DPI limits", string.Join(" ", new[] { 50, 49, 125, 30000, 30050 }.Select(d => Wlmouse.ValidDpi(d) ? "ok" : "no")), "ok no no ok no");
        expect("bad DPI refused before sending", Error(() => client.SetStages(new List<int[]> { new[] { 425, 425 } })), "425 is not a supported DPI value.");
        var off = new HashSet<int> { 1, 2 };
        expect("steps skip unsupported options", string.Join(" ", new[] { 0, 70, 110, 160, 999 }.Select(x => Steps.Nearest(new[] { 0, 50, 100, 150 }, off, x))), "0 0 3 3 3");
        expect("steps with nothing supported", Steps.Nearest(new[] { 0, 50 }, new HashSet<int> { 0, 1 }, 20).ToString(), "-1");
        using (var choice = new Choice(new[] { 30, 60, 120 }, v => v.ToString()))
        {
            choice.Value = 90;
            expect("a missing choice is added in order", string.Join(",", choice.Values), "30,60,90,120");
        }
        using (var page = new Page { Size = new Size(400, 2000) })
        {
            var rows = "first second third".Split(' ').Select(t => new TextBlock(t, Ui.TextFont, Ui.Text, System.Windows.Forms.Padding.Empty)).ToArray();
            page.Controls.Add(rows[0]);
            page.Controls.Add(rows[2]);
            page.Insert(rows[1], rows[2]);
            page.Controls.SetChildIndex(rows[2], 0);
            page.PerformLayout();
            expect("the page keeps the order children were placed in", string.Join(" ", rows.OrderBy(r => r.Top).Select(r => r.Text)), "first second third");
        }
        expect("typed DPI is cleaned, rounded and kept in range", string.Join(" ", new[] { "1,200", "1234 DPI", "10", "99999", "", "abc" }
            .Select(t => NumberBox.Parse(t, 50, 30000, 50, 800))), "1200 1250 50 30000 800 800");
        expect("sleep labels", Wlmouse.SleepLabel(30) + ", " + Wlmouse.SleepLabel(120) + ", " + Wlmouse.SleepLabel(0), "30 seconds, 2 minutes, Never");

        var stubborn = new FakeMouse { Stubborn = true };
        var kept = stubborn.Client();
        kept.ReadStatus();
        expect("a refused write is reported", Error(() => kept.SetPolling(2000)), "The mouse kept 1000 Hz instead of 2000 Hz.");
        expect("a silent mouse", Error(() => new FakeMouse { Silent = true }.Client().ReadBattery()).Split(':')[0], "no answer");

        // The mouse service holds a change while the mouse sleeps and sends it when it wakes.
        var service = new FakeMouse { Silent = true };
        Mouse.Connect = (out bool found) => { found = true; return service.Client(); };
        Mouse.Round();
        Mouse.Send("polling", c => c.SetPolling(2000), st => st.PollingHz = 2000);
        Mouse.Round();
        expect("asleep keeps the change", Mouse.State + " " + Mouse.Pending + " " + service.Sent.Count, "Asleep True 0");
        service.Silent = false;
        Mouse.Round();
        expect("awake sends it", Mouse.State + " " + Mouse.Pending + " " + Mouse.Status.PollingHz + " " + string.Join(", ", service.Sent), "Ready False 2000 00 00 02 02 01 00 01 20");
        service.Silent = true;
        Mouse.Round();
        expect("asleep keeps the last level", Mouse.State + " " + Mouse.Status.Battery, "Asleep 50");

        expect("newer release", Hub.Newer("1.0.1", "1.0.0") + " " + Hub.Newer("1.0.0", "1.0.0") + " " + Hub.Newer("beta", "1.0.0"), "True False False");

        foreach (var failure in failures) Console.WriteLine("FAIL " + failure);
        Console.WriteLine("{0} of {1} self-test checks passed.", checks - failures.Count, checks);
        return failures.Count == 0 ? 0 : 1;
    }
}
