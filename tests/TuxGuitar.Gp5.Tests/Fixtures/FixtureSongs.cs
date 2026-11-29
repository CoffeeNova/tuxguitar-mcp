using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;
using TuxGuitar.Gp5.Writing;

namespace TuxGuitar.Gp5.Tests.Fixtures;

/// <summary>Fixture song definitions (metadata plus alphaTex per track). Shared by the golden byte tests and the tex round trip tests.</summary>
public static class FixtureSongs
{
    private static readonly int[] Standard = [64, 59, 55, 50, 45, 40];
    private static readonly int[] Bass = [43, 38, 33, 28];

    private sealed record TrackDef(string Name, int[] Tuning, string Tex);

    private sealed record FixtureDef(string Title, string Artist, TrackDef[] Tracks);

    private static readonly Dictionary<string, FixtureDef> Definitions = new()
    {
        ["minimal"] = new("", "", [new("Guitar", Standard, ":1 r")]),
        ["notes-chords"] = new("Notes", "Test", [new("Guitar", Standard, ":4 0.6 (0.1 2.3 2.2) :8 r 3.1 :4 5.2 | :2 5.2 r")]),
        ["ties"] = new("Ties", "", [new("Guitar", Standard, ":2 5.3 :4 -.3 7.2 | :4 -.2 (5.3 7.2).2{d} | (-.3 -.2).1")]),
        ["bends"] = new("Bends", "", [new("Guitar", Standard, ":4 7.3{b (0 4 4)} -.3{b (4 4)} -.3{be (0 4 10 0 60 0)} (7.2 9.3{b (0 4)})")]),
        ["effects"] = new("Effects", "", [new("Guitar", Standard, ":8 5.3{v} 7.3{h} 5.3 5.4{pm} 0.4{x} 5.4{g} 7.3{sl} 9.3 | :8 5.2{lr} 5.2{st} 5.2{tp 2} 12.1{nh} 5.1{ah} r.4{d}")]),
        ["tuplets"] = new("Tuplets", "", [new("Guitar", Standard, ":8 5.3{tu 3} 5.3{tu 3} 5.3{tu 3} :16 7.3{tu 5}*5 :2 r")]),
        ["utf8-info"] = new("Тест", "Автор", [new("Гитара", Standard, ":1 r")]),
        ["two-tracks"] = new("Two", "", [new("Guitar", Standard, ":1 0.1"), new("Bass", Bass, ":1 0.4")]),
        ["headers"] = new("Headers", "", [new("Guitar", Standard, @"\tempo 100 :1 0.1 | \db :1 0.1 | \ts (3 4) :2 0.1{d} | \tempo 140 :2 0.1{d}"), new("Bass", Bass, ":1 0.4")]),
    };

    /// <summary>Fixture names, which are also the file stems under tests/fixtures.</summary>
    public static IReadOnlyList<string> Names { get; } = Definitions.Keys.ToArray();

    public static Song Build(string name)
    {
        var def = Definitions[name];
        var editor = new SongEditor();
        editor.NewSong(def.Title, def.Artist);
        var ids = def.Tracks.Select(t => editor.CreateTrack(t.Name, t.Tuning)).ToArray();
        for (var i = 0; i < ids.Length; i++)
        {
            editor.AddTex(ids[i], 0, def.Tracks[i].Tex);
        }

        return editor.Song;
    }

    /// <summary>The song as it is written to disk: padded and with tempo mix table changes attached.</summary>
    public static Song BuildPrepared(string name) => SavePreparation.Prepare(Build(name)).Prepared;

    public static TheoryData<string> TheoryNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Names)
        {
            data.Add(name);
        }

        return data;
    }
}
