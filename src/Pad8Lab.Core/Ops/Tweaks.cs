namespace Pad8Lab.Core.Ops;

/// <summary>Recipes kept in the code but never offered or shown by the app.</summary>
public static class Tweaks
{
    public static readonly IReadOnlySet<string> Hidden = new HashSet<string> { "ble_interval", "battery_table", "ota_block" };

    /// <summary>Installed with every choice, as the toolkit does: the battery level from a measured discharge. (The 12.5 ms
    /// connection request, ble_interval, comes with every install as the profile's implicit tweak.)</summary>
    public static readonly IReadOnlyList<string> Always = new[] { "battery_table" };

    /// <summary>The Home ring level installed alongside a choice that needs its code.</summary>
    public const string RingBase = "ring_normal";

    /// <summary>Installed with the Home ring's code, where its handler lives: Bluetooth firmware updates closed.</summary>
    public const string WithRing = "ota_block";

    /// <summary>The keys of the ticked choices as recipes: both parts of Fixes are the recipe fixes, and the closed Bluetooth
    /// update comes with the Home ring's code.</summary>
    public static IReadOnlyList<string> Resolve(IEnumerable<string> picked)
    {
        var keys = picked.Distinct(StringComparer.Ordinal).ToList();
        if (keys.Contains("idle_sticks") && keys.Contains("idle_reconnect"))
        {
            keys[keys.IndexOf("idle_sticks")] = "fixes";
            keys.Remove("idle_reconnect");
        }
        if (keys.Contains(RingBase) && !keys.Contains(WithRing))
            keys.Add(WithRing);
        return keys;
    }

    /// <summary>The choices the setup offers, in the order the window shows them.</summary>
    public static readonly IReadOnlyList<Choice> Choices = new[]
    {
        new Choice("XInput + rumble", "Bluetooth Xbox mode; pair the controller again after installing.",
            new[] { "bt_xbox", "bt_rumble" }, NeedsRing: false, DefaultOn: true, Group: "bt_mode"),
        new Choice("SInput + rumble (experimental)",
            "Bluetooth SInput mode for SDL games and Steam. Steam sometimes falls back to a generic mapping after a reconnect. Pair again after installing.",
            new[] { "bt_sinput" }, NeedsRing: false, DefaultOn: false, Group: "bt_mode", Experimental: true),
        new Choice("Finer stick movement", "Improves stick precision with smaller input steps.",
            new[] { "stick_precision" }, NeedsRing: true, DefaultOn: false),
        new Choice("Home hold time",
            "How long Home must be held to turn off (1.0-6.3 s), and other input restarting it. Set below; works in every mode.",
            new[] { "settings", "home_hold" }, NeedsRing: true, DefaultOn: false),
        new Choice("Sticks keep it awake",
            "Stick-only play no longer turns it off after 15 min. Resting on its sticks keeps it on too.",
            new[] { "idle_sticks" }, NeedsRing: true, DefaultOn: false),
        new Choice("Faster reconnect",
            "A dropped connection searches its full time; unplugging in the Bluetooth position reconnects at once.",
            new[] { "idle_reconnect" }, NeedsRing: true, DefaultOn: false),
        new Choice("Xbox 360 controller over cable",
            "By cable it is an Xbox 360 controller (045e:028e), which macOS and older games know; Windows works either way.",
            new[] { "cable_360" }, NeedsRing: false, DefaultOn: false),
        new Choice("Battery alerts",
            "The Home ring blinks while charging and at 6 %; short buzzes when charging starts and ends, and at 1 %.",
            new[] { "battery_alerts" }, NeedsRing: true, DefaultOn: false),
    };

    /// <summary>The keys worth naming in the log, without the ones the app keeps quiet.</summary>
    public static IReadOnlyList<string> Shown(IEnumerable<string> keys) =>
        keys.Where(k => !Hidden.Contains(k)).ToList();
}

/// <summary>One tweak choice: the keys it installs and whether it needs the Home ring code.</summary>
/// <remarks>Choices of one group exclude each other: ticking one unticks the others.</remarks>
/// <param name="Experimental">Shown only once "Show experimental choices" is ticked.</param>
public sealed record Choice(string Title, string Hint, IReadOnlyList<string> Keys, bool NeedsRing, bool DefaultOn,
    string? Group = null, bool Experimental = false);
