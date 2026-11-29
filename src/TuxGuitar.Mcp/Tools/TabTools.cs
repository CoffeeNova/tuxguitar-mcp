using System.ComponentModel;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Model;
using TuxGuitar.Gp5.Tex;
using TuxGuitar.Mcp.Dto;

namespace TuxGuitar.Mcp.Tools;

[McpServerToolType]
public sealed class TabTools(SessionState state)
{
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [McpServerTool(Name = "new_song"), Description("Start a new empty song (zero tracks, zero measures). Discards the current song.")]
    public string NewSong(
        [Description("Song title.")] string? title = null,
        [Description("Artist name.")] string? artist = null) =>
        Run(() =>
        {
            state.Editor.NewSong(title, artist);
            return "ok";
        });

    [McpServerTool(Name = "set_song_info"), Description("Set title and/or artist of the current song. Omitted values stay unchanged.")]
    public string SetSongInfo(
        [Description("Song title.")] string? title = null,
        [Description("Artist name.")] string? artist = null) =>
        Run(() =>
        {
            state.Editor.SetSongInfo(title, artist);
            return "ok";
        });

    [McpServerTool(Name = "get_song"), Description("Return the song as compact JSON: title, artist, tracks (id, name, tuning, tex in the add_tex syntax) and measure headers (index, ts, tempo, doubleBar).")]
    public string GetSong() =>
        Run(() =>
        {
            var song = state.Editor.Song;
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, WriterOptions))
            {
                writer.WriteStartObject();
                writer.WriteString("title", song.Title);
                writer.WriteString("artist", song.Artist);
                writer.WriteStartArray("tracks");
                foreach (var track in song.Tracks)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", track.Id);
                    writer.WriteString("name", track.Name);
                    WriteTuning(writer, track);
                    writer.WriteString("tex", TexWriter.Write(song, track));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteStartArray("measures");
                for (var i = 0; i < song.Headers.Count; i++)
                {
                    var header = song.Headers[i];
                    writer.WriteStartObject();
                    writer.WriteNumber("index", i);
                    writer.WriteStartArray("ts");
                    writer.WriteNumberValue(header.TimeSignature.Numerator);
                    writer.WriteNumberValue(header.TimeSignature.Denominator);
                    writer.WriteEndArray();
                    writer.WriteNumber("tempo", header.Tempo);
                    writer.WriteBoolean("doubleBar", header.DoubleBar);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        });

    [McpServerTool(Name = "save_song"), Description("Write the song as a Guitar Pro 5 file. Underfull and empty measures are padded with rests in the file only. Needs at least one track and one measure. Overwrites an existing file and adds no extension, so use a .gp5 name.")]
    public string SaveSong([Description("Target file path (the parent folder is created).")] string path) =>
        Run(() =>
        {
            SaveResult result;
            try
            {
                result = state.Editor.Save(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw new McpException($"Cannot write '{path}': {ex.Message}");
            }

            var text = $"written: {result.Path}";
            if (result.Padded.Count > 0)
            {
                text += "\npadded: " + string.Join(", ", result.Padded.Select(p => $"{p.TrackId} m{p.MeasureIndex} (+{p.Added})"));
            }

            return text;
        });

    [McpServerTool(Name = "create_track"), Description("Create a guitar track. Returns its id (track-N).")]
    public string CreateTrack(
        [Description("Track name.")] string name,
        [Description("MIDI pitch per string, string 1 (highest) first, 1 to 7 strings. Standard guitar: [64, 59, 55, 50, 45, 40].")] int[] tuning) =>
        Run(() => state.Editor.CreateTrack(name, tuning));

    [McpServerTool(Name = "list_tracks"), Description("List tracks as compact JSON: id, name, tuning.")]
    public string ListTracks() =>
        Run(() =>
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, WriterOptions))
            {
                writer.WriteStartArray();
                foreach (var track in state.Editor.Song.Tracks)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", track.Id);
                    writer.WriteString("name", track.Name);
                    WriteTuning(writer, track);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        });

    [McpServerTool(Name = "set_tuning"), Description("Change the tuning of a track. Fails if existing notes would fall outside the new string count.")]
    public string SetTuning(
        [Description("Track id, for example track-1.")] string track_id,
        [Description("MIDI pitch per string, string 1 (highest) first, 1 to 7 strings.")] int[] tuning) =>
        Run(() =>
        {
            state.Editor.SetTuning(track_id, tuning);
            return "ok";
        });

    [McpServerTool(Name = "add_measure"), Description("Append a measure to the song (all tracks). Returns the new measure index (0-based).")]
    public string AddMeasure(
        [Description("[numerator, denominator], for example [4, 4].")] int[] time_signature,
        [Description("Tempo in bpm. Defaults to the previous measure's tempo (120 for the first).")] int? tempo = null) =>
        Run(() => state.Editor.AddMeasure(ToTimeSignature(time_signature), tempo).ToString());

    [McpServerTool(Name = "set_tempo"), Description("Set the tempo of a measure in bpm.")]
    public string SetTempo(
        [Description("Measure index (0-based).")] int measure_index,
        [Description("Tempo in bpm.")] int bpm) =>
        Run(() =>
        {
            state.Editor.SetTempo(measure_index, bpm);
            return "ok";
        });

    [McpServerTool(Name = "set_time_signature"), Description("Set the time signature of a measure. Warns when an existing measure becomes overfull.")]
    public string SetTimeSignature(
        [Description("Measure index (0-based).")] int measure_index,
        [Description("[numerator, denominator], for example [3, 4].")] int[] time_signature) =>
        Run(() =>
        {
            var warnings = state.Editor.SetTimeSignature(measure_index, ToTimeSignature(time_signature));
            return Join("ok", warnings);
        });

    [McpServerTool(Name = "add_beats"), Description(ToolDescriptions.AddBeats)]
    public string AddBeats(
        [Description("Track id, for example track-1.")] string track_id,
        [Description("Measure index (0-based).")] int measure_index,
        [Description("Beats to append, see the tool description.")] BeatDto[] beats) =>
        Run(() =>
        {
            var mapped = DtoMapper.ToBeats(beats);
            var result = state.Editor.AddBeats(track_id, measure_index, mapped);
            return Join($"added: {result.Added}", result.Warnings);
        });

    [McpServerTool(Name = "add_tex"), Description(ToolDescriptions.AddTex)]
    public string AddTex(
        [Description("Track id, for example track-1.")] string track_id,
        [Description("Measure index (0-based) where the first bar goes.")] int start_measure,
        [Description("alphaTex text, see the tool description.")] string text) =>
        Run(() =>
        {
            var result = state.Editor.AddTex(track_id, start_measure, text);
            var lines = new List<string> { $"added: {result.Added} beats in measures {result.FirstMeasure}..{result.LastMeasure}" };
            if (result.CreatedMeasures.Count > 0)
            {
                lines.Add("created measures: " + string.Join(", ", result.CreatedMeasures));
            }

            return Join(string.Join('\n', lines), result.Warnings);
        });

    [McpServerTool(Name = "clear_measure"), Description("Remove all beats of one track in one measure.")]
    public string ClearMeasure(
        [Description("Track id, for example track-1.")] string track_id,
        [Description("Measure index (0-based).")] int measure_index) =>
        Run(() =>
        {
            state.Editor.ClearMeasure(track_id, measure_index);
            return "ok";
        });

    [McpServerTool(Name = "tuxguitar_ping"), Description("Check that the server runs. Returns ok and the server version.")]
    public string TuxguitarPing() =>
        Run(() =>
        {
            var assembly = typeof(TabTools).Assembly;
            var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString()
                ?? "unknown";
            var plus = version.IndexOf('+');
            return "ok " + (plus >= 0 ? version[..plus] : version);
        });

    private T Run<T>(Func<T> action)
    {
        lock (state.Lock)
        {
            try
            {
                return action();
            }
            catch (SongEditException ex)
            {
                throw new McpException(ex.Message);
            }
        }
    }

    private static string Join(string first, IReadOnlyList<string> warnings) =>
        warnings.Count == 0 ? first : first + "\n" + string.Join('\n', warnings);

    private static TimeSignature ToTimeSignature(int[]? values)
    {
        if (values is not { Length: 2 })
        {
            throw new SongEditException("time_signature must be [numerator, denominator], for example [4, 4].");
        }

        return new TimeSignature(values[0], values[1]);
    }

    private static void WriteTuning(Utf8JsonWriter writer, Track track)
    {
        writer.WriteStartArray("tuning");
        foreach (var pitch in track.Tuning)
        {
            writer.WriteNumberValue(pitch);
        }

        writer.WriteEndArray();
    }
}
