FlowTutorial Lesson 1 setup, version 1, 2026-12-24.

Extract this zip at D:/Tutorial/unity/FlowTutorial/, the Unity
project root (the folder containing Assets), choosing Replace.
Do not extract it inside Assets.

Then open the FlowTutorial project in Unity and wait for it to
finish compiling. Choose the menu item
RiverExplorer/Flow Tutorial/Set Up Lesson 01 Scene. It opens
Assets/Scenes/Lesson_01.unity, adds the FlowCanvas panel, the
EventSystem, and the FlowTutorial bootstrap object, and saves
the scene. Press Play. The message "Welcome to Flow..." should
appear with an ACK button; click ACK and the second message,
"Flow heard your answer...", should appear.

What is inside:
- Assets/RiverExplorer/UnitySupport/ -- the generic Unity host
  (UnitySupport-6000.7.1f1 asmdef), as shipped in AdventureHUB.
- Assets/RiverExplorer/FlowTutorial/ -- the tutorial bootstrap
  and the Editor scene-setup menu item. This is the only
  tutorial-specific code; lessons change Flow, not C#.
- Assets/Plugins/RiverExplorer/x86_64/ -- RiverFlowControl.dll
  (Doug's 2026-12-23 build from AdventureHUB) with libssl,
  libcrypto, libxml2, iconv, and charset beside it.
- Assets/StreamingAssets/Flow/Lesson01-Flow.xml -- identical to
  examples/lesson-01/Lesson01-Flow.xml in the repository.

After it works, commit and push from D:/Tutorial so the DLLs go
up through Git LFS. The debug-runtime DLL needs Visual Studio's
debug runtime on the machine; a Release build is wanted before
readers download the project.
