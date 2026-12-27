using System.Buffers.Binary;
using CasioMidiBridge.Core;

int assertions = 0;
void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
void Equal<T>(T expected, T actual, string message) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{message}: expected {expected}, got {actual}");
void Notes(int[] expected, int[] actual, string message) => Check(expected.SequenceEqual(actual), message);

Equal("C4", NoteNames.Name(60), "Middle C");
Equal("C-1", NoteNames.Name(0), "Lowest MIDI note");
Equal("G9", NoteNames.Name(127), "Highest MIDI note");
Equal("Db4", NoteNames.Name(61, true), "Flat naming");
Check(UsbMidiDecoder.TryDecode([9,0x90,60,100], out var message), "Decode note-on");
Equal(0x20903C64u, message.ToUmp(), "UMP note-on");
Check(UsbMidiDecoder.TryDecode([9,0x90,60,0], out message) && message.IsNoteOff, "Zero-velocity note-off");
Check(UsbMidiDecoder.TryDecode([12,0xC0,5,0xFF], out message), "Ignore unused program-change padding");
Equal(0x20C00500u, message.ToUmp(), "Program-change padding cleared");
Check(UsbMidiDecoder.TryDecode([15,0xF8,0xFF,0xFF], out message), "Decode timing clock");
Equal(0x10F80000u, message.ToUmp(), "Clock padding cleared");
Check(!UsbMidiDecoder.TryDecode([9,0x90,60], out _), "Reject truncated USB packet");
Check(!UsbMidiDecoder.TryDecode([9,0x80,60,100], out _), "Reject status/CIN mismatch");
Check(!UsbMidiDecoder.TryDecode([9,0x90,200,100], out _), "Reject malformed MIDI data");
Check(!UsbMidiDecoder.TryDecode([0,0,0,0], out _), "Reject empty USB packets");

var tracker = new NoteTracker();
tracker.Process(new(0x90,60,100)); tracker.Process(new(0x90,64,100)); tracker.Process(new(0x90,67,100));
Notes([60,64,67], tracker.Snapshot().SoundingNotes, "Track simultaneous notes");
tracker.Process(new(0xB0,64,127)); tracker.Process(new(0x90,60,0));
Notes([60,64,67], tracker.Snapshot().SoundingNotes, "Sustain keeps released notes sounding");
Notes([64,67], tracker.Snapshot().HeldNotes, "Physical key state is separate");
var seeded = new NoteTracker(); foreach (var item in tracker.RecordingPrelude()) seeded.Process(item);
Notes(tracker.Snapshot().SoundingNotes, seeded.Snapshot().SoundingNotes, "Recording prelude includes sustained notes");
Notes(tracker.Snapshot().HeldNotes, seeded.Snapshot().HeldNotes, "Recording prelude preserves held state");
tracker.Process(new(0xB0,64,0));
Notes([64,67], tracker.Snapshot().SoundingNotes, "Releasing sustain damps only released keys");
tracker.Process(new(0x91,64,100)); tracker.Process(new(0x80,64,0));
Notes([64,67], tracker.Snapshot().SoundingNotes, "Channels do not release each other's notes");
tracker.Process(new(0xB1,120,0)); Notes([67], tracker.Snapshot().SoundingNotes, "All-sound-off clears selected channel");
tracker.Process(new(0xB0,123,0)); Notes([], tracker.Snapshot().SoundingNotes, "All-notes-off handled");
tracker.Clear(); Check(!tracker.Snapshot().SustainDown, "Disconnect clears sustain");
tracker.Process(new(0x90,60,100)); tracker.Process(new(0xFF));
Notes([],tracker.Snapshot().SoundingNotes,"System reset clears notes");

string[] roots = ["C","C#","D","D#","E","F","F#","G","G#","A","A#","B"];
for (int root = 0; root < 12; root++)
{
    Equal(roots[root], ChordDetector.Detect([60+root,64+root,67+root])!.Name, "Major chord in every key");
    Equal(roots[root]+"m", ChordDetector.Detect([60+root,63+root,67+root])!.Name, "Minor chord in every key");
    Equal(roots[root]+"7", ChordDetector.Detect([48+root,64+root,67+root,70+root])!.Name, "Dominant seventh in every key");
}
Equal("C/E", ChordDetector.Detect([52,60,67])!.Name, "First inversion");
Equal("C/G", ChordDetector.Detect([43,60,64,72])!.Name, "Second inversion and octave doubling");
Equal("Cm/Eb", ChordDetector.Detect([51,60,67], true)!.Name, "Flat slash chord");
Equal("Cmaj7", ChordDetector.Detect([48,64,67,71])!.Name, "Major seventh");
Equal("Cm7b5", ChordDetector.Detect([48,63,66,70])!.Name, "Half-diminished seventh");
Check(ChordDetector.Detect([60,61,62]) is null, "Unknown clusters are not labeled as chords");
Check(ChordDetector.Detect([60,67]) is null, "No invented missing third");
Check(ChordDetector.Detect([60,72]) is null, "Octave is not a chord");
Check(ChordDetector.Detect([]) is null, "Empty chord");
var ambiguous = ChordDetector.Detect([48,64,67,69])!;
Equal("C6", ambiguous.Name, "Bass-root preference for ambiguous chords");
Check(ambiguous.Alternatives.Contains("Am7/C"), "Show alternative harmonic reading");

string temp = Path.Combine(Path.GetTempPath(), "CasioMidiBridgeTests-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    string take = Path.Combine(temp,"timing.mid");
    using (var recorder = new MidiRecorder(take,120,0,1_000_000))
    {
        recorder.Record(new(0xC0,0),0);
        recorder.Record(new(0x90,60,100),0);
        recorder.Record(new(0x90,64,100),0);
        recorder.Record(new(0x90,67,100),0);
        recorder.Record(new(0xB0,64,127),500_000);
        recorder.Record(new(0x80,60,0),1_000_000);
        recorder.Record(new(0xF8),1_100_000);
        Equal(6,recorder.EventCount,"Realtime clock is not stored as channel data");
        Equal(take,recorder.Stop(2_000_000),"Save completed take");
        Equal(take,recorder.Stop(2_000_000),"Stop is idempotent");
    }
    byte[] data=File.ReadAllBytes(take);
    Equal("MThd",System.Text.Encoding.ASCII.GetString(data,0,4),"SMF header");
    Equal(0,BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(8,2)),"SMF format 0");
    Equal(1,BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(10,2)),"One track");
    Equal(480,BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(12,2)),"480 PPQN");
    Equal((uint)(data.Length-22),BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(18,4)),"Track chunk length");
    var events=Parse(data);
    Equal(1920L,events.Last().Tick,"Real-time duration preserved at 120 BPM");
    Check(events.Any(e=>e.Status==0xB0&&e.Data1==64&&e.Data2==0),"Stop releases sustain");
    Check(events.Any(e=>e.Status==0x80&&e.Data1==64),"Stop closes held E note");
    Check(events.Any(e=>e.Status==0x80&&e.Data1==67),"Stop closes held G note");
    Check(!File.Exists(take+".recording"),"Finalized temporary file moved");
    Check(events.Any(e=>e.Status==0xFF&&e.Data1==0x51),"Tempo meta event present");
    string slow=Path.Combine(temp,"tempo.mid");
    using(var recorder=new MidiRecorder(slow,60,0,1000))
    {recorder.Record(new(0x90,60,100),0);recorder.Record(new(0x80,60),1000);recorder.Stop(1000);}
    Equal(480L,Parse(File.ReadAllBytes(slow)).Last().Tick,"Export tempo correctly changes tick scale");
    string gap=Path.Combine(temp,"long-gap.mid");
    using(var recorder=new MidiRecorder(gap,120,0,1000))
    {recorder.Record(new(0x90,60,100),0);recorder.Stop(500_000_000);}
    Equal(480_000_000L,Parse(File.ReadAllBytes(gap)).Last().Tick,"Long gap split into valid 28-bit VLQs");
    string empty=Path.Combine(temp,"empty.mid");
    using(var recorder=new MidiRecorder(empty,120,0,1000)){recorder.Stop(2000);}
    Equal(1920L,Parse(File.ReadAllBytes(empty)).Last().Tick,"Empty take preserves duration");
    string conflict=Path.Combine(temp,"conflict.mid");
    using(var recorder=new MidiRecorder(conflict,120,0,1000))
    {
        recorder.Record(new(0x90,60,100),0);File.WriteAllText(conflict,"existing take");
        bool refused=false;try{recorder.Stop(1000);}catch(IOException){refused=true;}
        Check(refused,"A completed take never overwrites another file");
        Check(recorder.IsFinalized&&File.Exists(recorder.WorkingPath),"Failed rename retains finalized take");
        Equal("existing take",File.ReadAllText(conflict),"Conflicting file remains intact");
        File.Delete(conflict);recorder.Stop(2000);
        Equal(960L,Parse(File.ReadAllBytes(conflict)).Last().Tick,"Rename retry does not duplicate MIDI events");
        Equal(1d,recorder.ElapsedSeconds(5000),"Finalized take duration remains frozen");
    }
    int fixtureIndex=Array.IndexOf(args,"--fixtures");
    if(fixtureIndex>=0&&fixtureIndex+1<args.Length)
    {
        string folder=Path.GetFullPath(args[fixtureIndex+1]);Directory.CreateDirectory(folder);
        File.Copy(take,Path.Combine(folder,"timing.mid"),true);File.Copy(slow,Path.Combine(folder,"tempo.mid"),true);File.Copy(gap,Path.Combine(folder,"long-gap.mid"),true);
    }
}
finally {Directory.Delete(temp,true);}
Console.WriteLine($"PASS: {assertions} assertions covering packet decoding, notes, sustain, chord inversions, ambiguity and MIDI recording.");

static List<(long Tick,byte Status,byte Data1,byte Data2)> Parse(byte[] bytes)
{
    int position=22;long tick=0;var events=new List<(long,byte,byte,byte)>();
    uint Variable(){uint value=0;int count=0;byte b;do{b=bytes[position++];value=(value<<7)|(uint)(b&127);if(++count>4)throw new Exception("VLQ exceeds four bytes");}while((b&128)!=0);return value;}
    while(position<bytes.Length)
    {
        tick+=Variable();byte status=bytes[position++];
        if(status==0xFF){byte type=bytes[position++];int length=(int)Variable();events.Add((tick,status,type,0));position+=length;if(type==0x2F)break;}
        else{if(status<0x80||status>=0xF0)throw new Exception("Invalid channel message in take");byte a=bytes[position++],b=0;if((status&240)is not(0xC0 or 0xD0))b=bytes[position++];events.Add((tick,status,a,b));}
    }
    return events;
}
