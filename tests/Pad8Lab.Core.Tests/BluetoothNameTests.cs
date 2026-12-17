using System.Security.Cryptography;
using Pad8Lab.Core.Firmware;
using Pad8Lab.Core.Ops;
using Pad8Lab.Core.Profiles;

namespace Pad8Lab.Core.Tests;

/// <summary>A chosen Bluetooth name, built with the connection request every install adds.
/// Expected hashes are the toolkit's builds of the same keys and names (needs PAD8LAB_STOCK_PAYLOAD).</summary>
public sealed class BluetoothNameTests
{
    private static readonly IFirmwareCatalog Catalog = U2cWireless.Profile.Primary.Catalog;

    // a typical SInput install (no fixes), with the 12.5 ms request every install brings
    private static readonly string[] Set =
        { "bt_sinput", "stick_precision", "ring_normal", "settings", "home_hold", "battery_alerts", "battery_table", "ble_interval", "ota_block" };

    private static byte[]? Stock()
    {
        var path = Environment.GetEnvironmentVariable("PAD8LAB_STOCK_PAYLOAD");
        return string.IsNullOrEmpty(path) ? null : File.ReadAllBytes(path);
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static Dictionary<string, string> Name(string text) => new() { ["bt_sinput"] = text };

    [Fact]
    public void Every_install_asks_for_a_connection_without_peripheral_latency()
    {
        Assert.Contains("ble_interval", U2cWireless.Profile.ImplicitTweaks);
        Assert.Contains("ble_interval", Tweaks.Hidden);
    }

    [Fact]
    public void Both_bluetooth_modes_have_a_name_slot()
    {
        Assert.Equal("8BitDo Ultimate 2C (SInput)", Catalog.All["bt_sinput"].Name!.Default);
        Assert.NotNull(Catalog.All["bt_xbox"].Name);
        Assert.Equal(27, Catalog.All["bt_sinput"].Name!.MaxLength);
    }

    [Fact]
    public void A_named_build_matches_the_toolkit_and_reads_back()
    {
        if (Stock() is not { } stock)
            return;
        var plain = Catalog.Build(stock, Set);
        Assert.Equal("0e46eb779ab0ed6626c138e2940c3a843d5ab9554e812b6176a4cd31dc0b58cc", Sha(plain));
        var named = Catalog.Build(stock, Set, Name("Steam's 2C"));
        Assert.Equal("2c8053d758ab0779d3d54aec67bf93f2b293db0df4135a69c4e57ca46dd53c52", Sha(named));

        var state = Catalog.Identify(named);
        Assert.True(state.Known);
        Assert.Equal(Set.OrderBy(k => k, StringComparer.Ordinal), state.Recipes);
        Assert.Equal("Steam's 2C", state.Names!["bt_sinput"]);
        Assert.Equal("8BitDo Ultimate 2C (SInput)", Catalog.Identify(plain).Names!["bt_sinput"]);

        // the default name given explicitly is the same image as no name
        Assert.Equal(Sha(plain), Sha(Catalog.Build(stock, Set, Name("8BitDo Ultimate 2C (SInput)"))));
    }

    [Fact]
    public void The_set_without_the_connection_request_is_still_recognised()
    {
        if (Stock() is not { } stock)
            return;
        var now = Set.Where(k => k != "ble_interval").ToArray();
        var state = Catalog.Identify(Catalog.Build(stock, now));
        Assert.True(state.Known);
        Assert.Equal(now.OrderBy(k => k, StringComparer.Ordinal), state.Recipes);
    }

    // a write callback from another build (the test builds before this one used 0xba3c, 0xba50 and 0xba54) doesn't match
    // the current code, so the firmware is not taken for this tweak
    [Fact]
    public void A_mixed_sinput_build_is_not_taken_for_the_current_one()
    {
        if (Stock() is not { } stock)
            return;
        var image = Catalog.Build(stock, Set, Name("Steam's 2C"));
        BitConverter.GetBytes(0xBA54u | 1).CopyTo(image, 0x17764 - 0x6000);
        var state = Catalog.Identify(image);
        Assert.False(state.Known && state.Recipes.Contains("bt_sinput"));
    }

    [Theory]
    [InlineData("Steam's 2C but far too long now")]
    [InlineData(" Steam")]
    [InlineData("Steam ")]
    [InlineData("Lou\u00efs")]
    public void Names_the_slot_cannot_hold_are_refused(string text)
    {
        Assert.False(Catalog.All["bt_sinput"].Name!.Valid(text));
        if (Stock() is not { } stock)
            return;
        Assert.Throws<RecipeException>(() => Catalog.Build(stock, Set, Name(text)));
    }

    [Fact]
    public void A_name_without_its_mode_is_refused()
    {
        if (Stock() is not { } stock)
            return;
        Assert.Throws<RecipeException>(() => Catalog.Build(stock, new[] { "ring_normal" }, Name("Steam's 2C")));
    }
}
