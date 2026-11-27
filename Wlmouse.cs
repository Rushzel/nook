using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

// Ported from OpenMouse's WLmouse driver (@openmouse/protocol 0.62.0, dist/drivers/wlmouse/hid.js and
// dist/compx/codec.js, AGPL-3.0-or-later): a 64-byte feature report 0 laid out as
// status, 0, target, length, page, command, then the arguments or the reply payload.

sealed class MouseException : Exception
{
    public readonly bool NoAnswer, Unsupported;

    public MouseException(string message, bool noAnswer, bool unsupported) : base(message)
    {
        NoAnswer = noAnswer;
        Unsupported = unsupported;
    }
}

sealed class MouseRequest
{
    public byte Target, Page, Command, Length;
    public byte[] Args;
    public int Attempts;

    public MouseRequest(byte target, byte page, byte command, byte length, byte[] args, int attempts)
    {
        Target = target;
        Page = page;
        Command = command;
        Length = length;
        Args = args;
        Attempts = attempts;
    }
}

sealed class MouseStatus
{
    public string Name = "WLmouse", Firmware = "", DongleFirmware;
    public bool Wireless;
    public int Battery = -1;
    public bool Charging;
    public int Profile = 1;
    public List<int[]> Stages = new List<int[]>();
    public int ActiveStage;
    public int PollingHz;
    public int[] PollingRates = new int[0];
    public string LiftOff;
    public int Debounce = -1;
    public int Sleep = -1;
    public int? Angle;
    public bool? MotionSync, HighSpeed, Turbo, AngleSnapping, Ripple, ButtonCombos;

    public MouseStatus Copy()
    {
        var copy = (MouseStatus)MemberwiseClone();
        copy.Stages = Stages.Select(s => (int[])s.Clone()).ToList();
        return copy;
    }
}

static class Wlmouse
{
    public const int PacketLength = 64;
    public const int HeaderLength = 6;
    public const byte Ok = 0xA1, NotSupported = 0xA2;
    public const int StageMax = 6, DpiStep = 50, DpiMax = 30000, DebounceMax = 15, AngleLimit = 30;
    public const int SleepNever = 0xFFFF;
    public static readonly int[] SleepChoices = { 30, 60, 120, 300, 600, 1800 };
    const int SleepDisabledFrom = 0xFF00;
    const byte ToDongle = 0, ToPairing = 1, ToMouse = 2;
    const byte DevicePage = 0, ProfilePage = 1, ButtonsPage = 3;
    const int Attempts = 12;
    public const int QuickAttempts = 3, ReplyDelayMs = 30, WakeDelayMs = 300;

    public static readonly int[,] PollingCodes = { { 0x08, 125 }, { 0x04, 250 }, { 0x02, 500 }, { 0x01, 1000 }, { 0x10, 1000 }, { 0x20, 2000 }, { 0x40, 4000 }, { 0x80, 8000 } };
    public static readonly string[] LiftOffNames = { "Low", "Medium", "High" };
    static readonly byte[] LiftOffCodes = { 0x87, 0x01, 0x02 };

    // Beast X 4K speaks a different report-4 protocol that OpenMouse handles separately; it never answers this one.
    public const int Beast4k = 0xA887;
    static readonly Dictionary<int, string> Products = new Dictionary<int, string>
    {
        { 0xA860, "Beast G" }, { 0xA861, "Beast G" }, { 0xA863, "Huan" }, { 0xA864, "Huan" },
        { 0xA866, "Beast Miao" }, { 0xA867, "Beast Miao" }, { 0xA868, "Beast Mini Pro" }, { 0xA869, "Beast Mini Pro" },
        { 0xA870, "Beast X Pro" }, { 0xA871, "Beast X Pro" }, { 0xA872, "Strider" }, { 0xA873, "Strider" },
        { 0xA874, "Ying" }, { 0xA875, "Ying" }, { 0xA878, "Sword X" }, { 0xA879, "Sword X" },
        { 0xA880, "Beast X Max" }, { 0xA881, "Beast X Max" }, { 0xA882, "WLmouse 1K receiver" },
        { 0xA883, "Beast X" }, { 0xA884, "Beast X" }, { 0xA885, "Beast Mini" }, { 0xA886, "Beast Mini" },
    };
    static readonly HashSet<int> WiredProducts = new HashSet<int> { 0xA861, 0xA864, 0xA867, 0xA869, 0xA871, 0xA873, 0xA875, 0xA879, 0xA881, 0xA884, 0xA886 };
    static readonly Dictionary<int, int> MaxPollingHz = new Dictionary<int, int> { { 0xA882, 1000 } };

    static byte B(int value) { return (byte)(value & 0xFF); }

    public static MouseRequest Read(byte target, byte page, byte command, int length, params byte[] args)
    {
        return new MouseRequest(target, page, command, (byte)length, args, Attempts);
    }

    public static MouseRequest Write(byte page, byte command, int profile, params byte[] values)
    {
        var args = new[] { B(profile) }.Concat(values).ToArray();
        return new MouseRequest(ToMouse, page, command, (byte)args.Length, args, Attempts);
    }

    public static readonly MouseRequest FirmwareRead = Read(ToMouse, DevicePage, 0x81, 0x10);
    public static readonly MouseRequest DongleFirmwareRead = new MouseRequest(ToDongle, DevicePage, 0x81, 0x10, new byte[0], 2);
    public static readonly MouseRequest BatteryRead = Read(ToMouse, DevicePage, 0x83, 0x02);
    public static readonly MouseRequest ProfileRead = Read(ToMouse, DevicePage, 0x85, 0x01);
    public static readonly MouseRequest PairedProductRead = new MouseRequest(ToPairing, DevicePage, 0x8B, 0x06, new byte[] { 0x02 }, 2);
    public static MouseRequest SleepRead(int profile) { return Read(ToMouse, DevicePage, 0x87, 0x03, B(profile)); }
    public static MouseRequest DebounceRead(int profile) { return Read(ToMouse, DevicePage, 0x88, 0x02, B(profile)); }
    public static MouseRequest StagesRead(int profile) { return Read(ToMouse, ProfilePage, 0x81, 0x0A, B(profile), StageMax); }
    public static MouseRequest ActiveStageRead(int profile) { return Read(ToMouse, ProfilePage, 0x82, 0x02, B(profile)); }
    public static MouseRequest PollingRead(int profile) { return Read(ToMouse, ProfilePage, 0x80, 0x02, B(profile)); }
    public static MouseRequest LiftOffRead(int profile) { return Read(ToMouse, ProfilePage, 0x88, 0x02, B(profile)); }
    public static MouseRequest AngleRead(int profile) { return Read(ToMouse, ProfilePage, 0x94, 0x02, B(profile)); }

    public sealed class Flag
    {
        public readonly string Label;
        public readonly byte Page, ReadCommand, WriteCommand;

        public Flag(string label, byte page, byte read, byte write)
        {
            Label = label;
            Page = page;
            ReadCommand = read;
            WriteCommand = write;
        }
    }

    public static readonly Flag MotionSync = new Flag("Motion Sync", ProfilePage, 0x89, 0x09);
    public static readonly Flag AngleSnapping = new Flag("angle snapping", ProfilePage, 0x84, 0x04);
    public static readonly Flag Ripple = new Flag("ripple control", ProfilePage, 0x8A, 0x0A);
    public static readonly Flag HighSpeed = new Flag("high-speed mode", ProfilePage, 0x8B, 0x0B);
    // The mouse only runs turbo with high-speed mode on, so a turbo write can read back off until that is set.
    public static readonly Flag Turbo = new Flag("turbo mode", ProfilePage, 0x93, 0x13);
    public static readonly Flag ButtonCombos = new Flag("button combinations", ButtonsPage, 0x81, 0x01);

    public static MouseRequest FlagRead(Flag flag, int profile) { return Read(ToMouse, flag.Page, flag.ReadCommand, 0x02, B(profile)); }
    public static MouseRequest FlagWrite(Flag flag, int profile, bool on) { return Write(flag.Page, flag.WriteCommand, profile, (byte)(on ? 1 : 0)); }
    public static MouseRequest PollingWrite(int profile, int hz) { return Write(ProfilePage, 0x00, profile, PollingCode(hz)); }
    public static MouseRequest LiftOffWrite(int profile, string name) { return Write(ProfilePage, 0x08, profile, LiftOffCodes[Array.IndexOf(LiftOffNames, name)]); }
    public static MouseRequest SleepWrite(int profile, int seconds) { return Write(DevicePage, 0x07, profile, B(seconds >> 8), B(seconds)); }
    public static MouseRequest DebounceWrite(int profile, int ms) { return Write(DevicePage, 0x08, profile, B(ms)); }
    public static MouseRequest ActiveStageWrite(int profile, int stage) { return Write(ProfilePage, 0x02, profile, B(stage + 1)); }
    // A negative angle goes on the wire as two's complement in one byte.
    public static MouseRequest AngleWrite(int profile, int degrees) { return Write(ProfilePage, 0x14, profile, B(degrees)); }

    // The mouse takes the count and every stage as one packet, so the whole table is always written.
    public static MouseRequest StagesWrite(int profile, IList<int[]> stages)
    {
        var values = new List<byte> { B(stages.Count) };
        foreach (var s in stages) values.AddRange(new[] { B(s[0] >> 8), B(s[0]), B(s[1] >> 8), B(s[1]) });
        return Write(ProfilePage, 0x01, profile, values.ToArray());
    }

    public static byte[] Encode(MouseRequest request)
    {
        var packet = new byte[PacketLength];
        packet[2] = request.Target;
        packet[3] = request.Length;
        packet[4] = request.Page;
        packet[5] = request.Command;
        Array.Copy(request.Args, 0, packet, HeaderLength, Math.Min(request.Args.Length, PacketLength - HeaderLength));
        return packet;
    }

    // Finds the answer to this request in a reply; Windows puts the report ID in front, so the frame can start at 0, 1 or 2.
    public static byte[] Payload(byte[] reply, MouseRequest request, out bool unsupported)
    {
        unsupported = false;
        if (reply == null) return null;
        for (int offset = 0; offset <= 2; offset++)
        {
            int start = HeaderLength + offset;
            if (start > reply.Length || reply[4 + offset] != request.Page || reply[5 + offset] != request.Command) continue;
            if (reply[offset] == NotSupported) { unsupported = true; return null; }
            if (reply[offset] != Ok) continue;
            var payload = new byte[Math.Min(reply[3 + offset], reply.Length - start)];
            Array.Copy(reply, start, payload, 0, payload.Length);
            return payload;
        }
        return null;
    }

    public static List<int[]> DecodeStages(byte[] payload)
    {
        var stages = new List<int[]>();
        for (int i = 0; payload.Length > 1 && i < payload[1]; i++)
        {
            int at = 2 + i * 4;
            if (at + 3 >= payload.Length) break;
            stages.Add(new[] { payload[at] << 8 | payload[at + 1], payload[at + 2] << 8 | payload[at + 3] });
        }
        return stages;
    }

    public static int DecodePolling(byte value)
    {
        for (int i = 0; i < PollingCodes.GetLength(0); i++)
            if (PollingCodes[i, 0] == value) return PollingCodes[i, 1];
        throw new MouseException(string.Format("The mouse reported an unknown polling rate value 0x{0:x2}.", value), false, false);
    }

    public static byte PollingCode(int hz)
    {
        for (int i = 0; i < PollingCodes.GetLength(0); i++)
            if (PollingCodes[i, 1] == hz) return (byte)PollingCodes[i, 0];
        throw new MouseException(string.Format("This mouse does not support {0} Hz.", hz), false, false);
    }

    public static string DecodeLiftOff(byte value)
    {
        if (value == 0) return null;
        double millimetres = (value & 0x80) != 0 ? (value & 0x7F) / 10.0 : value;
        return millimetres < 1 ? "Low" : millimetres < 2 ? "Medium" : "High";
    }

    // 0 for never; the mouse reports a disabled timer as 0 or anything from 0xFF00 up.
    public static int DecodeSleep(byte[] payload)
    {
        if (payload == null || payload.Length < 3) return -1;
        int seconds = payload[1] << 8 | payload[2];
        return seconds == 0 || seconds >= SleepDisabledFrom ? 0 : seconds;
    }

    public static int DecodeAngle(byte value)
    {
        return value > 0x7F ? value - 0x100 : value;
    }

    public static string DecodeFirmware(byte[] payload)
    {
        return payload == null || payload.Length < 4 ? null : payload[2] + "." + payload[3];
    }

    public static int StageIndex(int reported, int count)
    {
        return Math.Min(Math.Max(reported, 1), Math.Max(count, 1)) - 1;
    }

    public static string ProductName(int product)
    {
        string name;
        if (!Products.TryGetValue(product, out name)) return "WLmouse";
        return name.StartsWith("WLmouse") ? name : "WLmouse " + name;
    }

    public static bool KnownProduct(int product)
    {
        return Products.ContainsKey(product);
    }

    public static bool IsWireless(int product)
    {
        return !WiredProducts.Contains(product);
    }

    public static int[] RatesFor(int product)
    {
        int max;
        var rates = Enumerable.Range(0, PollingCodes.GetLength(0)).Select(i => PollingCodes[i, 1]).Distinct().OrderBy(r => r);
        return (MaxPollingHz.TryGetValue(product, out max) ? rates.Where(r => r <= max) : rates).ToArray();
    }

    public static bool ValidDpi(int dpi)
    {
        return dpi >= DpiStep && dpi <= DpiMax && dpi % DpiStep == 0;
    }

    public static string StagesText(IEnumerable<int[]> stages)
    {
        return string.Join(", ", stages.Select(s => s[0] == s[1] ? s[0].ToString() : s[0] + "x" + s[1]));
    }

    // dpi 0 removes the stage, an index equal to the count adds one; a Y that already differs from X is the
    // mouse's separate-axis setting, and the hub shows one value per stage, so changing X must not flatten it.
    public static List<int[]> WithStage(IList<int[]> stages, int index, int dpi)
    {
        var table = stages.Select(s => (int[])s.Clone()).ToList();
        if (dpi == 0) table.RemoveAt(index);
        else if (index == table.Count) table.Add(new[] { dpi, dpi });
        else table[index] = new[] { dpi, table[index][1] == table[index][0] ? dpi : table[index][1] };
        return table;
    }

    public static string SleepLabel(int seconds)
    {
        if (seconds == 0) return "Never";
        if (seconds % 60 != 0) return seconds + " seconds";
        return seconds == 60 ? "1 minute" : seconds / 60 + " minutes";
    }
}

sealed class WlmouseClient : IDisposable
{
    readonly Func<byte[], byte[]> transfer;
    readonly Action<int> sleep;
    readonly IDisposable port;
    int product;
    public readonly MouseStatus Last = new MouseStatus();

    public WlmouseClient(Func<byte[], byte[]> transfer, Action<int> sleep, int product, IDisposable port)
    {
        this.transfer = transfer;
        this.sleep = sleep;
        this.product = product;
        this.port = port;
        Last.Name = Wlmouse.ProductName(product);
        Last.Wireless = Wlmouse.IsWireless(product);
        Last.PollingRates = Wlmouse.RatesFor(product);
    }

    public void Dispose()
    {
        if (port != null) port.Dispose();
    }

    public byte[] Request(MouseRequest request)
    {
        var packet = Wlmouse.Encode(request);
        for (int attempt = 0; attempt < request.Attempts; attempt++)
        {
            bool unsupported;
            var payload = Wlmouse.Payload(transfer(packet), request, out unsupported);
            if (unsupported) throw new MouseException(Describe(request, "is not supported by this mouse"), false, true);
            if (payload != null) return payload;
            sleep(attempt < Wlmouse.QuickAttempts ? Wlmouse.ReplyDelayMs : Wlmouse.WakeDelayMs);
        }
        throw new MouseException(Describe(request, "got no answer, the mouse may be asleep or out of range"), true, false);
    }

    static string Describe(MouseRequest request, string problem)
    {
        return string.Format("Page 0x{0:x2} command 0x{1:x2} {2}.", request.Page, request.Command, problem);
    }

    // Not every model has every control: some answer unsupported, others never answer at all,
    // so a read that fails once is skipped from then on instead of costing seconds of retries each time.
    readonly HashSet<int> missing = new HashSet<int>();

    byte[] Optional(MouseRequest request)
    {
        int key = request.Target << 16 | request.Page << 8 | request.Command;
        if (missing.Contains(key)) return null;
        try { return Request(request); }
        catch (MouseException)
        {
            missing.Add(key);
            return null;
        }
    }

    bool? OptionalFlag(Wlmouse.Flag flag, int profile)
    {
        var reply = Optional(Wlmouse.FlagRead(flag, profile));
        return reply == null || reply.Length < 2 ? (bool?)null : reply[1] == 1;
    }

    public int ReadBattery()
    {
        var reply = Request(Wlmouse.BatteryRead);
        if (reply.Length >= 2 && reply[1] <= 100)
        {
            Last.Battery = reply[1];
            Last.Charging = reply[0] == 1;
        }
        return Last.Battery;
    }

    // Profile commands must address the profile the mouse is running: a write to another slot is silently ignored.
    int CurrentProfile()
    {
        var reply = Request(Wlmouse.ProfileRead);
        Last.Profile = Math.Max(1, reply.Length > 0 ? (int)reply[0] : 1);
        return Last.Profile;
    }

    public MouseStatus ReadStatus()
    {
        var firmware = Request(Wlmouse.FirmwareRead);
        Last.Firmware = Wlmouse.DecodeFirmware(firmware) ?? "";
        if (Last.Wireless) Last.DongleFirmware = Wlmouse.DecodeFirmware(Optional(Wlmouse.DongleFirmwareRead));
        ReadBattery();
        int profile;
        try { profile = CurrentProfile(); }
        catch (MouseException e) { if (e.NoAnswer) throw; profile = Last.Profile = 1; }
        Last.Sleep = Wlmouse.DecodeSleep(Optional(Wlmouse.SleepRead(profile)));
        var debounce = Optional(Wlmouse.DebounceRead(profile));
        Last.Debounce = debounce != null && debounce.Length >= 2 ? debounce[1] : -1;
        Last.Stages = Wlmouse.DecodeStages(Request(Wlmouse.StagesRead(profile)));
        if (Last.Stages.Count == 0) throw new MouseException("The mouse did not report any DPI stages.", false, false);
        Last.ActiveStage = Wlmouse.StageIndex(Request(Wlmouse.ActiveStageRead(profile))[1], Last.Stages.Count);
        Last.PollingHz = Wlmouse.DecodePolling(Request(Wlmouse.PollingRead(profile))[1]);
        Last.LiftOff = Wlmouse.DecodeLiftOff(Request(Wlmouse.LiftOffRead(profile))[1]);
        Last.AngleSnapping = OptionalFlag(Wlmouse.AngleSnapping, profile);
        Last.MotionSync = OptionalFlag(Wlmouse.MotionSync, profile);
        Last.Ripple = OptionalFlag(Wlmouse.Ripple, profile);
        Last.HighSpeed = OptionalFlag(Wlmouse.HighSpeed, profile);
        Last.Turbo = OptionalFlag(Wlmouse.Turbo, profile);
        var angle = Optional(Wlmouse.AngleRead(profile));
        Last.Angle = angle != null && angle.Length >= 2 ? Wlmouse.DecodeAngle(angle[1]) : (int?)null;
        Last.ButtonCombos = OptionalFlag(Wlmouse.ButtonCombos, profile);
        // The shared 1K receiver enumerates under one product ID whatever it is paired with; this names the mouse.
        if (Last.Wireless)
        {
            var paired = Optional(Wlmouse.PairedProductRead);
            int id = paired != null && paired.Length >= 6 ? paired[4] << 8 | paired[5] : 0;
            if (Wlmouse.KnownProduct(id)) Last.Name = Wlmouse.ProductName(id);
        }
        return Last.Copy();
    }

    static MouseException Kept(string format, params object[] values)
    {
        return new MouseException(string.Format(format, values), false, false);
    }

    public void SetPolling(int hz)
    {
        if (!Last.PollingRates.Contains(hz)) throw Kept("This mouse does not support {0} Hz.", hz);
        int profile = CurrentProfile();
        Request(Wlmouse.PollingWrite(profile, hz));
        int confirmed = Wlmouse.DecodePolling(Request(Wlmouse.PollingRead(profile))[1]);
        if (confirmed != hz) throw Kept("The mouse kept {0} Hz instead of {1} Hz.", confirmed, hz);
        Last.PollingHz = confirmed;
    }

    public void SetLiftOff(string name)
    {
        if (Array.IndexOf(Wlmouse.LiftOffNames, name) < 0) throw Kept("This mouse has no {0} lift-off distance.", name);
        int profile = CurrentProfile();
        Request(Wlmouse.LiftOffWrite(profile, name));
        string confirmed = Wlmouse.DecodeLiftOff(Request(Wlmouse.LiftOffRead(profile))[1]);
        if (confirmed != name) throw Kept("The mouse kept a {0} lift-off distance instead of {1}.", (confirmed ?? "unknown").ToLower(), name.ToLower());
        Last.LiftOff = confirmed;
    }

    public void SetFlag(Wlmouse.Flag flag, bool on)
    {
        int profile = CurrentProfile();
        Request(Wlmouse.FlagWrite(flag, profile, on));
        bool confirmed = Request(Wlmouse.FlagRead(flag, profile))[1] == 1;
        if (confirmed != on) throw Kept("The mouse left {0} {1}.", flag.Label, confirmed ? "on" : "off");
        if (flag == Wlmouse.MotionSync) Last.MotionSync = confirmed;
        else if (flag == Wlmouse.AngleSnapping) Last.AngleSnapping = confirmed;
        else if (flag == Wlmouse.Ripple) Last.Ripple = confirmed;
        else if (flag == Wlmouse.HighSpeed)
        {
            Last.HighSpeed = confirmed;
            // Turning high-speed mode off can take turbo with it.
            if (Last.Turbo != null) Last.Turbo = Request(Wlmouse.FlagRead(Wlmouse.Turbo, profile))[1] == 1;
        }
        else if (flag == Wlmouse.Turbo) Last.Turbo = confirmed;
        else Last.ButtonCombos = confirmed;
    }

    public void SetDebounce(int ms)
    {
        if (ms < 0 || ms > Wlmouse.DebounceMax) throw Kept("Debounce must be between 0 and {0} ms.", Wlmouse.DebounceMax);
        int profile = CurrentProfile();
        Request(Wlmouse.DebounceWrite(profile, ms));
        int confirmed = Request(Wlmouse.DebounceRead(profile))[1];
        if (confirmed != ms) throw Kept("The mouse kept {0} ms of debounce instead of {1} ms.", confirmed, ms);
        Last.Debounce = confirmed;
    }

    public void SetSleep(int seconds)
    {
        if (seconds <= 0 || seconds > Wlmouse.SleepNever) throw Kept("The sleep time must be between 1 and {0} seconds.", Wlmouse.SleepNever);
        int profile = CurrentProfile();
        Request(Wlmouse.SleepWrite(profile, seconds));
        var reply = Request(Wlmouse.SleepRead(profile));
        int confirmed = reply.Length >= 3 ? reply[1] << 8 | reply[2] : -1;
        if (confirmed != seconds) throw Kept("The mouse kept a {0} second sleep time instead of {1} seconds.", confirmed, seconds);
        Last.Sleep = Wlmouse.DecodeSleep(reply);
    }

    public void SetAngle(int degrees)
    {
        if (Math.Abs(degrees) > Wlmouse.AngleLimit) throw Kept("The sensor angle must be between -{0} and {0} degrees.", Wlmouse.AngleLimit);
        int profile = CurrentProfile();
        Request(Wlmouse.AngleWrite(profile, degrees));
        int confirmed = Wlmouse.DecodeAngle(Request(Wlmouse.AngleRead(profile))[1]);
        if (confirmed != degrees) throw Kept("The mouse kept a {0}° sensor angle instead of {1}°.", confirmed, degrees);
        Last.Angle = confirmed;
    }

    public void SetActiveStage(int stage)
    {
        int profile = CurrentProfile();
        var stages = Wlmouse.DecodeStages(Request(Wlmouse.StagesRead(profile)));
        if (stage < 0 || stage >= stages.Count) throw Kept("This mouse has no DPI stage {0}.", stage + 1);
        Request(Wlmouse.ActiveStageWrite(profile, stage));
        int confirmed = Wlmouse.StageIndex(Request(Wlmouse.ActiveStageRead(profile))[1], stages.Count);
        if (confirmed != stage) throw Kept("The mouse stayed on DPI stage {0} instead of {1}.", confirmed + 1, stage + 1);
        Last.Stages = stages;
        Last.ActiveStage = confirmed;
    }

    // The whole table is the unit of change, so a write queued while the mouse sleeps never mixes with an older table.
    public void SetStages(IList<int[]> stages)
    {
        if (stages.Count < 1 || stages.Count > Wlmouse.StageMax) throw Kept("This mouse holds between 1 and {0} DPI stages.", Wlmouse.StageMax);
        var bad = stages.SelectMany(s => s).FirstOrDefault(dpi => !Wlmouse.ValidDpi(dpi));
        if (bad != 0) throw Kept("{0} is not a supported DPI value.", bad);
        int profile = CurrentProfile();
        Request(Wlmouse.StagesWrite(profile, stages));
        var confirmed = Wlmouse.DecodeStages(Request(Wlmouse.StagesRead(profile)));
        if (Wlmouse.StagesText(confirmed) != Wlmouse.StagesText(stages))
            throw Kept("The mouse kept the DPI stages {0} instead of {1}.", Wlmouse.StagesText(confirmed), Wlmouse.StagesText(stages));
        Last.Stages = confirmed;
        Last.ActiveStage = Wlmouse.StageIndex(Request(Wlmouse.ActiveStageRead(profile))[1], confirmed.Count);
    }
}

sealed class HidPort : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct InterfaceData { public int size; public Guid classGuid; public int flags; public IntPtr reserved; }

    [StructLayout(LayoutKind.Sequential)]
    struct HidCaps
    {
        public ushort usage, usagePage, inputLength, outputLength, featureLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] reserved;
        public ushort linkNodes, inputButtonCaps, inputValueCaps, inputDataIndices, outputButtonCaps, outputValueCaps,
            outputDataIndices, featureButtonCaps, featureValueCaps, featureDataIndices;
    }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr data);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);
    [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle device, byte[] report, int length);
    [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle device, byte[] report, int length);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, int flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, int index, ref InterfaceData data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, int size, out int required, IntPtr info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    const string WlmouseVendor = "vid_36a7";
    readonly SafeFileHandle device;
    readonly int length;
    public readonly int Product;

    HidPort(SafeFileHandle device, int length, int product)
    {
        this.device = device;
        this.length = length;
        Product = product;
    }

    public void Dispose()
    {
        device.Dispose();
    }

    static IEnumerable<string> HidPaths()
    {
        Guid guid;
        HidD_GetHidGuid(out guid);
        IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
        try
        {
            var data = new InterfaceData { size = Marshal.SizeOf(typeof(InterfaceData)) };
            for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
            {
                int required;
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out required, IntPtr.Zero);
                IntPtr detail = Marshal.AllocHGlobal(required);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(set, ref data, detail, required, out required, IntPtr.Zero))
                        yield return Marshal.PtrToStringUni(detail + 4);
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    public static int ProductOf(string path)
    {
        var match = Regex.Match(path, "pid_([0-9a-f]{4})", RegexOptions.IgnoreCase);
        return match.Success ? Convert.ToInt32(match.Groups[1].Value, 16) : 0;
    }

    // WLmouse configuration interfaces: vendor usage page with a full-size feature report.
    public static IEnumerable<HidPort> Candidates()
    {
        foreach (var path in HidPaths().Where(p => p.IndexOf(WlmouseVendor, StringComparison.OrdinalIgnoreCase) >= 0).ToList())
        {
            int product = ProductOf(path);
            if (product == Wlmouse.Beast4k) continue;
            var device = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (device.IsInvalid) { device.Dispose(); continue; }
            IntPtr preparsed;
            var caps = new HidCaps();
            if (HidD_GetPreparsedData(device, out preparsed))
            {
                HidP_GetCaps(preparsed, out caps);
                HidD_FreePreparsedData(preparsed);
            }
            if (caps.usagePage != 0xFFFF || caps.featureLength < Wlmouse.PacketLength) { device.Dispose(); continue; }
            yield return new HidPort(device, caps.featureLength, product);
        }
    }

    public byte[] Transfer(byte[] packet)
    {
        var request = new byte[length];
        Array.Copy(packet, 0, request, length - packet.Length >= 1 ? 1 : 0, Math.Min(packet.Length, length - 1));
        if (!HidD_SetFeature(device, request, request.Length)) return null;
        // The receiver relays the request to the mouse, so the answer takes a moment.
        Thread.Sleep(Wlmouse.ReplyDelayMs);
        var reply = new byte[length];
        return HidD_GetFeature(device, reply, reply.Length) ? reply : null;
    }

    // A receiver whose mouse sleeps is still found, it just doesn't answer yet.
    public static WlmouseClient Connect(out bool found)
    {
        found = false;
        foreach (var port in Candidates())
        {
            found = true;
            var client = new WlmouseClient(port.Transfer, Thread.Sleep, port.Product, port);
            try
            {
                client.ReadBattery();
                return client;
            }
            catch (MouseException) { client.Dispose(); }
        }
        return null;
    }
}
