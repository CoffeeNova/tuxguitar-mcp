// Ported from PyGuitarPro 0.11 guitarpro/gp5.py, gp4.py, gp3.py and models.py defaults (LGPL-3.0-only).
using System.Numerics;
using TuxGuitar.Gp5.Model;

namespace TuxGuitar.Gp5.Writing;

/// <summary>
/// Writes a <see cref="Song"/> as a Guitar Pro 5.10 file, byte for byte like PyGuitarPro 0.11 does for a song that
/// uses default values for everything the model does not carry (page setup, lyrics, RSE, directions, MIDI channels).
/// Precondition: at least one track and one measure, every measure has at least one beat, no measure is overfull.
/// </summary>
public static class Gp5Writer
{
    private const string VersionString = "FICHIER GUITAR PRO v5.10";
    private const int MaxVoices = 2;

    // GuitarPro MIDI channels 0..63 without the percussion channels (channel % 16 == 9).
    private static readonly int[] TrackChannels = Enumerable.Range(0, 64).Where(c => c % 16 != 9).ToArray();

    public static void Write(Song song, Stream output)
    {
        Validate(song);
        var w = new Gp5BinaryWriter(output);

        w.WriteByteSizeString(VersionString, 30);
        WriteInfo(w, song);
        WriteLyrics(w);
        WriteRseMasterEffect(w);
        WritePageSetup(w);

        w.WriteIntByteSizeString("Moderate"); // tempo name
        w.WriteI32(song.Headers[0].Tempo);
        w.WriteBool(false); // hide tempo
        w.WriteI8(0); // key signature (C major)
        w.WriteI32(0); // octave

        WriteMidiChannels(w);
        WriteDirections(w);
        w.WriteI32(0); // master reverb

        w.WriteI32(song.Headers.Count);
        w.WriteI32(song.Tracks.Count);

        WriteMeasureHeaders(w, song.Headers);
        WriteTracks(w, song.Tracks);
        WriteMeasures(w, song);
    }

    private static void Validate(Song song)
    {
        if (song.Tracks.Count == 0 || song.Headers.Count == 0)
        {
            throw new InvalidOperationException("The song needs at least one track and one measure.");
        }

        if (song.Tracks.Count > TrackChannels.Length)
        {
            throw new InvalidOperationException($"At most {TrackChannels.Length} tracks can be written (one MIDI channel each).");
        }

        foreach (var track in song.Tracks)
        {
            if (track.Measures.Count != song.Headers.Count)
            {
                throw new InvalidOperationException($"{track.Id} has {track.Measures.Count} measures, the song has {song.Headers.Count}.");
            }

            if (track.Tuning.Count is < 1 or > 7)
            {
                throw new InvalidOperationException($"{track.Id} has {track.Tuning.Count} strings (allowed: 1..7).");
            }

            for (var m = 0; m < track.Measures.Count; m++)
            {
                var measure = track.Measures[m];
                if (measure.Beats.Count == 0)
                {
                    throw new InvalidOperationException($"Measure {m} of {track.Id} is empty.");
                }

                if (measure.Filled > song.Headers[m].TimeSignature.Length)
                {
                    throw new InvalidOperationException($"Measure {m} of {track.Id} is overfull.");
                }
            }
        }
    }

    private static void WriteInfo(Gp5BinaryWriter w, Song song)
    {
        w.WriteIntByteSizeString(song.Title);
        w.WriteIntByteSizeString(""); // subtitle
        w.WriteIntByteSizeString(song.Artist);
        w.WriteIntByteSizeString(""); // album
        w.WriteIntByteSizeString(""); // words
        w.WriteIntByteSizeString(""); // music
        w.WriteIntByteSizeString(""); // copyright
        w.WriteIntByteSizeString(""); // tabbed by
        w.WriteIntByteSizeString(""); // instructions
        w.WriteI32(0); // notice line count
    }

    private static void WriteLyrics(Gp5BinaryWriter w)
    {
        w.WriteI32(0); // track choice
        for (var i = 0; i < 5; i++)
        {
            w.WriteI32(1); // starting measure
            w.WriteIntSizeString("");
        }
    }

    private static void WriteRseMasterEffect(Gp5BinaryWriter w)
    {
        w.WriteI32(100); // volume
        w.WriteI32(0);
        WriteEqualizer(w, 10);
    }

    private static void WriteEqualizer(Gp5BinaryWriter w, int knobs)
    {
        for (var i = 0; i < knobs; i++)
        {
            w.WriteI8(0);
        }

        w.WriteI8(0); // gain
    }

    private static void WritePageSetup(Gp5BinaryWriter w)
    {
        w.WriteI32(210);
        w.WriteI32(297);
        w.WriteI32(10); // margin left
        w.WriteI32(10); // margin right
        w.WriteI32(15); // margin top
        w.WriteI32(10); // margin bottom
        w.WriteI32(100); // score size proportion in percent
        w.WriteU8(0xFF); // header and footer elements
        w.WriteU8(0x01);
        w.WriteIntByteSizeString("%title%");
        w.WriteIntByteSizeString("%subtitle%");
        w.WriteIntByteSizeString("%artist%");
        w.WriteIntByteSizeString("%album%");
        w.WriteIntByteSizeString("Words by %words%");
        w.WriteIntByteSizeString("Music by %music%");
        w.WriteIntByteSizeString("Words & Music by %WORDSMUSIC%");
        w.WriteIntByteSizeString("Copyright %copyright%");
        w.WriteIntByteSizeString("All Rights Reserved - International Copyright Secured");
        w.WriteIntByteSizeString("Page %N%/%P%");
    }

    private static void WriteMidiChannels(Gp5BinaryWriter w)
    {
        // Every track channel carries the PyGuitarPro MidiChannel defaults, so all 64 records are identical
        // except that unused percussion channels write instrument -1.
        for (var channel = 0; channel < 64; channel++)
        {
            w.WriteI32(channel % 16 == 9 ? -1 : 25); // instrument
            w.WriteI8(13); // volume 104
            w.WriteI8(8); // balance 64
            w.WriteI8(0); // chorus
            w.WriteI8(0); // reverb
            w.WriteI8(0); // phaser
            w.WriteI8(0); // tremolo
            w.Placeholder(2);
        }
    }

    private static void WriteDirections(Gp5BinaryWriter w)
    {
        for (var i = 0; i < 19; i++)
        {
            w.WriteI16(-1);
        }
    }

    private static void WriteMeasureHeaders(Gp5BinaryWriter w, List<MeasureHeader> headers)
    {
        MeasureHeader? previous = null;
        foreach (var header in headers)
        {
            var ts = header.TimeSignature;
            var flags = 0;
            if (previous is null)
            {
                flags |= 0x01 | 0x02 | 0x40; // time signature and key signature are always written for the first header
            }
            else
            {
                if (ts.Numerator != previous.TimeSignature.Numerator)
                {
                    flags |= 0x01;
                }

                if (ts.Denominator != previous.TimeSignature.Denominator)
                {
                    flags |= 0x02;
                }
            }

            if (header.DoubleBar)
            {
                flags |= 0x80;
            }

            if (previous is not null)
            {
                w.Placeholder(1);
            }

            w.WriteU8(flags);
            if ((flags & 0x01) != 0)
            {
                w.WriteI8(ts.Numerator);
            }

            if ((flags & 0x02) != 0)
            {
                w.WriteI8(ts.Denominator);
            }

            if ((flags & 0x40) != 0)
            {
                w.WriteI8(0); // key signature C major
                w.WriteI8(0);
            }

            if ((flags & 0x03) != 0)
            {
                for (var i = 0; i < 4; i++)
                {
                    w.WriteU8(2); // default beams
                }
            }

            w.Placeholder(1); // no repeat alternative
            w.WriteU8(0); // triplet feel: none
            previous = header;
        }
    }

    private static void WriteTracks(Gp5BinaryWriter w, List<Track> tracks)
    {
        for (var i = 0; i < tracks.Count; i++)
        {
            WriteTrack(w, tracks[i], i);
        }

        w.Placeholder(1);
    }

    private static void WriteTrack(Gp5BinaryWriter w, Track track, int index)
    {
        if (index == 0)
        {
            w.Placeholder(1);
        }

        w.WriteU8(0x08); // visible
        w.WriteByteSizeString(track.Name, 40);
        w.WriteI32(track.Tuning.Count);
        for (var i = 0; i < 7; i++)
        {
            w.WriteI32(i < track.Tuning.Count ? track.Tuning[i] : 0);
        }

        w.WriteI32(1); // port
        var channel = TrackChannels[index];
        w.WriteI32(channel + 1);
        w.WriteI32(channel + 1); // effect channel
        w.WriteI32(24); // fret count
        w.WriteI32(0); // capo offset
        w.WriteU8(255); // color red
        w.WriteU8(0);
        w.WriteU8(0);
        w.Placeholder(1);

        w.WriteI16(0x0001 | 0x0002 | 0x0040); // tablature, notation, diagram list
        w.WriteU8(0); // auto accentuation
        w.WriteU8(0); // bank
        w.WriteU8(0); // humanize
        var clefTranspose = track.Tuning[^1] < 35 ? 12 : 0;
        w.WriteI32(clefTranspose);
        w.WriteI32(clefTranspose);
        w.WriteI32(100);
        w.Placeholder(12);
        w.WriteI32(-1); // RSE instrument
        w.WriteI32(-1);
        w.WriteI32(-1);
        w.WriteI32(-1); // effect number
        WriteEqualizer(w, 3);
        w.WriteIntByteSizeString(""); // RSE effect
        w.WriteIntByteSizeString(""); // RSE effect category
    }

    private static void WriteMeasures(Gp5BinaryWriter w, Song song)
    {
        for (var m = 0; m < song.Headers.Count; m++)
        {
            foreach (var track in song.Tracks)
            {
                var measure = track.Measures[m];
                w.WriteI32(measure.Beats.Count);
                foreach (var beat in measure.Beats)
                {
                    WriteBeat(w, beat, track);
                }

                // GP5 stores two voices per measure, the second one stays empty.
                for (var voice = 1; voice < MaxVoices; voice++)
                {
                    w.WriteI32(0);
                }

                w.WriteU8(0); // line break: none
            }
        }
    }

    private static void WriteBeat(Gp5BinaryWriter w, Beat beat, Track track)
    {
        var duration = beat.Duration;
        var flags = 0;
        if (duration.Dotted)
        {
            flags |= 0x01;
        }

        if (beat.TempoChange is not null)
        {
            flags |= 0x10;
        }

        if (duration.Tuplet is not null)
        {
            flags |= 0x20;
        }

        if (beat.IsRest)
        {
            flags |= 0x40;
        }

        w.WriteU8(flags);
        if ((flags & 0x40) != 0)
        {
            w.WriteU8(2); // status: rest
        }

        w.WriteI8(BitOperations.Log2((uint)duration.Value) - 2);
        if (duration.Tuplet is { } tuplet)
        {
            if (!Tuplet.IsSupported(tuplet.Enters, tuplet.Times))
            {
                throw new InvalidOperationException($"Tuplet {tuplet.Enters}:{tuplet.Times} cannot be stored in GP5.");
            }

            w.WriteI32(tuplet.Enters);
        }

        if (beat.TempoChange is { } tempo)
        {
            WriteTempoChange(w, tempo);
        }

        WriteNotes(w, beat, track);
        w.WriteI16(0); // display flags
    }

    private static void WriteTempoChange(Gp5BinaryWriter w, int tempo)
    {
        w.WriteI8(-1); // instrument
        w.WriteI32(-1); // RSE instrument
        w.WriteI32(-1);
        w.WriteI32(-1);
        w.WriteI32(-1);
        for (var i = 0; i < 6; i++)
        {
            w.WriteI8(-1); // volume, balance, chorus, reverb, phaser, tremolo
        }

        w.WriteIntByteSizeString(""); // tempo name
        w.WriteI32(tempo);
        w.WriteI8(0); // tempo change duration
        w.WriteBool(false); // hide tempo
        w.WriteU8(0); // flags
        w.WriteI8(-1); // wah
        w.WriteIntByteSizeString(""); // RSE effect
        w.WriteIntByteSizeString(""); // RSE effect category
    }

    private static void WriteNotes(Gp5BinaryWriter w, Beat beat, Track track)
    {
        var stringFlags = 0;
        foreach (var note in beat.Notes)
        {
            stringFlags |= 1 << (7 - note.String);
        }

        w.WriteU8(stringFlags);
        foreach (var note in beat.Notes.OrderBy(n => n.String))
        {
            WriteNote(w, note, track);
        }
    }

    private static void WriteNote(Gp5BinaryWriter w, Note note, Track track)
    {
        var hasEffects = HasEffects(note);
        var flags = 0x20; // note type and fret are always written
        if (note.Ghost)
        {
            flags |= 0x04;
        }

        if (hasEffects)
        {
            flags |= 0x08;
        }

        w.WriteU8(flags);
        w.WriteU8(note.Tie ? 2 : note.Dead ? 3 : 1);
        w.WriteI8(note.Tie ? 0 : note.Fret);
        w.WriteU8(0); // flags 2
        if (hasEffects)
        {
            WriteNoteEffects(w, note, track);
        }
    }

    private static bool HasEffects(Note note) =>
        note.Bend is { Count: > 0 } || note.Hammer || note.LetRing || note.Staccato || note.PalmMute
        || note.TremoloPicking is not null || note.Slide || note.Harmonic != HarmonicKind.None || note.Vibrato;

    private static void WriteNoteEffects(Gp5BinaryWriter w, Note note, Track track)
    {
        var flags1 = 0;
        if (note.Bend is { Count: > 0 })
        {
            flags1 |= 0x01;
        }

        if (note.Hammer)
        {
            flags1 |= 0x02;
        }

        if (note.LetRing)
        {
            flags1 |= 0x08;
        }

        var flags2 = 0;
        if (note.Staccato)
        {
            flags2 |= 0x01;
        }

        if (note.PalmMute)
        {
            flags2 |= 0x02;
        }

        if (note.TremoloPicking is not null)
        {
            flags2 |= 0x04;
        }

        if (note.Slide)
        {
            flags2 |= 0x08;
        }

        if (note.Harmonic != HarmonicKind.None)
        {
            flags2 |= 0x10;
        }

        if (note.Vibrato)
        {
            flags2 |= 0x40;
        }

        w.WriteI8(flags1);
        w.WriteI8(flags2);

        if ((flags1 & 0x01) != 0)
        {
            WriteBend(w, note.Bend!);
        }

        if ((flags2 & 0x04) != 0)
        {
            w.WriteI8(note.TremoloPicking!.Value);
        }

        if ((flags2 & 0x08) != 0)
        {
            w.WriteU8(0x02); // legato slide
        }

        if ((flags2 & 0x10) != 0)
        {
            WriteHarmonic(w, note, track);
        }
    }

    private static void WriteBend(Gp5BinaryWriter w, IReadOnlyList<BendPoint> points)
    {
        w.WriteI8(1); // bend type: bend
        w.WriteI32(0); // bend value
        w.WriteI32(points.Count);
        foreach (var point in points)
        {
            w.WriteI32(point.Position * 5); // position * 60 / 12
            w.WriteI32(point.Value * 25);
            w.WriteBool(false); // vibrato
        }
    }

    private static void WriteHarmonic(Gp5BinaryWriter w, Note note, Track track)
    {
        if (note.Harmonic == HarmonicKind.Natural)
        {
            w.WriteI8(1);
            return;
        }

        // PyGuitarPro fills a missing pitch class with the sounding note, one octave up (ottava).
        var semitone = (note.Fret + track.Tuning[note.String - 1]) % 12;
        var sharp = semitone is 1 or 3 or 6 or 8 or 10;
        w.WriteI8(2);
        w.WriteU8(sharp ? semitone - 1 : semitone);
        w.WriteI8(sharp ? 1 : 0);
        w.WriteU8(1);
    }
}
