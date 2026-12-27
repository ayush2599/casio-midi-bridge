using System.Diagnostics;
using System.Text.Json;
using CasioMidiBridge.Core;

namespace CasioMidiBridge;

internal sealed class BridgeWindow : Form
{
    private static readonly Color Background = Color.FromArgb(17, 24, 39);
    private static readonly Color Card = Color.FromArgb(31, 41, 55);
    private static readonly Color Ink = Color.FromArgb(249, 250, 251);
    private static readonly Color Muted = Color.FromArgb(156, 163, 175);
    private static readonly Color Accent = Color.FromArgb(45, 212, 191);
    private readonly BridgeState state = new();
    private readonly AppSettings settings = AppSettings.Load();
    private readonly CancellationTokenSource stop = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    private readonly ToolTip tips = new();
    private readonly Label status, error, noteNames, noteNumbers, lastNote, chord, alternatives, recordingClock, recordingCount, takeInfo;
    private readonly Button recordButton, folderButton, changeFolder, showTake;
    private readonly NumericUpDown tempo;
    private readonly CheckBox flats;
    private Task? worker;
    private long renderedRevision = -1;
    private bool renderedFlats, closing;
    private DateTime lastStatusWrite = DateTime.MinValue;
    private string? lastShownRecordingError;

    public BridgeWindow()
    {
        Text = "Casio MIDI Bridge";
        ClientSize = new Size(820, 588);
        MinimumSize = Size;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        AddLabel(this, "CASIO MIDI BRIDGE", 24, 18, 620, 38, 22, FontStyle.Bold);
        var version = AddLabel(this, "v" + AppPaths.Version, 690, 29, 106, 22, 10);
        version.TextAlign = ContentAlignment.MiddleRight;
        version.ForeColor = Muted;
        status = AddLabel(this, "Starting Windows MIDI connection...", 25, 65, 770, 23, 10);
        status.ForeColor = Accent;
        error = AddLabel(this, "", 25, 88, 770, 18, 9);
        error.ForeColor = Muted;

        Panel notesPanel = AddCard(24, 118, 482, 164);
        AddLabel(notesPanel, "SOUNDING NOTES", 20, 14, 435, 22, 9, FontStyle.Bold).ForeColor = Muted;
        noteNames = AddLabel(notesPanel, "Play a note", 20, 46, 440, 54, 23, FontStyle.Bold);
        noteNames.AccessibleName = "Sounding note names";
        noteNumbers = AddLabel(notesPanel, "", 20, 105, 440, 19, 9);
        noteNumbers.ForeColor = Muted;
        lastNote = AddLabel(notesPanel, "Last note: -", 20, 132, 440, 20, 9);
        lastNote.ForeColor = Muted;
        Panel chordPanel = AddCard(522, 118, 274, 164);
        AddLabel(chordPanel, "DETECTED CHORD", 20, 14, 235, 22, 9, FontStyle.Bold).ForeColor = Muted;
        chord = AddLabel(chordPanel, "-", 18, 39, 238, 66, 33, FontStyle.Bold);
        chord.ForeColor = Accent;
        chord.AccessibleName = "Detected chord";
        alternatives = AddLabel(chordPanel, "Play three or more pitch classes", 20, 111, 234, 42, 9);
        alternatives.ForeColor = Muted;

        Panel recorder = AddCard(24, 298, 772, 160);
        AddLabel(recorder, "MIDI RECORDER", 20, 14, 185, 23, 9, FontStyle.Bold).ForeColor = Muted;
        recordingClock = AddLabel(recorder, "00:00.0", 20, 48, 185, 43, 22, FontStyle.Bold);
        recordingClock.Font = new Font("Consolas", 22, FontStyle.Bold);
        recordingClock.AutoEllipsis = false;
        recordingCount = AddLabel(recorder, "Ready for a new take", 20, 108, 184, 26, 9);
        recordingCount.ForeColor = Muted;
        recordButton = AddButton(recorder, "Start recording", 210, 52, 160, 42, Accent, Color.FromArgb(13, 37, 42));
        recordButton.AccessibleName = "Start or stop MIDI recording";
        recordButton.Click += RecordClicked;
        AddLabel(recorder, "Export tempo (BPM)", 396, 17, 144, 22, 9).ForeColor = Muted;
        tempo = new NumericUpDown { Location = new Point(396, 57), Size = new Size(104, 31), Minimum = 20, Maximum = 300, Value = settings.ExportBpm, BackColor = Background, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "MIDI export tempo" };
        recorder.Controls.Add(tempo);
        tempo.ValueChanged += (_, _) => { settings.ExportBpm = (int)tempo.Value; SaveSettings(); };
        tips.SetToolTip(tempo, "Sets the MIDI file's tempo. Your actual timing is preserved; recording is not quantized.");
        folderButton = AddButton(recorder, "Open recordings", 530, 52, 220, 42, Color.FromArgb(55, 65, 81), Ink);
        folderButton.Click += (_, _) => OpenFolder();
        changeFolder = AddButton(recorder, "Change save folder...", 530, 107, 220, 28, Card, Muted);
        changeFolder.Click += (_, _) => ChangeFolder();
        takeInfo = AddLabel(recorder, "Files stay on your computer", 210, 108, 304, 35, 9);
        takeInfo.ForeColor = Muted;
        tips.SetToolTip(folderButton, settings.RecordingsDirectory);

        AddLabel(this, "Music app input:  " + BridgeEngine.EndpointName, 26, 478, 770, 23, 10);
        AddLabel(this, "MIDI 60 = C4. Chord labels follow sounding notes, including sustain.", 26, 506, 770, 21, 9).ForeColor = Muted;
        var setup = AddButton(this, "Keyboard setup", 24, 543, 146, 29, Card, Ink);
        setup.Click += (_, _) => ConfigureKeyboard();
        showTake = AddButton(this, "Show last take", 182, 543, 142, 29, Card, Ink);
        showTake.Enabled = false;
        showTake.Click += (_, _) => RevealLastTake();
        var help = AddButton(this, "Setup guide", 336, 543, 126, 29, Card, Ink);
        help.Click += (_, _) => OpenGuide();
        flats = new CheckBox { Text = "Use flats (Db, Eb)", Checked = settings.UseFlats, Location = new Point(620, 548), Size = new Size(178, 23), ForeColor = Muted, AccessibleName = "Use flat note names" };
        Controls.Add(flats);
        flats.CheckedChanged += (_, _) => { settings.UseFlats = flats.Checked; renderedRevision = -1; SaveSettings(); };
        timer.Tick += (_, _) => RefreshDisplay();
        Shown += (_, _) => { worker = Task.Run(() => BridgeEngine.Run(state, stop.Token)); timer.Start(); };
        FormClosing += OnClosing;
    }

    private Panel AddCard(int x, int y, int width, int height)
    {
        var panel = new Panel { Location = new Point(x, y), Size = new Size(width, height), BackColor = Card };
        Controls.Add(panel);
        return panel;
    }
    private static Label AddLabel(Control parent, string text, int x, int y, int width, int height, float size, FontStyle style = FontStyle.Regular)
    {
        var label = new Label { Text = text, Location = new Point(x, y), Size = new Size(width, height), Font = new Font("Segoe UI", size, style), AutoEllipsis = true, ForeColor = Ink, BackColor = Color.Transparent };
        parent.Controls.Add(label);
        return label;
    }
    private static Button AddButton(Control parent, string text, int x, int y, int width, int height, Color background, Color foreground)
    {
        var button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, height), BackColor = background, ForeColor = foreground, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderSize = 0;
        parent.Controls.Add(button);
        return button;
    }

    private void RefreshDisplay()
    {
        DisplaySnapshot snapshot = state.Snapshot();
        status.Text = (state.UsbConnected ? "Connected  -  ready to play" : state.Status)
            + (snapshot.Notes.SustainDown ? "   |   Sustain on" : "");
        status.ForeColor = state.UsbConnected ? Accent : Color.FromArgb(251, 191, 36);
        error.Text = snapshot.RecordingError ?? state.LastError;
        tips.SetToolTip(error, error.Text);
        if (renderedRevision != snapshot.Revision || renderedFlats != flats.Checked)
        {
            renderedRevision = snapshot.Revision;
            renderedFlats = flats.Checked;
            int[] sounding = snapshot.Notes.SoundingNotes;
            noteNames.Text = sounding.Length == 0 ? "Play a note" : string.Join("  ", sounding.Select(n => NoteNames.Name(n, flats.Checked)));
            tips.SetToolTip(noteNames, noteNames.Text);
            noteNumbers.Text = sounding.Length == 0 ? "" : "MIDI  " + string.Join("  ", sounding) + (snapshot.Notes.SustainDown ? "   |   sustained notes included" : "");
            if (snapshot.Notes.LastNoteOn is { } note)
                lastNote.Text = $"Last: {NoteNames.Name(note.Data1, flats.Checked)}  |  MIDI {note.Data1}  |  Ch {note.Channel + 1}  |  Velocity {note.Data2}";
            ChordReading? reading = ChordDetector.Detect(sounding, flats.Checked);
            chord.Text = reading?.Name ?? "-";
            alternatives.Text = reading is not null
                ? (reading.Alternatives.Length == 0 ? "Based on the notes sounding now" : "Also: " + string.Join(", ", reading.Alternatives))
                : (sounding.Select(n => n % 12).Distinct().Count() < 3 ? "Play three or more pitch classes" : "No matching chord shape");
        }
        recordButton.Text = snapshot.Recording ? "Stop and save" : "Start recording";
        recordButton.BackColor = snapshot.Recording ? Color.FromArgb(248, 113, 113) : Accent;
        recordButton.Enabled = !closing && (snapshot.Recording || state.UsbConnected);
        tempo.Enabled = !snapshot.Recording && !closing;
        changeFolder.Enabled = !snapshot.Recording && !closing;
        TimeSpan duration = TimeSpan.FromSeconds(snapshot.RecordingSeconds);
        recordingClock.Text = $"{(int)duration.TotalMinutes:00}:{duration.Seconds:00}.{duration.Milliseconds / 100}";
        recordingClock.ForeColor = snapshot.Recording ? Color.FromArgb(248, 113, 113) : Ink;
        recordingCount.Text = snapshot.Recording || snapshot.LastTake is not null ? $"{snapshot.RecordedNotes} notes  |  {snapshot.RecordedEvents} events" : "Ready for a new take";
        showTake.Enabled = snapshot.LastTake is not null;
        if (snapshot.LastTake is not null && !snapshot.Recording)
        {
            takeInfo.Text = "Saved: " + Path.GetFileName(snapshot.LastTake);
            tips.SetToolTip(takeInfo, snapshot.LastTake);
        }
        if (snapshot.RecordingError is not null && snapshot.RecordingError != lastShownRecordingError)
        {
            lastShownRecordingError = snapshot.RecordingError;
            takeInfo.Text = "Recording error - partial take retained";
        }
        if ((DateTime.UtcNow - lastStatusWrite).TotalSeconds >= 1)
        {
            lastStatusWrite = DateTime.UtcNow;
            state.FlushRecording();
            WriteStatus(snapshot);
        }
    }

    private void RecordClicked(object? sender, EventArgs args)
    {
        try
        {
            if (state.Snapshot().Recording)
                state.StopRecording();
            else
                state.StartRecording(settings.RecordingsDirectory, (int)tempo.Value);
            RefreshDisplay();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(this, e.Message, "MIDI recording", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void WriteStatus(DisplaySnapshot snapshot)
    {
        try
        {
            string temp = AppPaths.StatusPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new
            {
                version = AppPaths.Version,
                status = state.Status,
                usbConnected = state.UsbConnected,
                midiReady = state.MidiReady,
                notes = Interlocked.Read(ref state.Notes),
                noteOffs = Interlocked.Read(ref state.NoteOffs),
                messages = Interlocked.Read(ref state.Messages),
                sendFailures = Interlocked.Read(ref state.SendFailures),
                recording = snapshot.Recording,
                recordingSeconds = snapshot.RecordingSeconds,
                lastError = state.LastError,
                updatedUtc = DateTime.UtcNow
            }));
            File.Move(temp, AppPaths.StatusPath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Status reporting must not interrupt MIDI. */ }
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(settings.RecordingsDirectory);
            Process.Start(new ProcessStartInfo(settings.RecordingsDirectory) { UseShellExecute = true });
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Recordings folder"); }
    }
    private void ChangeFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose where your MIDI takes are saved", SelectedPath = settings.RecordingsDirectory, UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        settings.RecordingsDirectory = dialog.SelectedPath;
        tips.SetToolTip(folderButton, settings.RecordingsDirectory);
        SaveSettings();
    }
    private void RevealLastTake()
    {
        string? path = state.Snapshot().LastTake;
        if (path is null)
            return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Saved take"); }
    }
    private void ConfigureKeyboard()
    {
        if (state.Snapshot().Recording)
        {
            MessageBox.Show(this, "Stop and save the recording before changing keyboard setup.", "Keyboard setup");
            return;
        }
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
            start.ArgumentList.Add("--configure-usb");
            Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { /* User canceled elevation. */ }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Keyboard setup"); }
    }
    private void OpenGuide()
    {
        string guide = Path.Combine(AppContext.BaseDirectory, "README.md");
        if (File.Exists(guide))
            Process.Start(new ProcessStartInfo(guide) { UseShellExecute = true });
    }
    private void SaveSettings()
    {
        try
        {
            settings.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { error.Text = "Settings could not be saved: " + e.Message; }
    }
    private async void OnClosing(object? sender, FormClosingEventArgs args)
    {
        if (closing)
            return;
        args.Cancel = true;
        try
        {
            state.StopRecording();
        }
        catch (Exception e) { MessageBox.Show(this, "The take could not be finalized. The window will stay open so you can retry.\r\n\r\n" + e.Message, "Save recording", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        closing = true;
        stop.Cancel();
        status.Text = "Closing MIDI connection...";
        if (worker is not null && await Task.WhenAny(worker, Task.Delay(5000)) != worker)
        {
            if (MessageBox.Show(this, "The Windows MIDI service is taking longer than expected to disconnect. Your recording has been saved. Close the bridge now?", "Close MIDI bridge", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                Environment.Exit(0);
            closing = false;
            return;
        }
        timer.Stop();
        WriteStatus(state.Snapshot());
        Close();
    }
}
