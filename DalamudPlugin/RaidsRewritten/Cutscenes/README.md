# Cutscene development

Open **TEA Rewritten -> Open cutscene editor**, or use `/rr cutscene`.

The first scene is the Perfect Alexander transformation. The editor changes its
composition using existing game models, ActionTimeline animations, AVFX effects,
arena animations, lighting, music and camera keys. It does not author skeletal
animation clips. Track times are seconds; camera keys interpolate linearly.

## Edit and preview

1. Edit actor models/transforms/lifetimes and their animation cues. Actor IDs bind
   animation and effect tracks to actors. A World effect keeps playing while a
   model is hidden by its animation.
2. Edit camera keys, arena/weather cues and music cues. Entries execute in time
   order even when listed out of order in the editor.
3. **Save draft** persists the working scene across plugin/game restarts.
4. **Preview draft in TEA** uses the inn-only Hyperborea preview and a copy of the
   current draft. Editing while it plays affects the next preview. Disable
   **Hide HUD** to keep the editor visible. Escape or `/rr stoppreview` stops it.
   If the HUD stays hidden after returning, use Shift+Escape or `/rr stoppreview`. Hyperborea can be reloaded between previews. Wait for the return to the inn to finish first: a new instance cannot restore the previous instance's zone.

The scene duration is capped at the existing encounter transition (~38.917s).
Replacing the visuals cannot delay the server's combat timeline.

## Publish and ship

**Publish saved replacement locally** saves the draft, validates its structure,
and creates a separate published snapshot. With **Use published replacement in
the real encounter** enabled, that snapshot replaces the native transformation
on the next pull. Publishing is disabled during playback/combat.

The encounter player preloads the published scene before intercepting the native
show requests. If it is not ready when the transformation begins, the original
scene plays for that pull. Encounter playback uses no map switching or Hyperborea.
It releases its actors and camera, restores the previous HUD visibility and
resumes final-phase arena/music state on completion or cancellation.

**Export published scene for plugin** writes the published JSON to the plugin
configuration's `Cutscenes/Exports` directory. Copy it into:

```
DalamudPlugin/RaidsRewritten/Resources/Cutscenes/tea-perfect-alexander.json
```

Commit that file and build/distribute the plugin. Resources are included by the
existing project content glob. A fresh installation loads the bundled revision;
a developer's local publication takes precedence. The bundled baseline has
`ReplaceOriginal: false`, while a published export sets it to `true`.

Only clients running the replacement see it. No game archive or server data is
modified. Changing a draft does not change the published revision.

## Files

Under the plugin configuration directory:

* `Cutscenes/Drafts/tea-perfect-alexander.json`: working scene.
* `Cutscenes/Published/tea-perfect-alexander.json`: local encounter replacement.
* `Cutscenes/Exports/tea-perfect-alexander.json`: distributable publication.

The editor displays each absolute path with a copy button. Saves use a temporary
file and replace the previous JSON only after serialization succeeds. Invalid
local files fall back to the bundled/published revision and display an error.

## Verification

Run `dotnet run --project Tests/Cutscenes/Cutscenes.csproj` from the repository
root. These checks exercise persistence, export/install, immutable playback
snapshots, camera interpolation, input validation and the actual player and
encounter-controller sources against simulated native services. They cannot
verify native rendering or a real eight-player encounter; those require in-game
preview and encounter testing.
