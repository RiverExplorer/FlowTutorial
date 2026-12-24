FlowTutorial Lesson 1 setup, version 5, 2026-12-24.
Fixes the version 4 restructure failure; Lesson 1
already plays from Assets.

Version 4 failed with "Cannot move asset.
Packages/com.riverexplorer.flow/Runtime is not a valid
path." because the Runtime destination folder was never
created, and Unity will not move an asset into a folder
that does not exist yet. Version 5 creates Runtime and
Plugins/RiverExplorer/x86_64 first, asks Unity to
register the embedded package, waits until Unity
recognizes both destination folders, and only then
moves each file into them. The package.json the failed
version 4 run left behind is kept as it is.

Extract this zip at D:/Tutorial/unity/FlowTutorial/, the Unity
project root (the folder containing Assets), choosing Replace.
Do not extract it inside Assets. Stop Play first.

Then open the FlowTutorial project in Unity and wait for it to
finish compiling. Choose the menu item
RiverExplorer/Flow Tutorial/Restructure Runtime Into Embedded
Package. The Console first says it created the embedded
package folders and is waiting for Unity to recognize them;
give it a few seconds. It then moves the UnitySupport host
to Packages/com.riverexplorer.flow/Runtime/ and the native
plugins to Packages/com.riverexplorer.flow/Plugins/, using
AssetDatabase.MoveAsset so every GUID and scene reference
survives. The Console should then say the Flow runtime now
lives in the embedded package, with its GUIDs preserved.
Running the menu item again only verifies; it moves nothing.

Wait for compiling to finish, then press Play in Lesson_01.
The message "Welcome to Flow..." should appear with an ACK
button; click ACK and the second message, "Flow heard your
answer...", should appear, exactly as before the move.

Layout after the move, one source for the future
.unitypackage (Windows and Oculus):
- Packages/com.riverexplorer.flow/Runtime/ -- the generic
  UnitySupport host (UnitySupport-6000.7.1f1 asmdef).
- Packages/com.riverexplorer.flow/Plugins/RiverExplorer/
  x86_64/ -- RiverFlowControl.dll and its dependency DLLs,
  z.dll included. The Oculus Android .so joins Plugins/
  before the tutorial is complete.
- Assets/ keeps the lesson scenes, the FlowTutorial bootstrap
  and Editor menu items, and StreamingAssets/Flow/*.xml.

Only after Play passes, commit and push from D:/Tutorial so
the DLLs go up through Git LFS. The debug-runtime DLL needs
Visual Studio's debug runtime on the machine; a Release
build is wanted before readers download the project.
