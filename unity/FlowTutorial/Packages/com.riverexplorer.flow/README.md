# RiverExplorer Flow

The Flow runtime for Unity, as one embedded package. This folder is the single source the published .unitypackage is exported from, so the tutorial project and the package readers import never drift apart.

- `Runtime/` — the UnitySupport host C# that loads Flow XML files and answers their library calls.
- `Plugins/RiverExplorer/x86_64/` — the Windows native plugins: RiverFlowControl.dll and every dependency DLL it needs, z.dll included.
- The Oculus Android plugin (arm64 libRiverFlowControl.so) joins `Plugins/` before the tutorial is complete.

A game using Flow keeps its own scenes and its Flow XML files; this package is only the runtime.
