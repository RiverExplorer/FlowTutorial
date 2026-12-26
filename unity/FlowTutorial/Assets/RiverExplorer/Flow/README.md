# RiverExplorer Flow for Unity

Flow lets you write game logic in Flow XML files your game loads at
runtime, instead of writing engine code for every sequence. This
package adds the Flow runtime to a Unity project: the UnitySupport
host (C#) and the native RiverFlowControl plugins for Windows
(x86_64) and Oculus/Android (ARM64).

Version 0.1.2. Unity 6000.7 or newer. The Input System and uGUI
packages are required and are declared as dependencies.

## Install

1. In Unity, choose Assets, then Import Package, then Custom
   Package.
2. Pick RiverExplorerFlow-0.1.2.unitypackage and choose Import
   with everything checked.
3. Everything lands under Assets/RiverExplorer/Flow/. To update,
   import the newer .unitypackage over it.

## Add Flow to a scene

1. Create a Canvas (GameObject, UI, Canvas). Set its Render Mode
   to Screen Space - Overlay. Make sure the scene has an
   EventSystem.
2. Add the FlowUIPanelRegistration component to the Canvas and set
   its Panel Name to MainPanel.
3. Create an empty GameObject, add the FlowBootstrap component
   from Assets/RiverExplorer/Flow/Samples/HelloFlow/, or copy
   the sample code into your own script. It creates the Flow session and loads your Flow file.
4. Put your Flow file under Assets/StreamingAssets/Flow/, for
   example Assets/StreamingAssets/Flow/HelloFlow.xml, and set the
   bootstrap Flow File field to Flow/HelloFlow.xml.
5. Press Play. Flow messages appear on the Canvas.

## Known limits of this build

- The Windows RiverFlowControl.dll is a Debug build. It needs the
  Microsoft debug C runtime (MSVCP140D.dll, VCRUNTIME140D.dll,
  ucrtbased.dll), which is present on machines with Visual Studio
  and is NOT redistributable to players. A Release build is
  required before shipping a game with this package.
- The Android libRiverFlowControl.so predates the IsEmpty string
  test. Flow files using IsEmpty work on Windows and will not load
  on Oculus until the Android library is rebuilt.
- Windows and Oculus/Android ARM64 only. No macOS, Linux, iOS, or
  WebGL plugin is included.

## Third-party components

This package includes OpenSSL, libxml2, zlib, GNU libiconv, and
charset libraries. See Third-Party Notices.txt in this package.

RiverExplorer is a registered trademark of Douglas Mark Royer.
