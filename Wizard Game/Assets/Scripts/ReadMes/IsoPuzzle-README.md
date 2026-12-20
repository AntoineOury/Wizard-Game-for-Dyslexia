# Iso Puzzle (experimental, standalone)

A roguelike perspective puzzle, separate from the main wizard game. There is
no avatar, no inventory, and no link to the other mini-games' save data. The
player turns a small isometric room until scattered shapes line up into a
letter (the Viewfinder / Monument Valley "aha" moment). The view locks in and
the player traces the letter right over the shapes.

Lives on its own branch, `thread_iso_puzzle`.

## Main menu

The game starts in its own scene, **`Iso Puzzle Menu`**, with a random room
turning slowly behind the menu:

- **New Game** starts a fresh run (any saved run is dropped).
- **Continue** resumes the latest unfinished run. It shows which room you're
  on and is greyed out when there is nothing to continue.
- **Settings** has a master **Volume** slider (0 to 100%). It is saved and
  applied to everything the game plays through `AudioListener.volume`. The
  game has no sounds yet, so for now there is nothing to hear.
- **Quit** closes the game. In a browser build a page can't close itself, so
  it shows "To quit, close this browser tab." instead.

## Saving and pausing

- The run **autosaves** when a room appears, when a heart is lost or won back,
  and when a room is cleared. A save holds the run seed, the room number,
  hearts, the current letter and the recent letters. Rooms are generated
  from (run seed, room number), so Continue rebuilds the exact same room.
  Mid-room progress like the view angle and ink is not kept; the room starts
  fresh.
- The **pause button** (top-left corner, left of the hearts, or Esc) freezes
  the game and opens a pop-up:
  - **Save & exit** saves and returns to the main menu. Continue picks it up.
  - **Quit** returns to the main menu and **abandons** the run, so Continue
    goes grey.
  - **Cancel** closes the pop-up and the game carries on exactly as it was.
- Game over clears the save. The game-over card offers **Play again** or
  **Main menu**.

## How a run plays

1. **No intro card.** The game scene drops straight into the first room (or
   the saved one).
2. **Turn the room.** Drag left and right to turn it. From room 4 on, drag up
   and down as well, because the letter may hide higher or lower. Arrow keys
   or WASD also work. A quick flick keeps the room spinning for a moment.
   The control hints show only once each, to keep the screen clear: "Drag to
   turn the room..." in the first room, and "Drag up and down too..." in the
   first room where up and down unlocks. Other single-letter rooms show no
   hint while exploring.
3. **Find the letter.** There is no on-screen frame or meter; the shapes
   themselves are the clue.
4. **Lock in.** Let go (or release the key) close enough to the letter's
   view and leave it there for a moment (`lockInDelay`, 0.4 s, so the
   player has time to spot the letter themselves), and the room clicks onto
   the exact view. Touching the room again during that moment cancels it. The letter's task starts straight away. There is no button
   and no way back out (no "Turn again"), and a near miss costs nothing.
5. **The letter's task** depends on the room (below). A finished letter
   **cleans itself up**: piece by piece its shapes lift, spin and shrink out
   of the room. When the room is done, rooms cleared +1, a loot roll
   (step 6), then the room **refurnishes itself in place**: the leftover
   shapes tuck away, the island takes the next room's colours, and the new
   shapes pop in while the view turns gently to a new start. Nothing zooms
   out.

   **Trace rooms.** "Trace the letter!" Trace over the shapes with a finger
   or the mouse. The grade comes 1.4 s after the last stroke, so letters with
   several strokes have time to finish.
   - **Fail:** "Not quite. Follow the blue dots and try again." (no
     percentage shown). You **lose a heart**, the ink clears, and blue guide
     dots show how the letter is formed over the shapes.

   **Say rooms.** From the second room on, about 1 single-letter room in 3
   (`sayRoomChance`, 0.35) asks "Say the letter out loud!". The microphone
   listens for every letter, by name ("bee", "double u") or sound ("buh").
   - **A different letter** (say "dee" for B): "I heard "D", but this letter
     isn't D..." and you lose a heart (`wrongSpokenLetterCostsHeart`).
   - **Sound-alike letters.** Recognizers often write "em" as N and "ef" as S.
     When the browser offers several guesses, a guess matching the room's
     letter always wins (`IsoSpeech.Preferred`). If only the sound-alike is
     heard (N for M, S for F, either way round), there's no heart lost: "Was
     that M or N? They sound alike. Say it once more, slowly!" The second
     time in a row it counts as correct.
   - A status line above the hint shows what the microphone is doing.
   - **Trace instead** (bottom left) switches to tracing with no penalty.

   **Digraph rooms.** Two letters hide
   in the room, each lined up from its own angle (110° to 250° apart). The
   shapes of each letter are placed so they don't clutter the other letter's
   view.
   1. "Two letters hide in this room! Find them." The letters can be found
      in **either order**: whichever one the player lines up first locks in.
      **Trace** it, then **say it** out loud. It cleans itself up.
   2. "Now find the other letter!" Lock in, trace, say, clean up.
   3. "S and H make one sound together, like in "ship". Say it!" The player
      **says the digraph's sound**, and the room is cleared.
   - Digraphs: SH, CH, TH, WH, CK, NG (`IsoDigraphs`, with the sounds and
     the words a recognizer might write down for them). PH was dropped: its
     sound is "f", so the room ended up telling players that P says "f",
     which read as the P being called an F.
   - **When they appear:** after room `digraphStartRoom` (6), so from room 7
     on, digraph rooms are shuffled in among the single-letter rooms. The
     chance ramps from 30% to 60% over the next 10 rooms. There are never two
     digraph rooms in a row (saved with the run), and a digraph whose letters
     came up recently is passed over while another is free. No letter
     mastery is needed. `IsoProgress` still records letters traced and said,
     but nothing gates on it now.
   - Speech is unreliable on bare sounds, so a wrong digraph sound never
     costs a heart; the hint just teaches it again. **Skip** (bottom left)
     moves past a saying step with no penalty. Skipping the digraph sound
     shows it ("S and H say "sh"...") and clears the room.
   - Without speech, digraph rooms are trace, trace, and then the sound is
     shown for 3 seconds.

   Speech works in browser builds on Chrome, Edge and Safari (the browser
   asks for microphone permission) and on Windows. Where it isn't available
   (Firefox, the Mac Editor), say rooms become trace rooms.
6. **Potion loot (balanced).** After a cleared room a health potion may drop,
   but **never when hearts are full** and **never in two rooms in a row**.
   One heart down: 30% (`potionChanceOneHeartDown`). Two hearts down: 55%
   (`potionChanceTwoHeartsDown`). The last drop is part of the save, so
   Continue can't get around the rule. On a drop, the potion falls onto the
   floor where the letter was, and the game waits for the player to
   **tap/click it**. The room can still be turned meanwhile. Picked up, it
   flies into the hearts (+1).
7. **Out of hearts:** the game-over card shows rooms cleared and your best run
   (stored in PlayerPrefs under `IsoPuzzle.BestRooms`). Press **Play again**
   or **Main menu**.

## Boss rooms

Every `bossEvery` rooms (5: rooms 5, 10, 15...) the room is a boss. A
banner at the top names it and shows its health pips. Bosses use only moves
the player already knows (turn, trace, say), and they take turns. Code:
`IsoPuzzleBoss.cs` (a partial of `IsoPuzzleGame`).

- **The Word Builder** (rooms 5, 15, 25...), after Elkonin sound boxes and
  Orton-Gillingham blending. A short CVC word (cat, sun, map...) hides one
  letter per third of the turn, shuffled so turning one way doesn't spell
  it. An empty box for each letter shows under the banner. Find the letters
  in any order, trace each one and say it; its box fills and the boss loses
  a pip (letters + 1 pips). **Final hit:** "Blend the sounds and say the
  word: C-A-T". Skip (no penalty) or no speech: the game blends it
  ("C-A-T makes "cat"!") and the boss is beaten.
- **The Mirror Trickster** (rooms 10, 20...), for letter reversals. Each
  round hides one letter twice: the right way round, and a mirrored copy
  about half a turn away. The hint names the letter ("Find the E that faces
  the right way!"). Locking onto the backwards copy costs a heart and
  crumbles it; tracing the real one wins the round. `mirrorRounds` (3)
  rounds, and the room refurnishes itself between rounds. Letters used:
  B C D E F G J K L N P Q R S Z (symmetric letters are left out).

A beaten boss counts as one room cleared, plays the room fanfare, and
always drops a potion if the player is hurt (ignoring the usual cooldown).
Continue mid-boss restarts that boss from its first round.

**Testing:** set **Boss Every** to 1 on the game object: room 1 is then a
Word Builder and room 2 a Mirror Trickster.

## How the hidden letter works

The camera is **orthographic**, so sliding an object straight toward or away
from the camera does not move it on screen at all. `IsoRoomBuilder`:

1. Takes the letter's strokes from `LetterShapes`, the same stroke table the
   Creature Game's tracer uses, so the shapes and the grader always agree.
2. Cuts each stroke into short pieces and builds each one as a ProBuilder
   block, rod or wedge, with ball joints at sharp corners.
3. Pushes every piece a random distance along the target view direction,
   kept inside the room volume. From the target angle the pieces line up
   into the letter. From anywhere else they look like a scattered sculpture.
4. Adds decoy props (pillars, stairs, arches, cubes, tori, cones, balls), but
   only where they don't cover any letter's outline from that letter's view.
5. In a digraph room, each piece's depth is picked (among a few tries) so it
   also stays out of the OTHER letter's outline from the other view.

Every solid is generated at run time with ProBuilder's `ShapeGenerator`
(`IsoShapes` wraps the calls). No prefabs or authored meshes are needed.

## Difficulty curve (per room cleared)

| Knob | Start | Change | Limit |
|---|---|---|---|
| Decoy props | 5 | +2 per room | 20 |
| Tip up/down needed | no | from room `flatRooms + 1` (4) | always |
| Alignment tolerance | 7° | −0.4° per room | 4° |
| Lock-in radius | tolerance × `lockInFactor` (1.6), so 11° at the start | | |
| Letters | A–Z, random | no repeats within the last 8 | |

## Scene and files

- **Scenes:** `Assets/Scenes/Iso Puzzle Menu.unity` (one GameObject with
  `IsoMainMenu`) and `Assets/Scenes/Iso Puzzle.unity` (one GameObject with
  `IsoPuzzleGame`). Camera, light, UI, EventSystem and rooms are all created
  when play starts. Pressing Play in the game scene directly starts a new
  run, which is handy for testing.
- **Build settings:** both scenes are at the end of the list, enabled, menu
  first. Scenes are loaded by name (`IsoLaunch.MenuScene` / `GameScene`), so
  keep these names. To test the game on its own in a WebGL build, drag
  `Iso Puzzle Menu` to the top of the list (or untick the other scenes).
- **Inspector knobs on `IsoPuzzleGame`:** `seed` (0 means a new run every
  time; any other number repeats the same rooms, handy for testing), alignment
  tolerances, `lockInFactor`, `flatRooms`, trace threshold (0.6, same as the
  Creature Game), `evaluateDelay`, `sayRoomChance`, `speechLanguage`
  (en-US), whether failed traces or wrong spoken letters cost hearts, and
  the potion loot chances.

| Script | Job |
|---|---|
| `IsoMainMenu` | Main menu scene: New Game, Continue, Settings (volume), Quit |
| `IsoPuzzleBoss` | Boss rooms: Word Builder and Mirror Trickster |
| `IsoPuzzleGame` | Run flow: room kinds (trace / say / digraph / boss), lock-in, tracing, speaking, letter clean-up, in-place room change, potion loot, pause, autosave, game over |
| `IsoSpeech` | Listens for phrases mapped to letters or digraph sounds (browser Web Speech / Windows) |
| `IsoDigraphs` | The digraph table: letters, sound, example word, accepted spoken forms |
| `IsoSave` | PlayerPrefs storage: the unfinished run, best score, volume; `IsoProgress` (letters traced/said, across runs); `IsoLaunch` passes New/Continue between scenes |
| `IsoUI` | Shared UI builders (canvas, panels, labels, buttons, cards, slider) |
| `IsoRoomBuilder` | Builds a room: platform, one or two hidden letters, decoys, palette |
| `IsoShapes` | ProBuilder shape wrappers and shared URP materials (copied from the templates in `Assets/Resources/IsoPuzzle/`) |
| `IsoSfx` | All sound effects, synthesized in code (no audio files), plus the pencil scratch while tracing |
| `IsoOrbitCamera` | Orthographic orbit camera; drag, keys, flick, lock-in easing |
| `IsoHud` | In-game UI (pause button, hearts, score, hint, ink layer, pause and game-over pop-ups) |
| `IsoPotion` | The loot potion model, its idle bob and fizzle animation |
| `IsoPointer` | Browser-accurate pointer position (via `Plugins/WebGL/WebPointer.jslib`) |

## Sounds

Every sound is generated in code by `IsoSfx` when first played, so there are
no audio files to import, and it works in WebGL. The Settings volume covers
all of them.

| When | Sound |
| --- | --- |
| Any button | soft click |
| Shapes pop into a new room, or a letter tidies itself away | a patter of little pops (plus a whoosh when a letter starts cleaning up) |
| The view locks onto a letter | two-note chime |
| Tracing | pencil scratch, louder and brighter the faster the stroke |
| Letter traced or said correctly | rising four-note bell |
| Missed trace, or a wrong spoken letter | two soft falling notes |
| Heart lost | low thump |
| Room cleared | bright four-note fanfare |
| Potion lands / is picked up / heart back | glass clink / rising sparkle / three glugs |
| Microphone starts listening | small two-note blip |
| Game over | slow falling notes |
| A boss appears | two low, growly notes |

## WebGL builds (Unity Play)

Shapes get their materials by copying `Resources/IsoPuzzle/IsoLit.mat`
(URP Lit) and `IsoUnlit.mat` (URP Unlit). Don't delete or move these.
Before they existed, a WebGL build of just the Iso Puzzle scenes showed the
UI but no room: Unity only ships shaders that some asset in the build uses,
so `Shader.Find("Universal Render Pipeline/Lit")` found nothing and no shape
could be given a material. Anything in a `Resources` folder always ships.

## Browser input

Turning, tracing and tapping the potion all read the pointer through
`IsoPointer`, which uses the same `WebPointer.jslib` bridge as the main
game's `TruePointer`. That keeps ink under the finger on scaled browser
displays. UI buttons use the normal EventSystem.

## Known limits / next ideas

- The only links to the rest of the project are the Creature Game's
  `LetterShapes` (the stroke table) and `VoiceLetterListener.SpokenFormsFor`
  (how each letter can be said), plus the shared `WebSpeech.jslib` bridge.
  Copy them into this folder if the games must be fully separate.
- Materials use `Shader.Find("Universal Render Pipeline/Lit")`. If shapes come
  out pink in a build, add that shader (and URP/Unlit for the potion) to
  *Project Settings > Graphics > Always Included Shaders*.
- No sound yet. Ideas for later: room themes, rooms where two letters hide
  (pick the right one), and a lowercase mode.
