Flow Tutorial Lesson 2 setup, version 1.

Extract this zip at D:/Tutorial/unity/FlowTutorial/, the folder
containing Assets, choosing Replace. Do not extract it inside Assets.

It contains:
- Assets/RiverExplorer/FlowTutorial/Editor/FlowTutorialSceneSetup.cs
  The scene setup menu items, now with Lesson 02. Authoring only:
  a reader never runs these.
- Assets/StreamingAssets/Flow/Lesson02-Flow.xml
  The Lesson 2 Flow file, identical to examples/lesson-02/
  Lesson02-Flow.xml in the repository.

After extracting, open the FlowTutorial project, wait for compiling
to finish with no Console errors, then choose the menu item
RiverExplorer, then Flow Tutorial, then Set Up Lesson 02 Scene.
That creates Assets/Scenes/Lesson_02.unity by copying Lesson_01,
points its bootstrap at Flow/Lesson02-Flow.xml, and saves it.
Press Play in Lesson_02: four messages appear one at a time, each
with an ACK button. Only after Play passes, commit and push from
D:/Tutorial.
