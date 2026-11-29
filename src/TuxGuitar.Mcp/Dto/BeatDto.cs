using System.Text.Json;

namespace TuxGuitar.Mcp.Dto;

/// <summary>Every parameter except <paramref name="Duration"/> has a default so the advertised JSON schema marks it optional. A missing <paramref name="Notes"/> is a rest.</summary>
public sealed record BeatDto(string Duration, bool? Dotted = null, int[]? Tuplet = null, NoteDto[]? Notes = null);

/// <summary>Every parameter except <paramref name="String"/> has a default so the advertised JSON schema marks it optional.</summary>
public sealed record NoteDto(
    int String,
    int? Fret = null,
    bool? Tie = null,
    bool? Vibrato = null,
    bool? Hammer = null,
    bool? PalmMute = null,
    bool? TremoloPicking = null,
    bool? DeadNote = null,
    bool? GhostNote = null,
    bool? Slide = null,
    bool? LetRing = null,
    bool? Staccato = null,
    string? Harmonic = null,
    int? BendSemitones = null,
    JsonElement? Bend = null);
