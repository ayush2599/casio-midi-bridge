using System.Diagnostics;
using CasioMidiBridge.Core;

namespace CasioMidiBridge;

internal sealed record DisplaySnapshot(NoteSnapshot Notes, bool Recording, double RecordingSeconds, int RecordedNotes, int RecordedEvents, string? LastTake, string? RecordingError, long Revision);

/// <summary>Coordinates the input thread, note display and recorder without crossing UI-thread boundaries.</summary>
internal sealed class BridgeState
{
    private readonly object gate = new();
    private readonly NoteTracker tracker = new();
    private MidiRecorder? recorder;
    private string? recordingError, lastTake;
    private long revision;
    private double lastRecordingSeconds;
    private int lastRecordedNotes, lastRecordedEvents;
    public volatile string Status = "Starting Windows MIDI connection...";
    public volatile string LastError = "";
    public volatile bool UsbConnected, MidiReady;
    public long Notes, NoteOffs, Messages, SendFailures;

    public void Receive(MidiMessage message, long timestamp)
    {
        lock (gate)
        {
            tracker.Process(message);
            if (message.IsChannelMessage || message.Status == 0xFF)
                revision++;
            if (recorder is not null && !recorder.IsFinalized && recordingError is null)
            {
                try
                {
                    recorder.Record(message, timestamp);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    recordingError = "Recording write failed. The partial take is retained at " + recorder.WorkingPath + ". " + e.Message;
                }
            }
        }
        Interlocked.Increment(ref Messages);
        if (message.IsNoteOn)
            Interlocked.Increment(ref Notes);
        else if (message.IsNoteOff)
            Interlocked.Increment(ref NoteOffs);
    }

    public void ResetNotes()
    {
        lock (gate)
        {
            tracker.Clear();
            revision++;
            if (recorder is not null && !recorder.IsFinalized && recordingError is null)
                try
                {
                    recorder.Silence();
                }
                catch (IOException e) { recordingError = e.Message; }
        }
    }

    public void StartRecording(string directory, int bpm)
    {
        lock (gate)
        {
            if (recorder is not null)
                throw new InvalidOperationException("A take is already being recorded.");
            string path = Path.Combine(directory, "Take_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss_fff", System.Globalization.CultureInfo.InvariantCulture) + ".mid");
            long timestamp = Stopwatch.GetTimestamp();
            var fresh = new MidiRecorder(path, bpm, timestamp);
            try
            {
                foreach (var message in tracker.RecordingPrelude())
                    fresh.Record(message, timestamp);
            }
            catch { fresh.Dispose(); throw; }
            recorder = fresh;
            recordingError = null;
        }
    }

    public string? StopRecording()
    {
        lock (gate)
        {
            if (recorder is null)
                return lastTake;
            lastRecordingSeconds = recorder.ElapsedSeconds();
            lastRecordedNotes = recorder.NoteCount;
            lastRecordedEvents = recorder.EventCount;
            string saved = recorder.Stop();
            recorder.Dispose();
            recorder = null;
            recordingError = null;
            lastTake = saved;
            return saved;
        }
    }

    public void FlushRecording()
    {
        lock (gate)
        {
            if (recorder is null || recordingError is not null)
                return;
            try
            {
                recorder.Flush();
            }
            catch (IOException e) { recordingError = e.Message; }
        }
    }

    public DisplaySnapshot Snapshot()
    {
        lock (gate)
            return new(tracker.Snapshot(), recorder is not null, recorder?.ElapsedSeconds() ?? lastRecordingSeconds, recorder?.NoteCount ?? lastRecordedNotes, recorder?.EventCount ?? lastRecordedEvents, lastTake, recordingError, revision);
    }
}
