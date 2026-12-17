using System.Security.Cryptography;
using Pad8Lab.Core.Firmware;
using Pad8Lab.Core.Ops;
using Pad8Lab.Core.Profiles;

namespace Pad8Lab.Core.Tests;

/// <summary>The experimental SInput over Bluetooth recipe (bt_sinput). The tests on real firmware run only with
/// PAD8LAB_STOCK_PAYLOAD set to 8BitDo's v1.09 bank A (74752 bytes); PAD8LAB_SINPUT_SHA256 adds the parity check
/// against the toolkit's build of the same image.</summary>
public sealed class SinputTests
{
    private static readonly FlashLayout Layout = U2cWireless.Layout;
    private static readonly IFirmwareCatalog Catalog = U2cWireless.Profile.Primary.Catalog;
    private static readonly string[] XboxFamily = { "bt_xbox", "bt_rumble" };

    private static byte[]? Stock()
    {
        var path = Environment.GetEnvironmentVariable("PAD8LAB_STOCK_PAYLOAD");
        return string.IsNullOrEmpty(path) ? null : File.ReadAllBytes(path);
    }

    [Fact]
    public void It_is_one_bluetooth_mode_with_the_xbox_identity()
    {
        Assert.Equal("bt_mode", Catalog.All["bt_sinput"].Group);
        Assert.Equal("bt_mode", Catalog.All["bt_xbox"].Group);
        var bt = Tweaks.Choices.Where(c => c.Group == "bt_mode").ToList();
        Assert.Equal(2, bt.Count);
        Assert.Contains(bt, c => c.Keys.Contains("bt_sinput") && !c.DefaultOn);
    }

    [Fact]
    public void Its_regions_meet_only_the_xbox_familys()
    {
        var mine = Catalog.All["bt_sinput"].Edits;
        foreach (var recipe in Catalog.All.Values.Where(r => r.Key != "bt_sinput" && !XboxFamily.Contains(r.Key)))
            foreach (var e in recipe.Edits)
                foreach (var m in mine)
                    Assert.False(e.Addr < m.Addr + m.Size && m.Addr < e.Addr + e.Size,
                        $"{recipe.Key} 0x{e.Addr:x} meets bt_sinput 0x{m.Addr:x}");
    }

    [Fact]
    public void Every_region_has_a_stock_hash_and_stays_in_the_app_area()
    {
        foreach (var e in Catalog.All["bt_sinput"].Edits)
        {
            Assert.True(StockHashes.Region.ContainsKey((e.Addr, e.Size)), $"0x{e.Addr:x}/{e.Size}");
            Assert.InRange(e.Addr, Layout.Base, Layout.Base + Layout.AppSize - e.Size);
        }
    }

    [Fact]
    public void The_device_shows_as_sinput_over_bluetooth()
    {
        Assert.Contains(U2cWireless.Profile.Modes, m =>
            m.Vendor == 0x2E8A && m.Product == 0x10C6 && m.Mode == DeviceMode.BluetoothSinput && m.BluetoothOnly);
    }

    [Fact]
    public void On_real_firmware_it_builds_identifies_and_matches_the_toolkit()
    {
        if (Stock() is not { } stock)
            return;
        Assert.Empty(Catalog.Identify(stock).Recipes);

        var sinput = Catalog.Build(stock, new[] { "bt_sinput" });
        Assert.Equal(new[] { "bt_sinput" }, Catalog.Identify(sinput).Recipes);
        if (Environment.GetEnvironmentVariable("PAD8LAB_SINPUT_SHA256") is { Length: > 0 } want)
            Assert.Equal(want, Convert.ToHexStringLower(SHA256.HashData(sinput.AsSpan(0, Layout.BankASize))));

        var withOthers = new[] { "bt_sinput", "stick_precision", "ring_normal", "ble_interval" };
        Assert.Equal(withOthers.OrderBy(x => x, StringComparer.Ordinal),
            Catalog.Identify(Catalog.Build(stock, withOthers)).Recipes);

        var ex = Assert.Throws<RecipeException>(() => Catalog.Build(stock, new[] { "bt_sinput", "bt_xbox" }));
        Assert.Contains("Bluetooth mode", ex.Message);
        Assert.Throws<RecipeException>(() => Catalog.Build(stock, new[] { "bt_sinput", "bt_rumble" }));
    }

    [Fact]
    public void On_real_firmware_one_changed_byte_makes_it_unknown()
    {
        if (Stock() is not { } stock)
            return;
        var addrs = Catalog.All.Values.SelectMany(r => r.Edits).Select(e => e.Addr).Distinct().ToList();
        foreach (var keys in new[] { new[] { "bt_sinput" }, XboxFamily })
        {
            var image = Catalog.Build(stock, keys);
            Assert.True(Catalog.Identify(image).Known);
            foreach (var addr in addrs)
            {
                var bad = (byte[])image.Clone();
                bad[addr - Layout.Base] ^= 0x40;
                Assert.False(Catalog.Identify(bad).Known, $"{string.Join(",", keys)} 0x{addr:x}");
            }
        }
    }
}
