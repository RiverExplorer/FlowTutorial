Flow tutorial: FlowEditor comments and picture capture, version 1
================================================================

What this is
------------
The Lesson 1 and Lesson 2 Flow files now carry comments that say what
you would do in FlowEditor to create each part, so a reader does not
feel they must type verbose XML by hand. The comments change nothing
the Flow does; the messages are exactly as before. Lesson 0 now tells
readers FlowEditor exists, that it will be on CoOp.RiverExplorerCDN.com
with the exact address still to be announced, and that Lesson 10
teaches it properly. Lessons 0, 1, and 2 also have picture slots with
captions, and docs/PICTURE-SHOT-LIST.md in the repository lists every
picture to capture. Placeholder pictures with the right filenames are
in D:/Tutorial/images/ until real captures replace them.

What is in this zip
-------------------
Assets/StreamingAssets/Flow/Lesson01-Flow.xml
  The Lesson 1 Flow file with FlowEditor comments, byte-identical to
  examples/lesson-01/Lesson01-Flow.xml in the repository.
Assets/StreamingAssets/Flow/Lesson02-Flow.xml
  The Lesson 2 Flow file with FlowEditor comments, byte-identical to
  examples/lesson-02/Lesson02-Flow.xml in the repository.
Assets/RiverExplorer/FlowTutorial/Editor/FlowTutorialScreenshot.cs
  An authoring menu item, RiverExplorer / Flow Tutorial / Capture
  Game View Picture, that saves the Game view to a PNG during Play.
  The save dialog starts in D:/Tutorial/images/. Set the Game view to
  1920x1080 first, and keep the exact filename from the shot list.
README-FlowTutorial-FlowEditor-Comments-v1.txt
  This file. It sits at the project root and does nothing.

What to do
----------
1. Pull the repository in D:/Tutorial, so the updated Lesson 0, 1, and
   2 pages and the shot list arrive.
2. Stop Play in Unity.
3. Extract this zip at D:/Tutorial/unity/FlowTutorial/, the folder
   containing Assets, choosing Replace. Do not extract it inside
   Assets.
4. Open the FlowTutorial project and wait for compiling to finish with
   no Console errors.
5. Press Play in Lesson_01. Success is the Welcome message, ACK, and
   the second message, exactly as before.
6. Press Play in Lesson_02. Success is the same four messages in the
   same order with the same values as before.
7. To capture a game picture, set the Game view to 1920x1080, press
   Play, wait for the message the shot list names, choose
   RiverExplorer, then Flow Tutorial, then Capture Game View Picture,
   and save over the placeholder in D:/Tutorial/images/ with the exact
   filename from docs/PICTURE-SHOT-LIST.md.
8. Commit and push from D:/Tutorial. That sends the commented Flow
   files, the capture menu script, and any pictures you captured.

If anything differs, paste the whole Console.
