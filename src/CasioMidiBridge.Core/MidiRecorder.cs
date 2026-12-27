using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace CasioMidiBridge.Core;

/// <summary>Streams a format-0 Standard MIDI File with real-time timing and a fixed export tempo.</summary>
/// <remarks>The caller serializes access. Files are local and remain .recording until finalized.</remarks>
public sealed class MidiRecorder : IDisposable
{
    public const int TicksPerQuarter = 480;
    private readonly FileStream stream;
    private readonly string finalPath;
    private readonly long start;
    private readonly long frequency;
    private readonly int tempoMicroseconds;
    private readonly HashSet<(int Channel, int Note)> held = [];
    private readonly SortedSet<int> channels = [];
    private long previousTick;
    private bool completed;
    private bool finalized;
    private double finalizedSeconds;
    public bool IsFinalized => finalized;
    public string WorkingPath { get; }
    public string FinalPath => finalPath;
    public int EventCount { get; private set; }
    public int NoteCount { get; private set; }
    public int Bpm { get; }

    public MidiRecorder(string path, int bpm = 120, long? startTimestamp = null, long? clockFrequency = null)
    {
        if (bpm is < 20 or > 300) throw new ArgumentOutOfRangeException(nameof(bpm));
        Bpm = bpm;
        tempoMicroseconds = (int)Math.Round(60_000_000d / bpm);
        start = startTimestamp ?? Stopwatch.GetTimestamp();
        frequency = clockFrequency ?? Stopwatch.Frequency;
        if (frequency <= 0) throw new ArgumentOutOfRangeException(nameof(clockFrequency));
        finalPath = Path.GetFullPath(path);
        if (File.Exists(finalPath)) throw new IOException("A recording with this name already exists.");
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        WorkingPath = finalPath + ".recording";
        stream = new FileStream(WorkingPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 65536);
        try
        {
            stream.Write("MThd"u8); WriteUInt32(6); WriteUInt16(0); WriteUInt16(1); WriteUInt16(TicksPerQuarter);
            stream.Write("MTrk"u8); WriteUInt32(0);
            WriteMeta(0, 0x03, Encoding.UTF8.GetBytes("Casio CTK-710 performance"));
            WriteMeta(0, 0x51, [(byte)(tempoMicroseconds >> 16), (byte)(tempoMicroseconds >> 8), (byte)tempoMicroseconds]);
            WriteMeta(0, 0x58, [4, 2, 24, 8]);
            stream.Flush();
        }
        catch { stream.Dispose(); throw; }
    }

    public double ElapsedSeconds(long? timestamp = null) => finalized ? finalizedSeconds : Math.Max(0, ((timestamp ?? Stopwatch.GetTimestamp()) - start) / (double)frequency);

    public void Record(MidiMessage message, long? timestamp = null)
    {
        if (completed || finalized) throw new InvalidOperationException("The recording has already stopped.");
        if (!message.IsChannelMessage || message.Length == 0 || message.Data1 > 127 || message.Data2 > 127) return;
        long tick = ToTick(timestamp ?? Stopwatch.GetTimestamp());
        WriteMessage(message, tick);
        EventCount++;
        channels.Add(message.Channel);
        if (message.IsNoteOn) { held.Add((message.Channel, message.Data1)); NoteCount++; }
        else if (message.IsNoteOff) held.Remove((message.Channel, message.Data1));
        else if (message.Command == 0xB0 && message.Data1 is 120 or 123) held.RemoveWhere(x => x.Channel == message.Channel);
    }

    private long ToTick(long timestamp)
    {
        double ticks = Math.Max(0, timestamp - start) * (double)TicksPerQuarter * 1_000_000d / (frequency * (double)tempoMicroseconds);
        return Math.Max(previousTick, (long)Math.Round(ticks));
    }

    public void Silence(long? timestamp = null)
    {
        long tick = ToTick(timestamp ?? Stopwatch.GetTimestamp());
        foreach (var item in held.OrderBy(x => x.Channel).ThenBy(x => x.Note).ToArray())
            WriteMessage(new((byte)(0x80 | item.Channel), (byte)item.Note, 0), tick);
        foreach (int channel in channels)
        {
            WriteMessage(new((byte)(0xB0 | channel), 64, 0), tick);
            WriteMessage(new((byte)(0xB0 | channel), 123, 0), tick);
        }
        held.Clear();
    }

    public string Stop(long? timestamp = null)
    {
        if (completed) return finalPath;
        if (!finalized)
        {
            long now = timestamp ?? Stopwatch.GetTimestamp();
            finalizedSeconds = ElapsedSeconds(now);
            Silence(now);
            WriteMeta(Math.Max(0, ToTick(now) - previousTick), 0x2F, []);
            long length = stream.Position - 22;
            if (length > uint.MaxValue) throw new IOException("The recording exceeds the MIDI track size limit.");
            stream.Position = 18; WriteUInt32((uint)length);
            stream.Flush(true); stream.Dispose(); finalized = true;
        }
        // A failed rename leaves the complete take at WorkingPath for recovery.
        File.Move(WorkingPath, finalPath, false);
        completed = true;
        return finalPath;
    }

    public void Flush() { if (!completed && !finalized) stream.Flush(); }
    private void WriteMessage(MidiMessage message, long tick)
    {
        long delta = Math.Max(0, tick - previousTick);
        WriteGap(delta);
        stream.WriteByte(message.Status); stream.WriteByte(message.Data1);
        if (message.Length == 3) stream.WriteByte(message.Data2);
        previousTick = tick;
    }
    private void WriteGap(long delta)
    {
        // SMF variable-length quantities have a 28-bit limit. Empty text events bridge very long gaps.
        while (delta > 0x0FFFFFFF) { WriteVariable(0x0FFFFFFF); stream.Write([0xFF, 0x01, 0x00]); delta -= 0x0FFFFFFF; }
        WriteVariable((uint)delta);
    }
    private void WriteMeta(long delta, byte type, ReadOnlySpan<byte> data)
    { WriteGap(delta); stream.WriteByte(0xFF); stream.WriteByte(type); WriteVariable((uint)data.Length); stream.Write(data); }
    private void WriteVariable(uint value)
    {
        Span<byte> bytes = stackalloc byte[4]; int index = 3; bytes[index] = (byte)(value & 0x7F);
        while ((value >>= 7) > 0) bytes[--index] = (byte)((value & 0x7F) | 0x80);
        stream.Write(bytes[index..]);
    }
    private void WriteUInt16(int value) { Span<byte> bytes = stackalloc byte[2]; BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value); stream.Write(bytes); }
    private void WriteUInt32(uint value) { Span<byte> bytes = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(bytes, value); stream.Write(bytes); }
    public void Dispose() { if (!completed) stream.Dispose(); }
}
