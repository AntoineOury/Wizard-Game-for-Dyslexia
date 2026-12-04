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
3. **Find the letter.** There is no on-screen frame or meter; the shapes
   themselves are the clue.
4. **Lock in.** Let go (or release the key) close enough to the letter's
   view, or let a flick coast through the spot, and the room clicks onto the
   exact view. A "Trace the letter!" prompt appears. There is no photo, no
   flash and no button, and a near miss costs nothing.
5. **Trace** the letter over the shapes on the live view, with a finger or
   the mouse. The grade comes 1.4 s after the last stroke, so letters with
   several strokes have time to finish.
   - **Pass:** "That's the letter B!" and rooms cleared +1. Then a loot roll
     (step 6), and the room sinks away while a new random one rises.
   - **Fail:** "Not quite. Follow the blue dots and try again." (no score or
     percentage shown). You **lose a heart**, the ink clears, and blue guide
     dots show how the letter is formed over the shapes.
   - **Turn again** goes back to turning the room for free. Turn away from
     the letter first; it won't lock again until the view has left it.

   **Say-it-out-loud rooms.** From the second room on, about 1 room in 3
   (`sayRoomChance`, 0.35) asks "Say the letter out loud!" instead of
   tracing. The microphone listens for every letter, by name ("bee",
   "double u") or sound ("buh"), through the Creature Game's
   `VoiceLetterListener`.
   - **Right letter:** the room is cleared, the same as a correct trace.
   - **A different letter** (say "dee" for B): "That sounded like "D". Look
     again and say the letter!" and you lose a heart
     (`wrongSpokenLetterCostsHeart`).
   - A status line above the hint shows what the microphone is doing
     ("Listening...", "Heard ...", or a permission problem).
   - **Trace instead** (bottom left) switches that room to tracing with no
     penalty, for when the microphone can't hear. **Turn again** works too.
   - Speech works in browser builds on Chrome, Edge and Safari (the browser
     asks for microphone permission) and in the Windows Editor or builds.
     Where it isn't available (Firefox, the Mac Editor), every room is a
     tracing room.
6. **Potion loot (balanced).** After a cleared room a health potion may drop,
   but **never when hearts are full** and **never in two rooms in a row**.
   One heart down: 30% (`potionChanceOneHeartDown`). Two hearts down: 55%
   (`potionChanceTwoHeartsDown`). The last drop is part of the save, so
   Continue can't get around the rule. On a drop, the letter's pieces shrink
   away, the potion falls onto the floor where the letter was, and the game
   waits for the player to **tap/click it**. The room can still be turned
   meanwhile. Picked up, it flies into the hearts (+1).
7. **Out of hearts:** the game-over card shows rooms cleared and your best run
   (stored in PlayerPrefs under `IsoPuzzle.BestRooms`). Press **Play again**
   or **Main menu**.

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
   only where they don't cover the letter's outline from the target view.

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
| `IsoPuzzleGame` | Run flow: hearts, score, lock-in, tracing or saying the letter, potion loot, pause, autosave, game over |
| `IsoSave` | PlayerPrefs storage: the unfinished run, best score, volume; `IsoLaunch` passes New/Continue between scenes |
| `IsoUI` | Shared UI builders (canvas, panels, labels, buttons, cards, slider) |
| `IsoRoomBuilder` | Builds a room: platform, hidden letter, decoys, palette |
| `IsoShapes` | ProBuilder shape wrappers and shared URP materials |
| `IsoOrbitCamera` | Orthographic orbit camera; drag, keys, flick, lock-in easing |
| `IsoHud` | In-game UI (pause button, hearts, score, hint, ink layer, pause and game-over pop-ups) |
| `IsoPotion` | The loot potion model, its idle bob and fizzle animation |
| `IsoPointer` | Browser-accurate pointer position (via `Plugins/WebGL/WebPointer.jslib`) |

## Browser input

Turning, tracing and tapping the potion all read the pointer through
`IsoPointer`, which uses the same `WebPointer.jslib` bridge as the main
game's `TruePointer`. That keeps ink under the finger on scaled browser
displays. UI buttons use the normal EventSystem.

## Known limits / next ideas

- The only links to the rest of the project are two Creature Game helpers:
  `LetterShapes` (the stroke table) and `VoiceLetterListener` (speech, using
  `Plugins/WebGL/WebSpeech.jslib`). Copy them into this folder if the games
  must be fully separate.
- Materials use `Shader.Find("Universal Render Pipeline/Lit")`. If shapes come
  out pink in a build, add that shader (and URP/Unlit for the potion) to
  *Project Settings > Graphics > Always Included Shaders*.
- No sound yet. Ideas for later: room themes, rooms where two letters hide
  (pick the right one), and a lowercase mode.
