namespace CasioMidiBridge.Core;

public sealed record ChordReading(string Name, string[] Alternatives, int Root, int Bass);

/// <summary>Exact pitch-class matching; octave doublings are ignored and missing notes are never invented.</summary>
public static class ChordDetector
{
    private sealed record Shape(string Suffix, int[] Intervals);
    private static readonly Shape[] Shapes =
    [
        new("", [0,4,7]), new("m", [0,3,7]), new("dim", [0,3,6]), new("aug", [0,4,8]),
        new("sus2", [0,2,7]), new("sus4", [0,5,7]), new("7", [0,4,7,10]),
        new("maj7", [0,4,7,11]), new("m7", [0,3,7,10]), new("m(maj7)", [0,3,7,11]),
        new("m7b5", [0,3,6,10]), new("dim7", [0,3,6,9]), new("6", [0,4,7,9]),
        new("m6", [0,3,7,9]), new("add9", [0,2,4,7]), new("m(add9)", [0,2,3,7]),
        new("7sus4", [0,5,7,10]), new("9", [0,2,4,7,10]),
        new("maj9", [0,2,4,7,11]), new("m9", [0,2,3,7,10])
    ];
    public static ChordReading? Detect(IEnumerable<int> notes, bool flats = false)
    {
        int[] ordered = notes.Where(n => n is >= 0 and <= 127).Distinct().Order().ToArray();
        int[] pitchClasses = ordered.Select(n => n % 12).Distinct().Order().ToArray();
        if (pitchClasses.Length < 3) return null;
        int bass = ordered[0] % 12;
        var candidates = new List<(string Name, int Root, int Score, int ShapeIndex)>();
        for (int root = 0; root < 12; root++)
            for (int shapeIndex = 0; shapeIndex < Shapes.Length; shapeIndex++)
            {
                Shape shape = Shapes[shapeIndex];
                if (shape.Intervals.Length != pitchClasses.Length) continue;
                if (!shape.Intervals.Select(i => (root + i) % 12).Order().SequenceEqual(pitchClasses)) continue;
                string name = NoteNames.PitchClass(root, flats) + shape.Suffix;
                if (bass != root) name += "/" + NoteNames.PitchClass(bass, flats);
                candidates.Add((name, root, root == bass ? 0 : 1, shapeIndex));
            }
        if (candidates.Count == 0) return null;
        var sorted = candidates.OrderBy(c => c.Score).ThenBy(c => c.ShapeIndex).ThenBy(c => c.Root).ToArray();
        return new(sorted[0].Name, sorted.Skip(1).Select(c => c.Name).Distinct().Take(3).ToArray(), sorted[0].Root, bass);
    }
}
