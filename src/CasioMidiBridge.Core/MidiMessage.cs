namespace CasioMidiBridge.Core;

/// <summary>A short MIDI 1.0 message, independent of USB and Windows.</summary>
public readonly record struct MidiMessage(byte Status, byte Data1 = 0, byte Data2 = 0)
{
    public int Channel => Status & 0x0F;
    public int Command => Status & 0xF0;
    public bool IsChannelMessage => Status is >= 0x80 and < 0xF0;
    public bool IsNoteOn => Command == 0x90 && Data2 > 0;
    public bool IsNoteOff => Command == 0x80 || (Command == 0x90 && Data2 == 0);
    public int Length => Status switch
    {
        >= 0x80 and < 0xC0 => 3,
        >= 0xC0 and < 0xE0 => 2,
        >= 0xE0 and < 0xF0 => 3,
        0xF1 or 0xF3 => 2, 0xF2 => 3, >= 0xF6 => 1, _ => 0
    };
    public uint ToUmp() => (IsChannelMessage ? 0x20000000u : 0x10000000u)
        | ((uint)Status << 16) | ((uint)Data1 << 8) | Data2;
}

public static class UsbMidiDecoder
{
    public static bool TryDecode(ReadOnlySpan<byte> packet, out MidiMessage message)
    {
        message = default;
        if (packet.Length < 4) return false;
        int cin = packet[0] & 0x0F;
        byte status = packet[1], data1 = packet[2], data2 = packet[3];
        if (cin is >= 8 and <= 14 && status is >= 0x80 and < 0xF0 && (status >> 4) == cin)
        {
            if (data1 > 127 || (cin is not (12 or 13) && data2 > 127)) return false;
            message = new(status, data1, cin is 12 or 13 ? (byte)0 : data2);
            return true;
        }
        bool system = (cin == 2 && status is 0xF1 or 0xF3) || (cin == 3 && status == 0xF2)
            || (cin == 5 && status == 0xF6)
            || (cin == 15 && status is 0xF6 or 0xF8 or 0xFA or 0xFB or 0xFC or 0xFE or 0xFF);
        if (!system) return false;
        if (status >= 0xF6) { data1 = 0; data2 = 0; }
        else if (status is 0xF1 or 0xF3) data2 = 0;
        if (data1 > 127 || data2 > 127) return false;
        message = new(status, data1, data2);
        return true;
    }
}

public static class NoteNames
{
    private static readonly string[] Sharps = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] Flats = ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];
    public static string PitchClass(int note, bool flats = false) => (flats ? Flats : Sharps)[((note % 12) + 12) % 12];
    public static string Name(int note, bool flats = false)
    {
        if (note is < 0 or > 127) throw new ArgumentOutOfRangeException(nameof(note));
        return PitchClass(note, flats) + (note / 12 - 1);
    }
}
