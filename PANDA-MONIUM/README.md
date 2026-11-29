# PANDA-MONIUM

**Game Jam 2: Adversarial Interfaces.** A 3D rhythm game in a low-poly jungle, where a mischievous panda
sabotages the interface you rely on.

## Group members

- Clarence Ang (hosts the repository)
- Mo David
- Nathaniel Irvin Adiong
- Mariella Jeanne Dellosa

## Description

PANDA-MONIUM is a four-lane rhythm game played in a little low-poly jungle clearing, where notes slide down
a wooden highway towards keycaps labelled A, S, D and F, and you press each key as its note reaches the hit
line. The catch is the panda sitting on the tree stump at the end of the highway: it is NOT on your side,
and through the 74-second song it attacks the very interface you are reading. It turns round and shakes its
bum, then makes the lanes hop into new places (so "A is on the left" stops being true); it hops off its
stump, waddles round the fences and rocks with a wooden board and slaps it over one of your key labels; and
it shushes you before muffling the music, so you can't lean on the beat. Every trick is announced (the
panda's own animation, a sound and a banner) and always fair: keys stay with their colours, the covered key
is still inferable, and the notes on screen are always right. Survive to the end for your score, accuracy,
max combo and grade.

## Playing the packaged build

Unzip the build and run `PANDA-MONIUM.exe` (Windows 64-bit). It opens on the start screen: **Play**, the
volume slider, *Audio sabotage: Full / Reduced / Off* and *Timing: Normal / Relaxed*. To make a new build,
use **PANDA-MONIUM → Build Windows Player** in the editor, or run
`Unity.exe -batchmode -quit -projectPath . -executeMethod Pandamonium.EditorTools.PlayerBuild.BuildWindowsFromCommandLine`.
It writes `Builds/Windows/` (not in git); zip that folder, leaving out the
`PANDA-MONIUM_BackUpThisFolder_ButDontShipItWithYourGame` folder.

## Deliverables

- **Source:** this folder (Unity project), with the README you're reading.
- **Packaged build:** see *Playing the packaged build* below (Windows 64-bit, built from the editor or the command line).
- **Technical slide deck:** a 12-slide deck (theme, gameplay impact, architecture, fairness rules, the navigation,
  audio and particle features with code snippets, testing), kept as a slide deck that exports to
  PowerPoint or PDF.

## Controls

| Action | Key |
|---|---|
| Hit the four lanes (left to right) | A, S, D, F |
| Pause / resume | Esc |
| Restart (only while paused or on the results screen) | R |
| Menus | Mouse, or arrow keys + Enter |

All bindings live in one place: `Assets/Input/PandamoniumControls.inputactions`. Change a key there and the
lane keycaps, button captions and controls text follow automatically.

## Running it

- **Unity:** 6000.6.0f1 (Unity 6), Universal Render Pipeline, Input System only.
- **Open it:** Unity Hub → Add → select this folder, open `Assets/Scenes/Pandamonium.unity`, press Play.

## How the scene is made (read before editing the scene)

`Assets/Scenes/Pandamonium.unity` is **generated** by `Assets/Editor/SceneBuilder/` (menu
**PANDA-MONIUM → Rebuild Scene**). The builder stays the source of truth: rebuilding overwrites the scene
file, so change the builder code, not the scene (hand edits are lost on the next rebuild). That keeps the
scene reproducible from code and reviewable in diffs. Every cross-object reference is a visible serialized
field, and the build fails if any of them is left empty. The NavMesh is baked by the same rebuild.

The low-poly meshes (`Assets/Art/Meshes`) and flat-colour materials (`Assets/Art/Materials`) are generated
by the same builder. Sounds are synthesised by `Tools/generate_audio.py` (`python Tools/generate_audio.py`).

## Project layout

```
Assets/
  Art/            Generated low-poly meshes and flat-colour URP materials
  Audio/          Generated WAVs: Music/JungleGroove.wav (the song), Sfx/ (UI click, hit/miss, panda cues)
  Charts/         JungleGroove.json (the note chart)
  Editor/         Scene builder and preview tool (editor only)
  Input/          PandamoniumControls.inputactions (every key binding)
  Prefabs/        Note.prefab (generated)
  Scenes/         Pandamonium.unity and Pandamonium_NavMesh.asset (both generated)
  Scripts/        Game code, one assembly (Pandamonium.asmdef)
    Core/           GameFlowController (Menu/Playing/Paused/Results), RhythmClock (song time)
    Feedback/       ParticleFeedback (hit/miss particles), SfxPlayer (hit/miss sounds, panda cues)
    Input/          InputController
    Lanes/          LaneController (lane slots and the lane-shift hop), LaneView
    Panda/          PandaAnimatorController (idle bob, butt-shake, taunt, walk, carry),
                    PandaWalker (NavMesh walks off and back onto the stump)
    Rhythm/         LevelSong, RhythmChart, NoteData, TimingWindows, ChartPlayback (judging rules),
                    HitJudge, NoteSpawner, RhythmNote, TimingSetting (Normal / Relaxed)
    Sabotage/       SabotageManager (runs the schedule), SabotagePlanner (fairness rules),
                    SabotageEffect (base), LaneShiftEffect, PromptCoverEffect (the cover-up),
                    AudioSabotageEffect (the muffle), AudioSabotageSetting (Full / Reduced / Off)
    Scoring/        ScoreManager, ScoreRules (the policy), ScoreTracker (the run's stats), ScoreText
    UI/             ScreenUI, HudUI (progress), FeedbackUI (judgements, combo, score card),
                    SabotageHud (sabotage banner), ResultsUI, VolumeSetting, AudioSabotageButton,
                    TimingButton, UiAudio
  Tests/          EditMode and PlayMode tests
  TextMesh Pro/   TextMesh Pro essential resources
Tools/            generate_audio.py (song, chart and sound effects)
```

## Song, chart and timing

- **Song time** comes from `RhythmClock`, which follows the audio DSP clock (the music is started with
  `PlayScheduled`), smooths between audio buffer updates, and subtracts the mixer's output latency so it
  matches what the player hears. Nothing in a run uses `Time.time`. Pausing stops the clock and music;
  resuming restarts the music from the exact paused sample.
- **The chart** (`Assets/Charts/JungleGroove.json`) lists notes by beat and lane:
  `{ "title": ..., "bpm": 120, "offsetSeconds": 0.0, "notes": [ { "beat": 8, "lane": 1 }, ... ] }`.
  Hit time = `offsetSeconds + beat * 60 / bpm`. Lanes are 0..3, left to right at rest. Keep notes in the
  same lane at least 0.32 s apart (a test checks this). `Tools/generate_audio.py` writes the song and the
  chart from the same note lists, so they always line up. To use another song, replace the WAV and the
  JSON at the same paths (or change `SongPath` / `ChartPath` in the scene builder) and rebuild the scene;
  the `Systems/Song` object (`LevelSong`) is where the level reads them from.
- **Judging** (`HitJudge` Inspector, defaults): Perfect within ±0.08 s, Good within ±0.16 s. A press
  0.16–0.22 s early counts as a Miss for that note (so mashing doesn't pay); earlier presses are ignored.
  A note nobody hits becomes a Miss 0.16 s after its time, and when the song ends every note still
  unjudged becomes a Miss before the results screen appears. Each note is judged exactly once and each
  press judges at most one note, in its own lane only. A press that judges nothing breaks the combo and costs 20 points.
- **Timing option** (start screen, remembered): *Timing: Normal / Relaxed*. Relaxed widens every window by
  half (Perfect ±0.12 s, Good ±0.24 s) for practice; it applies from the next run, and the results screen
  notes "(Relaxed timing)".
- **Note speed**: `NoteSpawner` → *Travel Time* (seconds from appearing to reaching the hit line).
- **Audio latency**: the project uses the "Good latency" DSP buffer (512). The results screen shows
  your average timing. If it reads about the same "N ms late" run after run on a setup, raise
  `RhythmClock` → *Extra Output Latency* by N ms, in seconds (40 ms late → 0.04). It can't go below 0:
  a steady *early* average is the player anticipating, not audio latency.

## Scoring

Tunable on `Systems/Score` (`ScoreManager` → *Rules*). Stats change only when a note is judged.

| | |
|---|---|
| Points | Perfect 100, Good 60, Miss 0. No combo multiplier. A wrong key (a press with no note in range in that lane) costs 20 points; the score never goes below 0. |
| Combo | +1 for each Perfect or Good; any Miss resets it to 0, and so does a wrong key (it shows MISS WRONG KEY -20). So mashing every key can't keep a combo going, and each extra key pressed costs points. Max combo is the longest run. |
| Accuracy | (Perfect + Good) ÷ notes judged so far, shown rounded down to 0.1%. Every note is judged by the end, so the final accuracy is (Perfect + Good) ÷ total notes. Perfect vs Good timing counts in the score, not in accuracy. |
| Grade | From the final accuracy: S ≥ 95%, A ≥ 85%, B ≥ 70%, C ≥ 50%, otherwise D. |

**Feedback:** each judgement pops a PERFECT / GOOD / MISS word (with EARLY or LATE when the press was
off), the combo shows from 2 hits in a row, and the score card (top left) shows score and accuracy.
Every Perfect or Good bursts lane-coloured low-poly confetti from that lane's receptor (more, with
cream sparkles, for a Perfect), and a Miss leaves a small grey puff. Each lane has one particle system,
created with the scene, that every burst reuses, so nothing is instantiated during play.

**Sounds** (`Systems/Sfx` → `SfxPlayer`): a wood-block tick on every hit (brighter for a Perfect), a dull
"bonk" on a miss, and the panda's cues: a giggle with the butt-shake, a whoosh and a slap (plus a puff
of dust) for the board, and a "shhh" before the muffle. These play on their own audio source, not the
music's, so the muffle never dulls them. All sounds are synthesised by `Tools/generate_audio.py`.

## The panda's sabotage

`Systems/Sabotage` → `SabotageManager` runs a fixed schedule (song seconds), so every run of the level
plays out the same way. Each entry names an effect, when the panda starts warning, when the effect
applies, when it is undone, and an effect-specific variant. Each sabotage goes **warning → active →
recovering → back to normal**, one at a time, timed by song time (so pausing freezes it). A new run
and the end of the song put everything back to normal immediately.

Fairness rules (`SabotageManager` → *Rules*), checked by `SabotagePlanner` when a run starts:

- at least 1.5 s of warning before an effect applies, and 1 s of calm between sabotages;
- an effect can't repeat within its cooldown (6 s by default);
- effects that move what the player is reading (the lane shift) only move in a note-free gap: no note
  due from 0.2 s before the move starts until 0.3 s after it ends, so no hit window is ever disturbed.
  A move scheduled too close to a note is pushed back to the next such gap (up to 3 s). An entry that
  still breaks a rule is skipped with a warning in the Console.

**Lane Shift.** The panda turns round and shakes its bum (the warning; the banner says *LANE SHIFT
INCOMING!*). Then the lanes hop to new places and the panda laughs. Each lane keeps its colour, key
label, notes and particles, and keys always hit their own lane, so the right key is the one printed
on the lane the note is in; only "A is on the left" muscle memory is wrong. The banner shows how long
is left, and the lanes hop home at the end. Patterns (the schedule's variant): 0 = swap pairs
(S A F D), 1 = mirror (F D S A), 2 = rotate right (F A S D).

**Cover-Up (prompt cover).** The panda picks up its wooden board, hops off the stump and walks round the
fence and rocks to a spot beside the highway (the banner says *COVER-UP INCOMING!*). It flings the board,
which slaps down over one keycap's letter, then gloats and walks back to its stump. Only the letter is
hidden: a rim of the keycap's colour, the receptor, the lane and its notes stay visible, and the lanes
are in their usual A S D F order, so the covered key is still the one for that colour and place. The key
works exactly as before. When it ends, the board flies back to the stump and the letter reappears. The
schedule's variant is the lane to cover (0–3). Its cooldown is 2 s, so it can return for the second half
of the chorus.

The board's flight follows song time (it freezes with a pause and lands at the same moment every run).
The walk is real NavMesh pathfinding (see below), timed to arrive before the throw.

**Muffle (audio sabotage).** The panda puts a paw to its mouth and goes "shhh" (the warning; *MUFFLE
INCOMING!*). Then the music fades to muffled and quieter, as if through a wall, and fades back at the
end. Only the sound changes: the song keeps playing in time (no pitch or speed tricks, which would pull
it off the song clock), the notes are untouched and judging never listens to the audio, so the hint is
*Trust the notes, not your ears*. It's a low-pass filter on the music source plus a volume factor, both
eased by song time; when it ends (or a run restarts, or the song ends) the filter is switched off and the
exact original volume is put back.

**Audio sabotage setting.** The start and pause screens have an *Audio sabotage: Full / Reduced / Off*
button (remembered between sessions). Reduced is a light muffle (about 40% strength); Off leaves the
music alone, though the panda still warns and the banner still shows. Changing it from the pause screen
applies to a muffle already in progress.

The level's schedule (written in `Assets/Editor/SceneBuilder/PandamoniumSceneBuilder.Sabotage.cs`;
each lane move sits in one of the chart's one-second gaps):

| | Effect | Warning | Applies | Undone | Variant |
|---|---|---|---|---|---|
| 1 | Lane shift | 8.2 s | 10.22 s | 18.22 s | swap pairs |
| 2 | Cover-up | 19.7 s | 23.5 s | 28.0 s | S |
| 3 | Cover-up | 30.6 s | 33.75 s | 38.4 s | D |
| 4 | Lane shift | 40.2 s | 42.22 s | 60.22 s | mirror |
| 5 | Muffle | 61.7 s | 64.0 s | 70.0 s | (none) |

The muffle clears before the last chords. **If you change the song or chart, rewrite this schedule too**; the planner keeps moves fair, but the moments it picks may no longer suit the music.

**Navigation.** The panda gets around with Unity's NavMesh (AI Navigation package). The builder bakes
`Pandamonium_NavMesh.asset` from the ground (`NavMeshSurface` on `World`); the highway, stump, trees,
bamboo, rocks, bushes and the two fences are marked *Not Walkable* (`NavMeshModifier`), and the lanes,
panda and board are left out. The stump isn't on the NavMesh, so `PandaWalker` hops the panda down to a
landing spot (`World/PandaPaths`), then its `NavMeshAgent` follows the path round the fence and rock to
the throwing spot. It sets the walking speed from the path length so it arrives just before the throw,
whatever route the NavMesh finds. Pausing freezes it (scaled time), and a new run or the song ending
puts it straight back on the stump.

**The panda** (`PandaAnimatorController`) is animated by posing its pivots in code (no animation
assets): it bobs on the beat, does the butt-shake as the warning, waddles when it walks, holds the board
over its head, shushes before the muffle, and taunts when a sabotage lands or when you break a combo of 10 or more.

## Tests

In the editor: **Window → General → Test Runner**, then run **EditMode** and **PlayMode**. The Input
System's own package tests also appear there because the project uses its test fixture; ours are in the
`Pandamonium.Tests.*` assemblies.

From the command line (close the editor first; `-assemblyNames` skips the Input System's package tests):

```
Unity.exe -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -assemblyNames Pandamonium.Tests.PlayMode -testResults playmode.xml
Unity.exe -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -assemblyNames Pandamonium.Tests.EditMode -testResults editmode.xml
```

Other headless commands:

```
# Rebuild the scene
Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod Pandamonium.EditorTools.PandamoniumSceneBuilder.BuildFromCommandLine
# Render PNG previews of each screen into Logs/Preview (needs a GPU, so no -nographics).
# Don't point -previewDir into Temp/: Unity empties it on quit.
Unity.exe -batchmode -quit -projectPath . -executeMethod Pandamonium.EditorTools.ScenePreview.CaptureFromCommandLine -previewDir Logs/Preview
```
