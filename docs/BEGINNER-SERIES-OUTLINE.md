# Learning Flow — Beginner Series Outline (draft for Doug's review)

Audience: a reader with a basic understanding of coding and zero understanding
of Flow. Goal: by the end, the reader feels Flow is achievable, saves time,
and makes game logic happier to write than the same logic in engine code.

Rules for every lesson:
- One new idea per lesson. Short. Ends with something running.
- The reader opens the matching scene in the companion Unity project and
  follows along; the Flow file on the page is byte-identical to the file in
  the repository.
- Each lesson ends with: "Try this" (one small change), links to the
  advanced example that uses this idea, and links to the reference pages for
  every element used.
- No lesson uses a feature that has not been taught yet, except by linking
  to it as "you will meet this in lesson N".
- Plain words first, then the Flow. Every value says who creates it and why.

## Lesson 0 — What Flow is, and what you will build
- Flow is game logic written as XML that the game loads and runs; the engine
  (Unity first) provides the world, Flow decides what happens in it.
- Why: logic changes without recompiling; the same Flow runs on PC, PC-VR,
  and Oculus; a scene's story can be read top to bottom.
- Tour of the companion project: one scene per lesson, where Flow files
  live, how the game finds them.
- What the finished beginner project does (the Lesson 12 room), shown first
  so the reader knows where they are going.

## Lesson 1 — Your first Task
- A Flow file: <Flow>, <Local>, a <Task> with AutoStart.
- Steps run in order. First visible result: a message the player sees
  (UI.Ask ACK, proven with mouse; ray/poke noted).
- Editing the file and running again: no compile step. This is the
  time-saving lesson, said plainly.

## Lesson 2 — Variables: remembering things
- <V> declarations, types (Bool, String, numbers), starting values.
- <Set> and reading a value back with ${Name}.
- Local versus Global: this level versus the whole game; Global.Name.
- IsEmpty and !IsEmpty: testing whether a words variable is still empty.

## Lesson 3 — Making decisions: If
- <If> with Then and Else; comparisons (=, !=, <, >).
- A small gate: the message changes depending on a variable.
- And/Or/Not in one short section, linked to the reference.

## Lesson 4 — Doing things again: Loop
- <Loop> with a count and with a condition; leaving a loop early.
- A counter the player watches change; why a loop in Flow does not freeze
  the game (Flow waits between steps instead of blocking).

## Lesson 5 — Waiting for the player: Events and Wait
- The idea that makes Flow different: a Task can wait for something to
  happen, for as long as it takes, without polling.
- <Event>, <Wait>, event parameters and ${EventArg:Name}.
- The button press: the game reports a press, Flow decides what it means.
  (Uses the one reusable interactable; no per-button code or wiring.)

## Lesson 6 — Reusable steps: Callables
- <Callable> with parameters; <Call> from a Task.
- Turning repeated steps into one named piece; parameters in, results back.
- When to make a Callable and when to make a Task (a Task runs on its own
  and can wait; a Callable is called and returns).

## Lesson 7 — Sound: Loadables and Media
- <Loadable>, <Load>, Media.Play and Media.Finished; waiting for a sound
  to end before the next step.
- Media.GetLength in plain seconds for timing.
- The keypad beep as the running example begins here.

## Lesson 8 — Finding things in the scene: Place and ObjectRef
- Place.Find with a short path that survives the object moving under a
  different parent; ObjectRef variables; Exists, Name, Path.
- Comparing the pressed object by identity (the keypad digits).
- Place.GetChildren in one short section.

## Lesson 9 — The keypad, finished
- Putting Lessons 5–8 together: press digits, hear DTMF tones, collect a
  code, Clear and Enter, right code versus wrong code.
- This is the first "real game piece" and the reader built all of it.

## Lesson 10 — More than one file and FlowEditor: Include, namespaces, and the editor
- <Include File="KeyPad.xml"/>; why split files; what belongs in which.
- Namespaces for keeping names apart; the Global namespace rule.
- FlowEditor: opening the same files in the editor, the Unresolved page,
  marking scene objects as provided. (The editor is introduced here, after
  the reader can already read Flow, so it is a helper and not a crutch.)

## Lesson 11 — Remembering between runs: Persist
- Persist on a Global variable; first run versus later runs.
- FirstTimePlayer as the example: greet a new player differently.
- What Persist is not: not a save-game system, not for secrets.

## Lesson 12 — The room: everything together
- A small finished scene: enter, read a message, press the power button,
  enter the keypad code, hear the sounds, sit in the chair, and the room
  remembers you next time.
- A guided reading of the whole Flow file top to bottom, naming which
  lesson taught each part.
- Where to go next: the advanced series examples, the alphabetical
  reference, and using the starting scene for the reader's own game.

## Deliberately not in the beginner series
Multiplayer and participants, downloading content (Chunks/dtspcd),
authentication and linking, Records and custom types beyond a mention,
arrays beyond a mention, dictionary/Dictids and publishing, CO-OP wire
details. Each is named once with a link to the advanced series or reference
so the reader knows it exists without being taught it early.

## Open choices for Doug
1. DECIDED 2026-12-24: Lesson 1 starts with a message the player sees
   (UI.Ask), not a sound.
2. DECIDED 2026-12-24: the keypad stays in the beginner series
   (Lessons 7–9).
3. DECIDED 2026-12-24: FlowEditor is introduced in Lesson 10.
4. DECIDED 2026-12-24: twelve lessons plus Lesson 0, one idea each.
