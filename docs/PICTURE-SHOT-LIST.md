# Tutorial picture shot list

Every lesson page has pictures under `images/`, each with a caption saying
what the reader should see. Ten of the fifteen pictures are real captures.
The pictures still to be captured are `images/lesson-00-room.png`, the
finished tutorial room, which waits for the Lesson 12 room, and the four
Lesson 3 pictures below; until each is captured, its caption and alt text
say it is a placeholder. The
real pictures carry no placeholder text in their captions or alt text, and
recapturing one is just saving over the file with the same name.

Game pictures are captured in Unity during Play. Set the Game view to
1920x1080 first, press Play, wait for the message named below, then
choose the menu item RiverExplorer, then Flow Tutorial, then Capture
Game View Picture. The save dialog starts in `D:/Tutorial/images/`; keep
the exact filename from this list so the page finds it. The picture is
saved at the Game view size, 1920x1080.

FlowEditor pictures are captured from the real FlowEditor in a browser.
Open the lesson's Flow file in FlowEditor, go to the page named below,
and save a browser screenshot at about 1600x1000 with the exact
filename, saving over the existing picture when there is one.

## Lesson 0

- `images/lesson-00-room.png` — the finished tutorial room from the
  player's view, message showing. Capture when the Lesson 12 room
  exists; until then the placeholder stays.
- `images/floweditor-overview.png` — FlowEditor with the Lesson 1 file
  open on the Overview page.

## Lesson 1

- `images/floweditor-libraries-ui.png` — FlowEditor, Libraries and
  files page, UI turned on with short name UI.
- `images/floweditor-task-welcome.png` — FlowEditor, Tasks page, the
  Welcome Task selected, Starts by itself on, four steps visible.
- `images/lesson-01-welcome.png` — Unity Game view in Lesson_01 during
  Play, the Welcome message with its ACK button, before clicking.
- `images/lesson-01-answered.png` — the same scene after clicking ACK,
  showing "Flow heard your answer. You just ran your first Task."

## Lesson 2

- `images/floweditor-variables.png` — FlowEditor, Variables page, with
  Visits, PlayerName, Score, HasKey, and Nickname visible.
- `images/lesson-02-greeting.png` — Unity Game view in Lesson_02 during
  Play, the greeting message with score 0 and visits 0.
- `images/lesson-02-key.png` — after one ACK, the key message with
  score 10, HasKey true, and visits 1.
- `images/lesson-02-nickname-unset.png` — after the second ACK, the
  "Nickname is empty yet" message.
- `images/lesson-02-nickname-set.png` — after the third ACK, the
  "Now Nickname is Captain" message.

## Lesson 3

- `images/floweditor-task-gate.png` — FlowEditor, Tasks page, the Gate
  Task selected, Starts by itself on, its If steps visible.
- `images/lesson-03-locked.png` — Unity Game view in Lesson_03 during
  Play, the first message: the gate is locked, HasKey is false.
- `images/lesson-03-gold.png` — after two ACKs, the gold badge message
  with score 10.
- `images/lesson-03-both.png` — after the third ACK, the both tests
  are true message with score 10.

After capturing, commit and push the changed files in `images/` from
`D:/Tutorial`. The pages already point at these filenames, and a real
capture needs no placeholder text in its caption or alt text.
