using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Newtonsoft.Json;

namespace RaidsRewritten.Cutscenes;

public sealed class CutsceneDefinition
{
    public const float EncounterDuration = 1160f / 30 + 0.25f;
    public int Version = 2;
    public string Name = "Perfect Alexander transformation";
    public bool ReplaceOriginal;
    public float Duration = EncounterDuration;
    public bool HideHud = true;
    public bool UseCameraTrack = true;
    public List<SceneActor> Actors = [];
    public List<SceneAnimation> Animations = [];
    public List<SceneEffect> Effects = [];
    public List<SceneArena> Arena = [];
    public List<SceneMusic> Music = [];
    public List<SceneCameraKey> Camera = [];

    public CutsceneDefinition Copy() => JsonConvert.DeserializeObject<CutsceneDefinition>(JsonConvert.SerializeObject(this))!;

    public void Validate()
    {
        static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
        
        void Time(float t) { if (!float.IsFinite(t) || t < 0 || t > Duration) { throw new InvalidOperationException("Cue times must be inside the scene duration."); } }
        
        if (Version is not (1 or 2)) { throw new InvalidOperationException("Unsupported scene file version."); }
        
        if (string.IsNullOrWhiteSpace(Name)) { 
            throw new InvalidOperationException("Give the scene a name.");
        }
        
        if (!float.IsFinite(Duration) || Duration <= 0 || Duration > EncounterDuration)
        {
            throw new InvalidOperationException($"Duration must be between 0 and {EncounterDuration:F2} seconds to fit the encounter transition.");
        }

        if (Actors == null || Animations == null || Effects == null || Arena == null || Music == null || Camera == null)
        {
            throw new InvalidOperationException("Scene tracks cannot be null.");
        }

        if (Animations.Any(a => a == null) || Effects.Any(e => e == null || e.Actor == null)
            || Arena.Any(a => a == null) || Music.Any(m => m == null) || Camera.Any(k => k == null))
        {
            throw new InvalidOperationException("Scene entries and effect bindings cannot be null.");
        }

        if (Actors.Count > 16 || Actors.Any(a => a == null || string.IsNullOrWhiteSpace(a.Id)) || Actors.Select(a => a.Id).Distinct().Count() != Actors.Count)
        {
            throw new InvalidOperationException("Use up to 16 actors with unique, nonempty IDs.");
        }

        foreach (var a in Actors)
        {
            Time(a.Start); Time(a.End);
            if (a.End < a.Start || a.Model <= 0 || !Finite(a.Position) || !float.IsFinite(a.Rotation) || !float.IsFinite(a.Scale) || a.Scale <= 0)
            {
                throw new InvalidOperationException($"Invalid model, transform or lifetime for actor {a.Id}.");
            }
        }

        SceneActor Actor(string id) => Actors.Find(a => a.Id == id) ?? throw new InvalidOperationException($"Unknown actor: {id}");
        foreach (var a in Animations)
        {
            Time(a.Time); var actor = Actor(a.Actor);
            if (a.Time < actor.Start || a.Time >= actor.End || a.Timeline == 0) {
                throw new InvalidOperationException("Animations must play during their actor's lifetime, with a nonzero timeline ID."); 
            }
        }

        foreach (var e in Effects)
        {
            Time(e.Time); Time(e.End);
            if (e.End <= e.Time || string.IsNullOrWhiteSpace(e.Path) || !e.Path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase)
                || e.Path.Contains("..") || e.Path.Contains(':') || e.Path.Contains('\\') || !Finite(e.Position))
            {
                throw new InvalidOperationException("Effects need a game .avfx path, finite position and an end after their start.");
            }

            if (e.Actor.Length > 0)
            {
                var actor = Actor(e.Actor);
                if (e.Time < actor.Start || e.End > actor.End) {
                    throw new InvalidOperationException("Attached effects must stay within their actor's lifetime.");
                }
            }
        }

        foreach (var a in Arena) { 
            Time(a.Time); if (a.Weather < -1 || a.Weather > 254 || a.Timeline > 15) {
                throw new InvalidOperationException("Arena weather must be -1 (unchanged) or 0–254; timeline slots must be 0–15.");
            } 
        }

        foreach (var m in Music) { Time(m.Time); }

        foreach (var k in Camera)
        {
            Time(k.Time);
            if (!Finite(k.Position) || !Finite(k.Target) || Vector3.DistanceSquared(k.Position, k.Target) < 0.001f
                || Vector3.Cross(k.Target - k.Position, Vector3.UnitY).LengthSquared() < 0.001f)
            {
                throw new InvalidOperationException("Camera position and target must define a finite view direction away from straight up/down.");
            }
        }

        if (Camera.Select(k => k.Time).Distinct().Count() != Camera.Count) {
            throw new InvalidOperationException("Camera keys must have distinct times.");
        }
    }

    public (Vector3 Position, Vector3 Target) CameraAt(float seconds)
    {
        SceneCameraKey? a = null, b = null;
        foreach (var key in Camera)
        {
            if (key.Time <= seconds) {
                if (a == null || key.Time > a.Time) {
                    a = key;
                }
            } else if (b == null || key.Time < b.Time) {
                b = key;
            }
        }

        if (a == null && b == null) {
            throw new InvalidOperationException("The scene has no camera keys.");
        }

        a ??= b!; b ??= a;
        if (ReferenceEquals(a, b)) {
            return (a.Position, a.Target);
        }

        var t = (seconds - a.Time) / (b.Time - a.Time);
        var position = Vector3.Lerp(a.Position, b.Position, t);
        var target = Vector3.Lerp(a.Target, b.Target, t);

        // Opposite view directions can cross even when both keys are valid
        if (Vector3.Cross(target - position, Vector3.UnitY).LengthSquared() < 0.001f) {
            target = position + (a.Target - a.Position);
        }
        return (position, target);
    }
}

public sealed class SceneActor
{
    public string Id = "actor";
    public int Model = 2784; // Perfect Alexander
    public float Scale = 0.9f;
    public Vector3 Position = new(100, 0, 100);
    public float Rotation;
    public float Start;
    public float End = CutsceneDefinition.EncounterDuration;
}
public sealed class SceneAnimation { public float Time; public string Actor = "actor"; public ushort Timeline = 4561; }
public sealed class SceneEffect
{
    public float Time;
    public float End = CutsceneDefinition.EncounterDuration;
    public string Path = "";
    public string Actor = ""; // empty = world effect, unaffected by actor visibility
    public Vector3 Position = new(100, 0, 100);
}
public sealed class SceneArena { public float Time; public int Weather = -1; public uint Instance; public uint Timeline; }
public sealed class SceneMusic { public float Time; public ushort Bgm = 726; }
public sealed class SceneCameraKey { public float Time; public Vector3 Position = new(100, 12, 124); public Vector3 Target = new(100, 4, 100); }
