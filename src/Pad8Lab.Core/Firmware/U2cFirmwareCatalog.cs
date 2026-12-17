using System.Text;

namespace Pad8Lab.Core.Firmware;

/// <summary>The Ultimate 2C tweak table for firmware 1.09: hash-checked edits over stock bank A.</summary>
public sealed class U2cFirmwareCatalog : IFirmwareCatalog
{
    private static readonly byte[] Name = "8BitDo Ultimate 2C (X/S)"u8.ToArray();
    private static readonly byte[] OldName = "8BitDo Ultimate 2C (One)"u8.ToArray();
    private const int OldNameLength = 27;

    private static readonly (int Start, int End) PackerSlot = (0xB908, 0xBAD4);

    private static readonly (string Key, string Title, int Level)[] RingLevels =
    {
        ("ring_off", "Home ring: off", 0),
        ("ring_0_1", "Home ring: 0.1 %", 1),
        ("ring_1", "Home ring: 1 %", 10),
        ("ring_5", "Home ring: 5 %", 50),
        ("ring_25", "Home ring: 25 %", 250),
        ("ring_normal", "Home ring: normal", 0xFFFF),
    };

    private static readonly (string Key, string Title, int Level)[] OldRingLevels = RingLevels[..5];

    private static readonly string[] RingOrderLevels =
        { "ring_normal", "ring_25", "ring_5", "ring_1", "ring_0_1", "ring_off" };

    private static readonly (int Start, int End) RingCode = (0x18400, 0x18FF0);
    private const int AlertsFlag = 0x18FF0;
    private const int SettingsFlag = 0x18FF1;
    private const int RestFlag = 0x18FF2;
    private const int StickThreshold = 14;

    // SInput over Bluetooth (bt_sinput), as the toolkit's recipes.py
    private static readonly byte[] SinputName = "8BitDo Ultimate 2C (SInput)"u8.ToArray();   // as long as 8BitDo's
    private const int SinputWrite = 0xBA6C;                                   // sinput_write, after pack_sinput in the slot
    private const int SinputTables = 0x182D8;                                 // its tables, after the SInput Report Map
    private static readonly (int Start, int End) SinputRx = (0x731C, 0x7378); // dead RAM code: the L2CAP reassembly buffer

    private static readonly (Dictionary<string, Recipe> Map, string[] Order) Table = Make();

    private readonly FlashLayout _layout;
    private readonly string _stockSha256;

    public U2cFirmwareCatalog(FlashLayout layout, string stockSha256)
    {
        _layout = layout;
        _stockSha256 = stockSha256;
    }

    public IReadOnlyDictionary<string, Recipe> All => Table.Map;
    public IReadOnlyList<string> Order => Table.Order;
    public IReadOnlyList<string> RingOrder => RingOrderLevels;

    // the tweak table, in the order edits are applied
    private static (Dictionary<string, Recipe> Map, string[] Order) Make()
    {
        var pad = new byte[OldNameLength - Name.Length];
        var slot = PackerSlot.End - PackerSlot.Start;
        var list = new List<Recipe>
        {
            new("bt_xbox", "Xbox Series X|S controller over Bluetooth", Array.Empty<string>(), new[]
            {
                Edit(PackerSlot.Start, Blob("packer.bin").Pad(slot)),
                Edit(0x18274, Blob("report-map.bin")),
                Edit(0x18390, Blob("noop.bin"), supersededBy: "bt_rumble"),
                Edit(0x177A0, U32((uint)Blob("report-map.bin").Length)),
                Edit(0x177A8, U32(0x18274)),
                Edit(0x17764, U32(0x18391)),
                Edit(0x173C0, Convert.FromHexString("025e04130b0905")),
                Edit(0x18098, Convert.FromHexString("0302")),
                Edit(0x172C0, Convert.FromHexString("c403")),
                Named(0x172DC, BtName, XboxName, accepts: new[] { Join(OldName, pad) }),   // GATT device name
                Named(0x17488, NameLength, XboxName),                                     // ... and its length
                Named(0x17254, ScanName, XboxName,                                         // scan response name
                    accepts: new[] { Join(new[] { (byte)(OldName.Length + 1), (byte)9 }, OldName, pad) }),
                Named(0xA214, ScanLength, XboxName),                                       // scan response length immediate
            }, Group: "bt_mode", Name: BluetoothName(XboxName)),
            // SInput (2e8a:10c6) over Bluetooth for SDL's SInput driver; experimental: Steam's bundled SDL (Oct 2026) still falls
            // back to a generic mapping on some reconnects.
            // The same regions as bt_xbox where both write, so the two are one group; rumble comes with it.
            new("bt_sinput", "SInput gamepad over Bluetooth (experimental)", Array.Empty<string>(), new[]
            {
                Edit(PackerSlot.Start, Blob("sinput.bin").Pad(slot)),
                Edit(0x18274, Join(Blob("sinput-map.bin").Pad(SinputTables - 0x18274), Blob("sinputdata.bin"))
                    .Pad(Blob("report-map.bin").Length)),
                Edit(0x177A0, U32((uint)Blob("sinput-map.bin").Length)),
                Edit(0x177A8, U32(0x18274)),
                Edit(0x17764, U32(SinputWrite | 1)),
                Edit(0x173C0, Convert.FromHexString("028a2ec6100100")),   // PnP ID: USB-IF, 2e8a:10c6, v0001
                Edit(0x18098, Convert.FromHexString("0302")),
                Edit(0x172C0, Convert.FromHexString("c403")),
                Named(0x172DC, BtName, SinputDefault),       // GATT device name ...
                Named(0x17488, NameLength, SinputDefault),   // ... and its length (stock's for the default name)
                Named(0x17254, ScanName, SinputDefault),     // scan response name
                Named(0xA214, ScanLength, SinputDefault),    // scan response length immediate (stock's too)
                Edit(0x181A4, U16(72)),                                   // ATT MTU accepted: 72, not 23
                Edit(0xA17A, new byte[] { 0x50, 0xA1 }),                  // L2CAP reassembly buffer: 80 bytes ...
                Edit(0xA264, U32((uint)(0x840000 + SinputRx.Start - 0x6000))),   // ... at RAM 0x84131c
                Edit(SinputRx.Start, new byte[SinputRx.End - SinputRx.Start]),
            }, Group: "bt_mode", Name: BluetoothName(SinputDefault)),
            new("bt_rumble", "Rumble over Bluetooth", new[] { "bt_xbox" }, new[]
            {
                Edit(0x18390, Blob("rumble.bin").Pad(0x70),
                    accepts: new[] { Blob("rumble02.bin").Pad(0x70), Blob("rumble03.bin").Pad(0x70) }),
            }),
            new("cable_360", "Xbox 360 controller over cable", Array.Empty<string>(), new[]
            {
                Edit(0x17994, Convert.FromHexString("ffffff")),
                Edit(0x17998, Convert.FromHexString("5e048e02")),
            }),
            new("dim_leds", "Dimmer LEDs", Array.Empty<string>(), new[]
            {
                Edit(0x7738, Blob("led.bin")),
                Edit(0xA43C, Blob("hook.bin")),
            }),
        };

        foreach (var (form, at) in new[] { ("", ""), ("03", "@0.3") })
        {
            foreach (var (key, title, level) in RingLevels)
            {
                list.Add(new Recipe(key + at, title, Array.Empty<string>(), new[]
                {
                    Edit(0xA3FA, new byte[] { 0 }),
                    Edit(0xD4F0, Blob($"ringhook{form}.bin")),
                    // the vendor commands reach ring_vendor, since the toolkit's 1.2 through the battery command
                    Edit(0xF83C, Blob($"vhooka{form}.bin"), accepts: form.Length == 0 ? new[] { Blob("vhooka10.bin") } : null),
                    Edit(0xF842, Blob($"vhookb{form}.bin"), accepts: form.Length == 0 ? new[] { Blob("vhookb10.bin") } : null),
                    Edit(0xA484, Blob($"pollhook{form}.bin"), supersededBy: "cpu_rest"),
                    Edit(0x7640, new byte[0x90]),
                    Edit(0x76D0, U16((ushort)level)),
                    // accepted as the current form: the toolkit's 1.0-1.1.1 (what this app installed up to now), 1.2 beta and 1.3.1
                    Edit(RingCode.Start, Blob($"ringtail{form}.bin").Pad(RingCode.End - RingCode.Start, 0xFF),
                        accepts: form.Length == 0
                            ? new[] { "ringtail10.bin", "ringtail12b.bin", "ringtail131.bin" }
                                .Select(b => Blob(b).Pad(RingCode.End - RingCode.Start, 0xFF)).ToArray()
                            : null),
                }, Group: "ring", EarlierFormOf: form.Length == 0 ? null : key));
            }
        }

        foreach (var (key, title, level) in OldRingLevels)
        {
            list.Add(new Recipe($"{key}@0.2", title, Array.Empty<string>(), new[]
            {
                Edit(0xA3FA, new byte[] { 0 }),
                Edit(0xD4F0, Blob("ringhook02.bin")),
                Edit(0x7640, Blob("ring02.bin").Pad(0x90)),
                Edit(0x76D0, U16((ushort)level)),
            }, Group: "ring", EarlierFormOf: key));
        }

        list.Add(new Recipe("battery_alerts", "Battery alerts", Array.Empty<string>(), new[]
        {
            Edit(AlertsFlag, new byte[] { 1 }),
        }, RequiresGroup: "ring"));

        list.Add(new Recipe("settings", "Controller settings", Array.Empty<string>(), new[]
        {
            Edit(0xDCE6, Blob("hgamea.bin")),
            Edit(0xEAF4, Blob("hgameb.bin")),
            Edit(0xA0F8, Blob("hbuzza.bin")),
            Edit(0xDAA8, Blob("hbuzzb.bin")),
            Edit(0xD1C8, Blob("hidle.bin")),
            Edit(0x6A90, Blob("hstickl.bin")),
            Edit(0x6ABC, Blob("hstickr.bin")),
            Edit(0xC910, Blob("hscan.bin")),
            Edit(0x7210, Blob("sram.bin").Pad(0xC0)),
            Edit(SettingsFlag, new byte[] { 1 }),
        }, RequiresGroup: "ring"));

        // the Home hold time and its restart by other input, chosen at install: one byte of home_task, the immediate of its
        // first instruction (tmovs r4, #cfg), so it works in every mode without a settings step; as the toolkit's
        var home = Blob("home.bin");
        list.Add(new Recipe("home_hold", "Home hold time", new[] { "settings" }, new[]
        {
            Edit(0xA478, Blob("hhome.bin")),    // the main loop's 100 ms call to the Home hold check, now home_task
            Edit(0x7764, home[..(HomeCfg - 0x7764)]),   // home_task, run from RAM at 0x1764 (dead RAM code after main_tick)
            Named(HomeCfg, HomeHoldByte, HomeStock),
            Edit(HomeCfg + 1, home[(HomeCfg + 1 - 0x7764)..]),
        }, RequiresGroup: "ring", Name: new NameSlot("Home hold", HomeStock, 14, HomeCfg, 1, ReadHomeHold)));

        // Fixes, both parts or one (group "idle": the main loop's idle call has one entry per choice); the closed Bluetooth
        // update, which Fixes had before, comes with every Home ring install as ota_block
        list.Add(new Recipe("fixes", "Fixes", Array.Empty<string>(), new[]
        {
            Edit(0xA480, Blob("hidletask.bin"), accepts: new[] { Blob("hidletask131.bin") }),
            Edit(0xEA88, Blob("hunplug.bin")),
        }, Group: "idle", RequiresGroup: "ring"));
        list.Add(new Recipe("idle_sticks", "Sticks keep it awake", Array.Empty<string>(), new[]
        {
            Edit(0xA480, Blob("hidlesticks.bin")),
        }, Group: "idle", RequiresGroup: "ring"));
        list.Add(new Recipe("idle_reconnect", "Faster reconnect", Array.Empty<string>(), new[]
        {
            Edit(0xA480, Blob("hidlereconnect.bin")),
            Edit(0xEA88, Blob("hunplug.bin")),
        }, Group: "idle", RequiresGroup: "ring"));
        list.Add(new Recipe("ota_block", "Bluetooth firmware updates closed", Array.Empty<string>(), new[]
        {
            Edit(0x178CC, Blob("hota.bin")),
        }, RequiresGroup: "ring"));

        list.Add(new Recipe("stick_precision", "Finer stick movement", Array.Empty<string>(), new[]
        {
            Edit(0xB1F2, new[] { (byte)StickThreshold }),
            Edit(0xB208, new[] { (byte)StickThreshold }),
            Edit(0xB220, new[] { (byte)StickThreshold }),
            Edit(0xB238, new[] { (byte)StickThreshold }),
            Edit(0xA2DC, Blob("hsweep.bin")),
        }, RequiresGroup: "ring"));

        list.Add(new Recipe("cpu_rest", "Processor rest between radio events", Array.Empty<string>(), new[]
        {
            Edit(0xA484, Blob("resthook.bin")),
            Edit(0x6020, Blob("wdog.bin").Pad(0x94)),
            Edit(0x848C, Blob("stall.bin").Pad(0x74)),
            Edit(0xA4AE, Blob("hstall.bin")),
            Edit(RestFlag, new byte[] { 1 }),
        }, RequiresGroup: "ring"));

        list.Add(new Recipe("ble_interval", "Bluetooth connection request of 12.5 ms", Array.Empty<string>(), new[]
        {
            Edit(0xA0DE, Convert.FromHexString("0aa00aa100a2c8a3")),
        }));

        // the percentage from a measured discharge, in every install as in the toolkit; never shown
        list.Add(new Recipe("battery_table", "Battery level from a measured discharge", Array.Empty<string>(), new[]
        {
            Edit(0x9CEC, Blob("battpct.bin").Pad(0x9D40 - 0x9CEC)),   // battery_pct, in the dead count-leading-zeros and ffs
            Edit(0xB5B6, Blob("hpcta.bin")),                         // 0xb5a8 jumps over stock's linear formula ...
            Edit(0xB5C0, Blob("hpctb.bin")),                         // ... to the call that gives the voltage to battery_pct
            Edit(0xB62C, U32(3300)),                                 // 1 % without smoothing only below 3300 mV
        }));

        list.Add(new Recipe("fast_scan", "Faster button reading", Array.Empty<string>(), new[]
        {
            Edit(0xD288, U32(40000)),
            Edit(0xC8E2, Convert.FromHexString("13aa")),
            Edit(0xC8E6, Convert.FromHexString("14a2")),
            Edit(0xC640, Convert.FromHexString("0bae")),
        }));

        return (list.ToDictionary(r => r.Key, StringComparer.Ordinal), list.Select(r => r.Key).ToArray());
    }

    // the Bluetooth name, as the toolkit writes it: the GATT name and the scan response's copy, padded to the 27 bytes of
    // the stock slot, and the two lengths that go with it
    private static string XboxName => Encoding.ASCII.GetString(Name);   // properties: the recipe table above is built first
    private static string SinputDefault => Encoding.ASCII.GetString(SinputName);

    private static byte[] BtName(string name) => Encoding.ASCII.GetBytes(name).Pad(OldNameLength);
    private static byte[] ScanName(string name) => Join(new[] { (byte)(name.Length + 1), (byte)9 }, BtName(name));
    private static byte[] NameLength(string name) => U32((uint)name.Length);
    private static byte[] ScanLength(string name) => new[] { (byte)(name.Length + 2), (byte)0xA1 };

    public const int HomeCfg = 0x7768;   // the immediate of home_task's "tmovs r4, #cfg" (hook.s home_cfg)
    public const string HomeStock = "2.5 s";

    /// <summary>The Home hold choice as home_task's byte: "6.0 s" or "6.0 s, restart", 1.0-6.3 s. Bit 1 restart, bits 2-7 the
    /// hold in tenths; stock's 2.5 s is 0, which home_task reads as stock's time. As the toolkit's home_hold_byte.</summary>
    public static byte[] HomeHoldByte(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text, @"\A(\d)\.(\d) s(, restart)?\z");
        var tenths = m.Success ? (m.Groups[1].Value[0] - '0') * 10 + (m.Groups[2].Value[0] - '0') : 0;
        if (tenths is < 10 or > 63)
            throw new RecipeException($"The Home hold must be 1.0 s to 6.3 s, as \u201c6.0 s\u201d or \u201c6.0 s, restart\u201d, not \u201c{text}\u201d.");
        return new[] { (byte)((tenths == 25 ? 0 : tenths) << 2 | (m.Groups[3].Success ? 2 : 0)) };
    }

    /// <summary>The text for a hold time in tenths and the restart, as the Home card composes it.</summary>
    public static string HomeHoldText(int tenths, bool restart) =>
        $"{tenths / 10}.{tenths % 10} s" + (restart ? ", restart" : "");

    private static string? ReadHomeHold(byte[] region)
    {
        var b = region[0];
        if ((b & 1) != 0 || b >> 2 is > 0 and < 10)   // bit 0 unused; 1-9 never written
            return null;
        var tenths = b >> 2 == 0 ? 25 : b >> 2;
        return HomeHoldText(tenths, (b & 2) != 0);
    }

    private static NameSlot BluetoothName(string @default) =>
        new("Bluetooth name", @default, OldNameLength, 0x172DC, OldNameLength, ReadBtName);

    // the GATT name: the text, then zeros
    private static string? ReadBtName(byte[] region)
    {
        var n = Array.IndexOf(region, (byte)0);
        if (n < 0)
            n = region.Length;
        if (region.Skip(n).Any(b => b != 0))
            return null;
        var text = Encoding.Latin1.GetString(region, 0, n);
        return BluetoothName(text).Valid(text) ? text : null;
    }

    private static Edit Named(int addr, Func<string, byte[]> text, string @default, byte[][]? accepts = null) =>
        new(addr, text(@default), null, accepts ?? Array.Empty<byte[]>(), text);

    private static Edit Edit(int addr, byte[] @new, string? supersededBy = null, byte[][]? accepts = null) =>
        new(addr, @new, supersededBy, accepts ?? Array.Empty<byte[]>());

    private static byte[] Blob(string name) => Blobs.Get(name);

    private static byte[] U16(ushort value) => new[] { (byte)value, (byte)(value >> 8) };

    private static byte[] U32(uint value) =>
        new[] { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) };

    private static byte[] Join(params byte[][] parts)
    {
        var length = parts.Sum(p => p.Length);
        var result = new byte[length];
        var offset = 0;
        foreach (var part in parts)
        {
            Array.Copy(part, 0, result, offset, part.Length);
            offset += part.Length;
        }
        return result;
    }

    /// <summary>The whole app area: a v1.09 payload gets its blank tail.</summary>
    public byte[] Whole(byte[] image)
    {
        if (image.Length != _layout.BankASize)
            return image;
        var whole = new byte[_layout.AppSize];
        Array.Copy(image, whole, image.Length);
        for (var i = _layout.BankASize; i < whole.Length; i++)
            whole[i] = 0xFF;
        return whole;
    }

    /// <summary>The app area with every edit region zeroed: what no recipe touches.</summary>
    public byte[] Masked(byte[] image)
    {
        var output = (byte[])image.Clone();
        foreach (var recipe in All.Values)
        {
            foreach (var edit in recipe.Edits)
            {
                var offset = edit.Addr - _layout.Base;
                Array.Clear(output, offset, edit.Size);
            }
        }
        return output;
    }

    /// <summary>The app area: stock plus the chosen tweaks. Refuses anything but stock, an unknown tweak or a missing dependency.</summary>
    public byte[] Build(byte[] stock, IReadOnlyList<string> keys, IReadOnlyDictionary<string, string>? names = null)
    {
        var chosen = (names ?? new Dictionary<string, string>())
            .Where(pair => pair.Value.Length > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (stock.Length != _layout.BankASize || FirmwareHash.Sha256Hex(stock) != _stockSha256)
            throw new RecipeException("the base image is not stock v1.09 bank A");

        foreach (var key in keys)
        {
            if (!All.TryGetValue(key, out var recipe) || recipe.EarlierFormOf is not null)
                throw new RecipeException($"unknown tweak '{key}'");
            foreach (var need in recipe.Requires)
            {
                if (!keys.Contains(need))
                    throw new RecipeException($"{key} needs {need}");
            }
            if (recipe.RequiresGroup is { } group
                && !keys.Any(other => All[other].Group == group))
                throw new RecipeException($"{key} needs a Home ring level");
        }

        foreach (var (key, text) in chosen)
        {
            if (!All.TryGetValue(key, out var recipe) || recipe.Name is null || !keys.Contains(key))
                throw new RecipeException($"a name for {key}, which isn't being installed or has no name");
            if (!recipe.Name.Valid(text))
                throw new RecipeException($"The {recipe.Name.Label.ToLowerInvariant()} must be 1 to {recipe.Name.MaxLength} characters " +
                                          "of letters, digits, spaces and punctuation, without spaces at either end.");
        }

        var groups = keys.Where(k => All[k].Group is not null).Select(k => All[k].Group!).ToList();
        var dup = groups.GroupBy(g => g, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1)?.Key;
        if (dup is not null)
            throw new RecipeException(dup switch
            {
                "ring" => "choose only one Home ring level",
                "idle" => "choose Fixes or one of its parts, not both",
                _ => "choose only one Bluetooth mode",
            });

        var baseImage = Whole(stock);
        var image = (byte[])baseImage.Clone();
        foreach (var key in Order)   // recipe order: a dependent's edit lands over the one it supersedes
        {
            var recipe = All[key];
            if (!keys.Contains(key))
                continue;
            foreach (var edit in recipe.Edits)
            {
                if (FirmwareHash.Sha256Hex(Region(baseImage, edit)) != StockHashes.Region[(edit.Addr, edit.Size)])
                    throw new RecipeException($"{key}: stock bytes at 0x{edit.Addr:x} are not as expected");
                var bytes = edit.Text is not null && chosen.TryGetValue(key, out var name) ? edit.Text(name) : edit.New;
                Array.Copy(bytes, 0, image, edit.Addr - _layout.Base, edit.Size);
            }
        }
        return image;
    }

    /// <summary>Which tweaks an app area holds, or unknown if any edit region is neither stock nor a tweak's, or the rest differs.
    /// As the toolkit's identify, names included.</summary>
    public FirmwareState Identify(byte[] bankA)
    {
        bankA = Whole(bankA);
        if (bankA.Length != _layout.AppSize || FirmwareHash.Sha256Hex(Masked(bankA)) != StockHashes.Remainder)
            return new FirmwareState(false);

        // each name edit's region -> the name its recipe's slot reads back, if every name edit of the recipe agrees
        var held = new Dictionary<(int, int), string>();
        foreach (var recipe in All.Values)
        {
            if (recipe.Name is not { } slot)
                continue;
            var region = new byte[slot.AtSize];
            Array.Copy(bankA, slot.At - _layout.Base, region, 0, slot.AtSize);
            var text = slot.Read(region);
            var texts = recipe.Edits.Where(e => e.Text is not null).ToList();
            if (text is null || !texts.All(e => Region(bankA, e).SequenceEqual(e.Text!(text))))
                continue;
            foreach (var e in texts)
                held[(e.Addr, e.Size)] = text;
        }

        string EditState(Edit edit)
        {
            var got = Region(bankA, edit);
            // a name, which may happen to equal 8BitDo's bytes here: it goes as the recipe's other edits go
            if (edit.Text is not null && held.ContainsKey((edit.Addr, edit.Size)))
                return FirmwareHash.Sha256Hex(got) == StockHashes.Region[(edit.Addr, edit.Size)] ? "any" : "new";
            if (got.SequenceEqual(edit.New) || edit.Accepts.Any(a => got.SequenceEqual(a)))
                return "new";
            if (FirmwareHash.Sha256Hex(got) == StockHashes.Region[(edit.Addr, edit.Size)])
                return "stock";

            // the region a tweak takes over from another's reads as untouched while the other is present
            foreach (var recipe in All.Values)
            {
                foreach (var other in recipe.Edits)
                {
                    if (other.Addr != edit.Addr || other.SupersededBy is null)
                        continue;
                    if (!All[other.SupersededBy].Edits.Any(candidate => SameEdit(candidate, edit)))
                        continue;
                    if (got.SequenceEqual(other.New.Pad(edit.Size)))
                        return "stock";
                }
            }
            return "other";
        }

        var plain = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var key in Order)
            plain[key] = All[key].Edits.Where(e => e.SupersededBy is null).Select(EditState).Where(x => x != "any").ToList();

        var present = new HashSet<string>(
            plain.Where(pair => pair.Value.Count > 0 && pair.Value.All(x => x == "new")).Select(pair => pair.Key),
            StringComparer.Ordinal);

        var chosen = new HashSet<string>(
            present.Select(k => All[k].Group).Where(g => g is not null)!,
            StringComparer.Ordinal);

        // another option of its group is installed, or of a recipe it needs: its regions are that option's
        bool Excluded(string key) =>
            (All[key].Group is { } g && chosen.Contains(g) && !present.Contains(key))
            || All[key].Requires.Any(Excluded);
        var owned = present.SelectMany(k => All[k].Edits).Select(e => (Start: e.Addr, End: e.Addr + e.Size)).ToList();
        bool Free(Edit e) => !owned.Any(o => o.Start < e.Addr + e.Size && e.Addr < o.End);

        foreach (var key in Order)
        {
            var recipe = All[key];
            if (Excluded(key))
            {
                // the group's other options share regions with the installed one; any region of theirs it doesn't own must be stock
                if (recipe.Edits.Where(Free).Any(e => EditState(e) is not ("stock" or "any")))
                    return new FirmwareState(false);
                continue;
            }

            var states = new List<string>(plain[key]);
            states.AddRange(recipe.Edits
                .Where(e => e.SupersededBy is not null && !present.Contains(e.SupersededBy))
                .Select(EditState)
                .Where(x => x != "any"));
            if (states.Contains("other") || (states.Contains("new") && states.Contains("stock")))
                return new FirmwareState(false);
        }

        // every edit it still owns is its own; one whose edits all equal 8BitDo's bytes is absent
        var previous = present;
        var final = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in Order)
        {
            var states = All[key].Edits
                .Where(e => e.SupersededBy is null || !previous.Contains(e.SupersededBy))
                .Select(EditState)
                .ToList();
            if (states.All(x => x is "new" or "any") && !(states.Count > 0 && states.All(x => x == "any")))
                final.Add(key);
        }

        foreach (var key in final)
        {
            if (All[key].Requires.Any(need => !final.Contains(need)))
                return new FirmwareState(false);
            if (All[key].RequiresGroup is { } group
                && !final.Any(other => All[other].Group == group))
                return new FirmwareState(false);
        }

        var names = final.Select(k => All[k].EarlierFormOf ?? k)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();
        var outdated = final.Any(k => All[k].EarlierFormOf is not null);
        var heldNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in final)
        {
            foreach (var e in All[key].Edits.Where(e => e.Text is not null))
            {
                if (held.TryGetValue((e.Addr, e.Size), out var text))
                    heldNames[key] = text;
            }
        }
        return new FirmwareState(true, names, outdated, Catalog: this, Names: heldNames);
    }

    // Python compares the edit dataclasses by value; the arrays have to be compared by content here
    private static bool SameEdit(Edit a, Edit b) =>
        a.Addr == b.Addr
        && a.SupersededBy == b.SupersededBy
        && a.New.SequenceEqual(b.New)
        && a.Accepts.Count == b.Accepts.Count
        && a.Accepts.Zip(b.Accepts).All(pair => pair.First.SequenceEqual(pair.Second));

    private byte[] Region(byte[] image, Edit edit)
    {
        var region = new byte[edit.Size];
        Array.Copy(image, edit.Addr - _layout.Base, region, 0, edit.Size);
        return region;
    }
}
