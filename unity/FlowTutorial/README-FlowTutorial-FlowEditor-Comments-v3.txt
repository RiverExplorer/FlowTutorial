Flow tutorial: FlowEditor comments as numbered steps, version 3
================================================================

What this is
------------
Every FlowEditor comment in the Lesson 1 and Lesson 2 Flow files is
now a numbered list of steps. Each comment tells the reader exactly
what to click and type, in order, to make the part of the file under
that comment. Nothing is left as "the same way" or "as before": the
full steps are repeated every time, including for every Ask, Wait,
Set, and If step. In Lesson 2, each of the five variables (Visits,
PlayerName, Score, HasKey, Nickname) has its own comment directly
above its own line. The comments change nothing the Flow does; the
messages and values are exactly as before.

What is in this zip
-------------------
Assets/StreamingAssets/Flow/Lesson01-Flow.xml (5,542 bytes)
  The Lesson 1 Flow file, byte-identical to
  examples/lesson-01/Lesson01-Flow.xml in the repository.
Assets/StreamingAssets/Flow/Lesson02-Flow.xml (23,544 bytes)
  The Lesson 2 Flow file, byte-identical to
  examples/lesson-02/Lesson02-Flow.xml in the repository.
README-FlowTutorial-FlowEditor-Comments-v3.txt
  This file. It sits at the project root and does nothing.

What to do
----------
1. Pull the repository in D:/Tutorial, so the updated Lesson 1 and
   Lesson 2 pages arrive.
2. Stop Play in Unity.
3. Extract this zip at D:/Tutorial/unity/FlowTutorial/, the folder
   containing Assets, choosing Replace. Do not extract it inside
   Assets.
4. Open the FlowTutorial project and wait for compiling to finish
   with no Console errors.
5. Press Play in Lesson_01. Success is the Welcome message, ACK, and
   the second message, exactly as before.
6. Press Play in Lesson_02. Success is the same four messages in the
   same order with the same values as before.
7. Commit and push from D:/Tutorial. That sends the two commented
   Flow files in the Unity project.

If anything differs, paste the whole Console.
