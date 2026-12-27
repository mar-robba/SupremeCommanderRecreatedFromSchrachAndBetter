using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Rts.Gpu;

/// <summary>
/// The driver's compiled pipelines on disk, one file per card and driver: mark, length and SHA-256 of what follows, then
/// what the driver gave. It only saves time: any fault is a Warning and an empty start. A file is written under another
/// name and then renamed, so two programs at once leave one of the two whole.
/// </summary>
internal sealed class PipelineFile(string folder, uint vendor, uint device, byte[] driver, Action<string> warn)
{
    const int Head = 48;
    static ReadOnlySpan<byte> Mark => "RTSPIPE1"u8;
    byte[] _onDisk = [];

    public string Path => System.IO.Path.Combine(folder, $"pipelines-{vendor:x4}-{device:x4}-{Convert.ToHexStringLower(driver)}.bin");

    /// <summary>What the last run left; empty when there is nothing that can be used.</summary>
    public byte[] Load()
    {
        try
        {
            if (!File.Exists(Path)) return [];
            byte[] all = File.ReadAllBytes(Path);
            if (Fault(all) is { } fault) warn($"the file of pipelines '{Path}' is not used, {fault}: they are compiled again");
            else _onDisk = all[Head..];
        }
        catch (Exception e) when (OfDisk(e)) { warn($"the file of pipelines cannot be read, they are compiled again: {e.Message}"); }
        return _onDisk;
    }

    string? Fault(ReadOnlySpan<byte> all)
    {
        if (all.Length < Head || !all.StartsWith(Mark)) return "it is not one";
        ReadOnlySpan<byte> data = all[Head..];
        if (BinaryPrimitives.ReadInt64LittleEndian(all[8..]) != data.Length) return "it is cut";
        if (!SHA256.HashData(data).AsSpan().SequenceEqual(all[16..Head])) return "it is damaged";
        // Vulkan's own head: length, version 1, card's maker, card, driver's number.
        static uint At(ReadOnlySpan<byte> d, int i) => BinaryPrimitives.ReadUInt32LittleEndian(d[i..]);
        return data.Length >= 32 && At(data, 4) == 1 && At(data, 8) == vendor && At(data, 12) == device && data.Slice(16, 16).SequenceEqual(driver) ? null : "it is of another card or driver";
    }

    public void Save(byte[] data)
    {
        if (data.AsSpan().SequenceEqual(_onDisk)) return;
        string part = $"{Path}.{Environment.ProcessId}.tmp";
        try
        {
            byte[] all = new byte[Head + data.Length];
            Mark.CopyTo(all);
            BinaryPrimitives.WriteInt64LittleEndian(all.AsSpan(8), data.Length);
            SHA256.HashData(data, all.AsSpan(16));
            data.CopyTo(all, Head);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(part, all);
            File.Move(part, Path, overwrite: true);
            _onDisk = data;
        }
        catch (Exception e) when (OfDisk(e))
        {
            warn($"the file of pipelines cannot be written, the next start compiles them again: {e.Message}");
            try { File.Delete(part); }
            catch (Exception again) when (OfDisk(again)) { }
        }
    }

    static bool OfDisk(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
