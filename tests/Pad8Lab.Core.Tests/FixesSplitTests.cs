using Pad8Lab.Core.Firmware;
using Pad8Lab.Core.Ops;
using Pad8Lab.Core.Profiles;
using Xunit;

namespace Pad8Lab.Core.Tests;

/// <summary>Fixes in two choices: both ticked install the recipe fixes; the closed Bluetooth update comes with the Home ring's
/// code. Build checks need PAD8LAB_STOCK_PAYLOAD.</summary>
public class FixesSplitTests
{
    private static readonly IFirmwareCatalog Catalog = U2cWireless.Profile.Primary.Catalog;
    private static readonly int Base = U2cWireless.Layout.Base;

    private static byte[]? Stock() =>
        Environment.GetEnvironmentVariable("PAD8LAB_STOCK_PAYLOAD") is { Length: > 0 } path && File.Exists(path)
            ? File.ReadAllBytes(path)
            : null;

    [Fact]
    public void Both_parts_are_fixes()
    {
        Assert.Equal(new[] { "fixes", "ring_normal", "ota_block" },
            Tweaks.Resolve(new[] { "idle_sticks", "ring_normal", "idle_reconnect", "ring_normal" }));
    }

    [Fact]
    public void One_part_stays_itself_and_no_ring_means_no_block()
    {
        Assert.Equal(new[] { "idle_reconnect", "ring_normal", "ota_block" }, Tweaks.Resolve(new[] { "idle_reconnect", "ring_normal" }));
        Assert.Equal(new[] { "bt_xbox", "bt_rumble" }, Tweaks.Resolve(new[] { "bt_xbox", "bt_rumble" }));
    }

    [Fact]
    public void Each_part_builds_and_is_recognised()
    {
        if (Stock() is not { } stock)
            return;
        foreach (var part in new[] { "fixes", "idle_sticks", "idle_reconnect" })
        {
            var keys = new[] { "ring_normal", part, "ota_block" };
            var state = Catalog.Identify(Catalog.Build(stock, keys));
            Assert.True(state.Known, part);
            Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), state.Recipes);
        }
        Assert.Throws<RecipeException>(() => Catalog.Build(stock, new[] { "ring_normal", "fixes", "idle_sticks" }));
    }

    [Fact]
    public void Fixes_from_before_the_split_is_fixes_and_the_closed_update()
    {
        if (Stock() is not { } stock)
            return;
        var image = Catalog.Build(stock, new[] { "ring_normal", "fixes", "ota_block" });
        // the earlier forms, as the recipes accept them: Fixes' hook, and the Home ring's code (blank after it)
        var hook = Catalog.All["fixes"].Edits.Single(e => e.Addr == 0xA480).Accepts.Single();
        var tail = Catalog.All["ring_normal"].Edits.Single(e => e.Addr == 0x18400).Accepts.Last();
        Array.Copy(hook, 0, image, 0xA480 - Base, hook.Length);
        Array.Copy(tail, 0, image, 0x18400 - Base, tail.Length);
        var state = Catalog.Identify(image);
        Assert.True(state.Known);
        Assert.Equal(new[] { "fixes", "ota_block", "ring_normal" }, state.Recipes);
    }
}
