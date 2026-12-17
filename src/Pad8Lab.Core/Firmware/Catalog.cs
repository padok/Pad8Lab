using System.Security.Cryptography;

namespace Pad8Lab.Core.Firmware;

/// <summary>What a profile needs from one firmware version: its tweak table, builder and recogniser.</summary>
public interface IFirmwareCatalog
{
    IReadOnlyDictionary<string, Recipe> All { get; }
    IReadOnlyList<string> Order { get; }
    IReadOnlyList<string> RingOrder { get; }
    byte[] Whole(byte[] image);
    /// <summary>Stock plus the tweaks; names: recipe -> a chosen name for its name slot ("" or none: the default).</summary>
    byte[] Build(byte[] stock, IReadOnlyList<string> keys, IReadOnlyDictionary<string, string>? names = null);
    FirmwareState Identify(byte[] bankA);
}

public sealed class RecipeException : Exception
{
    public RecipeException(string message) : base(message)
    {
    }
}

/// <param name="Text">A name edit: its bytes for a chosen name (New holds the default name's).</param>
public sealed record Edit(int Addr, byte[] New, string? SupersededBy, IReadOnlyList<byte[]> Accepts, Func<string, byte[]>? Text = null)
{
    public int Size => New.Length;
}

/// <summary>A name a recipe writes, chosen by the person: printable ASCII only, and every edit that depends on it (a
/// length, a second copy) is written from it. Firmware holds a chosen name when the slot reads back as one and every one of
/// the recipe's name edits is what that name gives. As the toolkit's NameSlot.</summary>
public sealed record NameSlot(string Label, string Default, int MaxLength, int At, int AtSize, Func<byte[], string?> Read)
{
    /// <summary>1 to MaxLength characters of letters, digits, spaces and punctuation, without spaces at either end.</summary>
    public bool Valid(string text) =>
        text.Length > 0 && text.Length <= MaxLength && text.All(c => c is >= ' ' and <= '~') && text == text.Trim();
}

public sealed record Recipe(
    string Key,
    string Title,
    IReadOnlyList<string> Requires,
    IReadOnlyList<Edit> Edits,
    string? Group = null,
    string? RequiresGroup = null,
    string? EarlierFormOf = null,
    NameSlot? Name = null);

public sealed record FirmwareState(
    bool Known,
    IReadOnlyList<string> Recipes,
    bool Outdated = false,
    double Version = 0,
    IFirmwareCatalog? Catalog = null,
    IReadOnlyDictionary<string, string>? Names = null)
{
    public FirmwareState(bool known) : this(known, Array.Empty<string>())
    {
    }

    public static readonly FirmwareState Unknown = new(false);
}

internal static class ByteArrayExtensions
{
    // pads with a byte, or trims, to the requested length
    public static byte[] Pad(this byte[] data, int length, byte pad = 0)
    {
        if (data.Length == length)
            return data;
        var output = new byte[length];
        Array.Copy(data, output, Math.Min(data.Length, length));
        for (var i = data.Length; i < length; i++)
            output[i] = pad;
        return output;
    }
}

internal static class FirmwareHash
{
    public static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
