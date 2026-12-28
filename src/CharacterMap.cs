using System.Globalization;

namespace AltGrAccents;

/// <summary>The settings file: which characters each key offers, plus the two timings.</summary>
sealed class CharacterMap
{
    readonly Dictionary<char, string[]> _entries = [];
    readonly Dictionary<IntPtr, Dictionary<(uint Vk, bool Shift), string[]>> _byLayout = [];

    public int HoldMs { get; private set; } = 400;
    public int DismissAfterSeconds { get; private set; } = 10;
    public List<string> Problems { get; } = [];

    /// <summary>Finds where a character lives on a keyboard layout: key code, and shift state in the high byte.</summary>
    public delegate short KeyFinder(char c, IntPtr layout);

    public static CharacterMap Parse(string text)
    {
        var map = new CharacterMap();
        int number = 0;
        foreach (string raw in text.Split('\n'))
        {
            number++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//")) continue;

            // The key itself can be "=", so look for the separator after the first character.
            int eq = line.IndexOf('=', 1);
            if (eq < 0) { map.Problems.Add($"Line {number}: there is no \"=\"."); continue; }
            string name = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();

            if (name.Length == 1)
            {
                string[] items = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (items.Length > 0) map._entries[name[0]] = items;
            }
            else if (name.Equals("HoldMilliseconds", StringComparison.OrdinalIgnoreCase))
                map.HoldMs = map.Number(value, 150, 3000, map.HoldMs, number);
            else if (name.Equals("DismissAfterSeconds", StringComparison.OrdinalIgnoreCase))
                map.DismissAfterSeconds = map.Number(value, 2, 60, map.DismissAfterSeconds, number);
            else map.Problems.Add($"Line {number}: \"{name}\" is not a single key or a known setting.");
        }

        // Capitals follow the small letters unless the file spells them out.
        foreach (var (key, items) in map._entries.ToArray())
        {
            char upper = char.ToUpperInvariant(key);
            if (upper != key && !map._entries.ContainsKey(upper))
                map._entries[upper] = [.. items.Select(i => i.ToUpperInvariant()).Distinct()];
        }
        return map;
    }

    int Number(string value, int min, int max, int fallback, int line)
    {
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= min && n <= max) return n;
        Problems.Add($"Line {line}: expected a whole number from {min} to {max}.");
        return fallback;
    }

    public string[]? Lookup(uint vk, bool shift, bool capsLock, IntPtr layout, KeyFinder findKey)
    {
        if (!_byLayout.TryGetValue(layout, out var keys))
        {
            keys = [];
            foreach (var (c, items) in _entries)
            {
                short found = findKey(c, layout);
                int state = (found >> 8) & 0xFF;
                if (found == -1 || state > 1) continue; // Not on this keyboard, or already needs Alt Gr itself.
                keys.TryAdd(((uint)(found & 0xFF), state == 1), items);
            }
            _byLayout[layout] = keys;
        }
        bool isLetter = vk is >= 0x41 and <= 0x5A;
        return keys.GetValueOrDefault((vk, isLetter ? shift ^ capsLock : shift));
    }
}
