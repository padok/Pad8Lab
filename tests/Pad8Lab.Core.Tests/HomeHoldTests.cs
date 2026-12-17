using System.Security.Cryptography;
using Pad8Lab.Core.Firmware;
using Pad8Lab.Core.Ops;
using Pad8Lab.Core.Profiles;

namespace Pad8Lab.Core.Tests;

/// <summary>Home hold (its time and restart chosen at install), the battery table and the toolkit's current ring code. The tests on real firmware run only with
/// PAD8LAB_STOCK_PAYLOAD set to 8BitDo's v1.09 bank A; the expected hashes are the toolkit's builds of the same keys.</summary>
public sealed class HomeHoldTests
{
    private static readonly IFirmwareCatalog Catalog = U2cWireless.Profile.Primary.Catalog;

    private static readonly string[] Full =
        { "bt_sinput", "stick_precision", "ring_normal", "settings", "home_hold", "fixes", "battery_alerts", "battery_table", "ota_block" };

    private static byte[]? Stock()
    {
        var path = Environment.GetEnvironmentVariable("PAD8LAB_STOCK_PAYLOAD");
        return string.IsNullOrEmpty(path) ? null : File.ReadAllBytes(path);
    }

    // the blob files themselves (Blobs is internal), found from the test's output folder up to the repository
    private static byte[] Blob(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "Pad8Lab.Core", "Firmware", "Blobs", name);
            if (File.Exists(path))
                return File.ReadAllBytes(path);
        }
        throw new FileNotFoundException(name);
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    [Fact]
    public void The_home_hold_choice_brings_the_settings_it_needs()
    {
        Assert.Contains(Tweaks.Choices, c => c.Keys.Contains("home_hold") && c.Keys.Contains("settings") && c.NeedsRing);
        Assert.Contains("settings", Catalog.All["home_hold"].Requires);
        Assert.Contains("battery_table", Tweaks.Always);
        Assert.Contains("battery_table", Tweaks.Hidden);
    }

    [Fact]
    public void The_full_set_builds_as_the_toolkit_does()
    {
        if (Stock() is not { } stock)
            return;
        var image = Catalog.Build(stock, Full);
        Assert.Equal("c5e666606ddac1a779f3e14668be9291aa7bb60099463ffc5c4eeeae3fbdfdef", Sha(image));
        Assert.Equal(Full.OrderBy(k => k, StringComparer.Ordinal), Catalog.Identify(image).Recipes);
        Assert.Equal("a6eef57727d32d56db5050cc04e3a2cc2b744a757dec8c2abcde2280aa602045",
            Sha(Catalog.Build(stock, new[] { "bt_sinput", "stick_precision", "ring_normal" })));
    }

    [Fact]
    public void Home_hold_needs_the_settings()
    {
        if (Stock() is not { } stock)
            return;
        Assert.Throws<RecipeException>(() => Catalog.Build(stock, new[] { "ring_normal", "home_hold" }));
    }

    // what this app installed before: the toolkit's 1.0 ring code and vendor hooks, still read as the current tweaks
    [Fact]
    public void Firmware_from_the_earlier_ring_code_is_still_recognised()
    {
        if (Stock() is not { } stock)
            return;
        var image = Catalog.Build(stock, new[] { "bt_sinput", "stick_precision", "ring_normal" });
        var tail = Enumerable.Repeat((byte)0xFF, 0x18FF0 - 0x18400).ToArray();
        Blob("ringtail10.bin").CopyTo(tail, 0);
        Array.Copy(tail, 0, image, 0x18400 - 0x6000, tail.Length);
        Array.Copy(Blob("vhooka10.bin"), 0, image, 0xF83C - 0x6000, Blob("vhooka10.bin").Length);
        Array.Copy(Blob("vhookb10.bin"), 0, image, 0xF842 - 0x6000, Blob("vhookb10.bin").Length);
        var state = Catalog.Identify(image);
        Assert.True(state.Known);
        Assert.Equal(new[] { "bt_sinput", "ring_normal", "stick_precision" }, state.Recipes);
    }

    [Fact]
    public void The_value_is_one_byte_as_the_toolkit_writes_it()
    {
        Assert.Equal(new byte[] { 0 }, U2cFirmwareCatalog.HomeHoldByte("2.5 s"));
        Assert.Equal(new byte[] { 60 << 2 | 2 }, U2cFirmwareCatalog.HomeHoldByte("6.0 s, restart"));
        Assert.Equal(new byte[] { 2 }, U2cFirmwareCatalog.HomeHoldByte("2.5 s, restart"));
        Assert.Equal(new byte[] { 10 << 2 }, U2cFirmwareCatalog.HomeHoldByte("1.0 s"));
        Assert.Equal(new byte[] { 63 << 2 }, U2cFirmwareCatalog.HomeHoldByte("6.3 s"));
        foreach (var bad in new[] { "0.9 s", "6.4 s", "6 s", "6.0", "6.0 s restart", "6.0 s, restart, x" })
            Assert.Throws<RecipeException>(() => U2cFirmwareCatalog.HomeHoldByte(bad));
        var slot = Catalog.All["home_hold"].Name!;
        Assert.Equal(("Home hold", "2.5 s", U2cFirmwareCatalog.HomeCfg), (slot.Label, slot.Default, slot.At));
        foreach (var text in new[] { "2.5 s", "6.0 s", "4.0 s, restart", "1.0 s", "6.3 s, restart" })
            Assert.Equal(text, slot.Read(U2cFirmwareCatalog.HomeHoldByte(text)));
        Assert.Null(slot.Read(new byte[] { 1 }));
        Assert.Null(slot.Read(new byte[] { 5 << 2 }));
        Assert.Equal("6.0 s, restart", U2cFirmwareCatalog.HomeHoldText(60, true));
    }

    [Fact]
    public void The_chosen_value_builds_as_the_toolkit_does_and_reads_back()
    {
        if (Stock() is not { } stock)
            return;
        var names = new Dictionary<string, string> { ["home_hold"] = "6.0 s, restart" };
        var image = Catalog.Build(stock, Full, names);
        Assert.Equal("fe46c8ee04ac07deb39a96d6289356af04a273327a243a0caf8dc9a6dddedd9a", Sha(image));
        Assert.Equal(60 << 2 | 2, image[U2cFirmwareCatalog.HomeCfg - 0x6000]);
        var state = Catalog.Identify(image);
        Assert.True(state.Known);
        Assert.Equal("6.0 s, restart", state.Names!["home_hold"]);
        Assert.Equal("2.5 s", Catalog.Identify(Catalog.Build(stock, Full)).Names!["home_hold"]);
        Assert.Throws<RecipeException>(() => Catalog.Build(stock, Full, new Dictionary<string, string> { ["home_hold"] = "9.9 s" }));
    }
}
