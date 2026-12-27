namespace CasioMidiBridge.Core;

public sealed record NoteSnapshot(int[] SoundingNotes, int[] HeldNotes, bool SustainDown, MidiMessage? LastNoteOn);

/// <summary>Tracks sounding notes and physical keys separately, including sustain per channel.</summary>
public sealed class NoteTracker
{
    private readonly bool[,] held = new bool[16, 128];
    private readonly byte[,] sounding = new byte[16, 128];
    private readonly bool[] sustain = new bool[16];
    private MidiMessage? lastNote;
    public void Process(MidiMessage message)
    {
        if (message.Status == 0xFF) { Clear(); return; }
        if (!message.IsChannelMessage) return;
        int channel = message.Channel, note = message.Data1;
        if (note > 127 || message.Data2 > 127) return;
        if (message.IsNoteOn)
        {
            held[channel, note] = true; sounding[channel, note] = message.Data2; lastNote = message;
        }
        else if (message.IsNoteOff)
        {
            held[channel, note] = false;
            if (!sustain[channel]) sounding[channel, note] = 0;
        }
        else if (message.Command == 0xB0)
        {
            if (note == 64)
            {
                sustain[channel] = message.Data2 >= 64;
                if (!sustain[channel]) ReleaseSustained(channel);
            }
            else if (note == 120) ClearChannel(channel);
            else if (note == 123)
            {
                for (int n = 0; n < 128; n++)
                { held[channel, n] = false; if (!sustain[channel]) sounding[channel, n] = 0; }
            }
            else if (note == 121) { sustain[channel] = false; ReleaseSustained(channel); }
        }
    }
    private void ReleaseSustained(int channel)
    { for (int n = 0; n < 128; n++) if (!held[channel, n]) sounding[channel, n] = 0; }
    private void ClearChannel(int channel)
    { for (int n = 0; n < 128; n++) { held[channel, n] = false; sounding[channel, n] = 0; } }
    public void Clear() { Array.Clear(held); Array.Clear(sounding); Array.Clear(sustain); }
    public NoteSnapshot Snapshot()
    {
        var soundingNotes = new SortedSet<int>(); var heldNotes = new SortedSet<int>();
        for (int channel = 0; channel < 16; channel++)
            for (int note = 0; note < 128; note++)
            {
                if (sounding[channel, note] > 0) soundingNotes.Add(note);
                if (held[channel, note]) heldNotes.Add(note);
            }
        return new(soundingNotes.ToArray(), heldNotes.ToArray(), sustain.Any(x => x), lastNote);
    }
    /// <summary>Seeds a recording begun while keys or the sustain pedal are already held.</summary>
    public IEnumerable<MidiMessage> RecordingPrelude()
    {
        for (int channel = 0; channel < 16; channel++)
        {
            if (sustain[channel]) yield return new((byte)(0xB0 | channel), 64, 127);
            for (int note = 0; note < 128; note++)
            {
                if (sounding[channel, note] == 0) continue;
                yield return new((byte)(0x90 | channel), (byte)note, sounding[channel, note]);
                if (!held[channel, note]) yield return new((byte)(0x80 | channel), (byte)note, 0);
            }
        }
    }
}
