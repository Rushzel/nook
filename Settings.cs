using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// "key = value" lines in %APPDATA%\Nook\settings.txt, so a person can still read and fix the file by hand.
static class Settings
{
    public static readonly string Folder = Environment.ExpandEnvironmentVariables(@"%APPDATA%\Nook");
    static readonly string SettingsFile = Path.Combine(Folder, "settings.txt");
    static Dictionary<string, string> values;

    public static Dictionary<string, string> Parse(IEnumerable<string> lines)
    {
        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            int equals = line.IndexOf('=');
            if (equals <= 0) continue;
            parsed[line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
        }
        return parsed;
    }

    public static IEnumerable<string> Lines(Dictionary<string, string> table)
    {
        return table.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => p.Key + " = " + p.Value);
    }

    static Dictionary<string, string> Values()
    {
        if (values != null) return values;
        try { values = Parse(File.Exists(SettingsFile) ? File.ReadAllLines(SettingsFile) : new string[0]); }
        catch (IOException) { values = Parse(new string[0]); }
        catch (UnauthorizedAccessException) { values = Parse(new string[0]); }
        return values;
    }

    public static int Number(string key, int fallback)
    {
        string text;
        int number;
        return Values().TryGetValue(key, out text) && int.TryParse(text, out number) ? number : fallback;
    }

    public static bool On(string key, bool fallback)
    {
        string text;
        if (!Values().TryGetValue(key, out text)) return fallback;
        return text.Equals("on", StringComparison.OrdinalIgnoreCase) ? true : text.Equals("off", StringComparison.OrdinalIgnoreCase) ? false : fallback;
    }

    public static void Set(string key, int number)
    {
        Save(key, number.ToString());
    }

    public static void Set(string key, bool on)
    {
        Save(key, on ? "on" : "off");
    }

    static void Save(string key, string text)
    {
        Values()[key] = text;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(SettingsFile, Lines(values));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
