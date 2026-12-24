/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowTutorialPackageRestructure.cs
 * @brief Move the Flow runtime into an embedded package.
 *
 * The tutorial project and the future .unitypackage must
 * not hold two copies of the runtime.  This authoring-only
 * menu item makes Packages/com.riverexplorer.flow the one
 * home of the UnitySupport host and the native plugins,
 * using AssetDatabase.MoveAsset so every GUID, and with
 * it every scene reference, survives the move.  The
 * tutorial Assets keep the scenes, the bootstrap, this
 * editor code, and the StreamingAssets Flow files.
 * Running it again after a successful move only verifies
 * and reports; it changes nothing.
 *
 * Version 5 fixes the version 4 failure "Cannot move
 * asset. Packages/com.riverexplorer.flow/Runtime is not
 * a valid path."  MoveAsset needs the destination folder
 * to already exist as an imported asset folder, and
 * version 4 never created Runtime.  This version creates
 * Runtime and Plugins/RiverExplorer/x86_64 on disk first,
 * asks Unity to resolve the embedded package, waits
 * until Unity reports both destination folders valid,
 * and only then moves each file into them.  A partial
 * state left by the failed version 4 run (package.json
 * present, nothing moved) is handled: existing package
 * files are left alone and the move proceeds.
 */

using System;
using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace RiverExplorer.FlowTutorial.Editor
{
    /**
     * @brief One menu item that embeds the Flow package.
     */
    public static class FlowTutorialPackageRestructure
    {
        /** @brief The embedded package folder. */
        const string PackageRoot =
            "Packages/com.riverexplorer.flow";

        /** @brief Where the host code lives today. */
        const string OldRuntimePath =
            "Assets/RiverExplorer/UnitySupport";

        /** @brief Where the host code will live. */
        const string NewRuntimePath =
            PackageRoot + "/Runtime";

        /** @brief Where the native plugins live today. */
        const string OldPluginsPath =
            "Assets/Plugins/RiverExplorer";

        /** @brief Where the native plugins will live. */
        const string NewPluginsPath =
            PackageRoot + "/Plugins/RiverExplorer";

        /** @brief The Lesson 1 scene, for verification. */
        const string Lesson01ScenePath =
            "Assets/Scenes/Lesson_01.unity";

        /** @brief True while a restructure is running. */
        static bool _Running;

        /** @brief When waiting for Unity gives up. */
        static double _Deadline;

        /** @brief When to ask Unity to refresh again. */
        static double _NextRefresh;

        /** @brief FlowSession.cs GUID before the move. */
        static string _SessionGuid;

        /** @brief RiverFlowControl.dll GUID pre-move. */
        static string _DllGuid;

        /** @brief UnitySupport asmdef GUID pre-move. */
        static string _AsmdefGuid;

        /**
         * @brief Start the restructure.
         * @note Creates the package folder structure on
         *       disk, refreshes and resolves so Unity
         *       registers the embedded package, then
         *       waits for the destination folders to
         *       become valid asset folders before any
         *       file is moved.
         */
        [MenuItem("RiverExplorer/Flow Tutorial/" +
            "Restructure Runtime Into Embedded Package")]
        public static void Restructure()
        {
            if (_Running)
            {
                Debug.Log("[FLOW-TUTORIAL] The embedded " +
                    "package restructure is already " +
                    "running; wait for it to finish.");
                return;
            }
            _SessionGuid = GuidAt(OldRuntimePath,
                NewRuntimePath, "FlowSession.cs");
            _DllGuid = GuidAt(OldPluginsPath + "/x86_64",
                NewPluginsPath + "/x86_64",
                "RiverFlowControl.dll");
            _AsmdefGuid = GuidAt(OldRuntimePath,
                NewRuntimePath,
                "UnitySupport-6000.7.1f1.asmdef");
            bool RuntimeMoved =
                !AssetDatabase.IsValidFolder(OldRuntimePath)
                && AssetDatabase.IsValidFolder(
                    NewRuntimePath);
            bool PluginsMoved =
                !AssetDatabase.IsValidFolder(OldPluginsPath)
                && AssetDatabase.IsValidFolder(
                    NewPluginsPath);
            if (RuntimeMoved && PluginsMoved)
            {
                Verify(_SessionGuid, _DllGuid,
                    _AsmdefGuid);
                Debug.Log("[FLOW-TUTORIAL] The Flow " +
                    "runtime already lives in the embedded " +
                    "package " + PackageRoot + "; nothing " +
                    "was moved. Press Play in Lesson_01 " +
                    "to confirm it still runs.");
                return;
            }
            WritePackageFiles();
            AssetDatabase.Refresh();
            Client.Resolve();
            _Running = true;
            _Deadline = EditorApplication
                .timeSinceStartup + 60.0;
            _NextRefresh = EditorApplication
                .timeSinceStartup + 2.0;
            EditorApplication.update +=
                WaitForPackageFolders;
            Debug.Log("[FLOW-TUTORIAL] Created the " +
                "embedded package folders under " +
                PackageRoot + " and asked Unity to " +
                "register the package. Waiting for " +
                "Unity to recognize the destination " +
                "folders before moving anything.");
        }

        /**
         * @brief Read a GUID from its old or new home.
         * @param OldFolder Where the file lives today.
         * @param NewFolder Where it will live.
         * @param FileName The file to look up.
         * @return The GUID, or empty when not found.
         */
        static string GuidAt(string OldFolder,
            string NewFolder, string FileName)
        {
            string Guid = AssetDatabase.AssetPathToGUID(
                OldFolder + "/" + FileName);
            if (string.IsNullOrEmpty(Guid))
                Guid = AssetDatabase.AssetPathToGUID(
                    NewFolder + "/" + FileName);
            return Guid;
        }

        /**
         * @brief Create the package folders and files.
         * @note Runtime and Plugins/RiverExplorer/x86_64
         *       are created on disk here, before any
         *       move, because MoveAsset refuses a
         *       destination folder that does not exist
         *       as an imported asset folder.  Existing
         *       package.json or README files, including
         *       ones left by the failed version 4 run,
         *       are left exactly as they are.
         */
        static void WritePackageFiles()
        {
            string Root = AbsolutePath(PackageRoot);
            Directory.CreateDirectory(Path.Combine(Root,
                "Runtime"));
            Directory.CreateDirectory(Path.Combine(Root,
                "Plugins", "RiverExplorer", "x86_64"));
            string Manifest = Path.Combine(Root,
                "package.json");
            if (!File.Exists(Manifest))
            {
                File.WriteAllText(Manifest,
                    "{\n" +
                    "  \"name\": \"com.riverexplorer.flow\",\n" +
                    "  \"version\": \"0.1.0\",\n" +
                    "  \"displayName\": \"RiverExplorer Flow\",\n" +
                    "  \"description\": \"The Flow runtime " +
                    "for Unity: the UnitySupport host and " +
                    "the native RiverFlowControl plugins " +
                    "for Windows and Oculus. Game logic " +
                    "is written in Flow XML files the " +
                    "game loads at runtime.\",\n" +
                    "  \"unity\": \"6000.7\",\n" +
                    "  \"author\": {\n" +
                    "    \"name\": \"RiverExplorer\"\n" +
                    "  }\n" +
                    "}\n");
            }
            string Readme = Path.Combine(Root, "README.md");
            if (!File.Exists(Readme))
            {
                File.WriteAllText(Readme,
                    "# RiverExplorer Flow\n\n" +
                    "The Flow runtime for Unity, as one " +
                    "embedded package. This folder is the " +
                    "single source the published " +
                    ".unitypackage is exported from, so " +
                    "the tutorial project and the package " +
                    "readers import never drift apart.\n\n" +
                    "- `Runtime/` — the UnitySupport host " +
                    "C# that loads Flow XML files and " +
                    "answers their library calls.\n" +
                    "- `Plugins/RiverExplorer/x86_64/` — " +
                    "the Windows native plugins: " +
                    "RiverFlowControl.dll and every " +
                    "dependency DLL it needs, z.dll " +
                    "included.\n" +
                    "- The Oculus Android plugin " +
                    "(arm64 libRiverFlowControl.so) " +
                    "joins `Plugins/` before the " +
                    "tutorial is complete.\n\n" +
                    "A game using Flow keeps its own " +
                    "scenes and its Flow XML files; this " +
                    "package is only the runtime.\n");
            }
        }

        /**
         * @brief Wait until the destinations are valid.
         * @note MoveAsset refuses to move into a folder
         *       Unity has not imported yet, which is
         *       exactly how version 4 failed.  Nothing
         *       is moved until Unity itself reports
         *       both destination folders valid.  If a
         *       minute passes without that, the wait
         *       stops, nothing has been moved, and
         *       running the menu item again retries.
         */
        static void WaitForPackageFolders()
        {
            bool RuntimeReady =
                AssetDatabase.IsValidFolder(NewRuntimePath);
            bool PluginsReady = AssetDatabase
                .IsValidFolder(NewPluginsPath + "/x86_64");
            if (RuntimeReady && PluginsReady)
            {
                EditorApplication.update -=
                    WaitForPackageFolders;
                MoveRuntime();
                return;
            }
            double Now = EditorApplication
                .timeSinceStartup;
            if (Now >= _NextRefresh)
            {
                _NextRefresh = Now + 2.0;
                AssetDatabase.Refresh();
                Client.Resolve();
            }
            if (Now >= _Deadline)
            {
                EditorApplication.update -=
                    WaitForPackageFolders;
                _Running = false;
                Debug.LogError("[FLOW-TUTORIAL] Unity " +
                    "did not recognize the embedded " +
                    "package folders " + NewRuntimePath +
                    " and " + NewPluginsPath + "/x86_64" +
                    " within a minute, so nothing was " +
                    "moved. Run the menu item " +
                    "RiverExplorer, Flow Tutorial, " +
                    "Restructure Runtime Into Embedded " +
                    "Package again; if it fails the same " +
                    "way, paste the whole Console.");
            }
        }

        /**
         * @brief Move host and plugins, preserving GUIDs.
         * @note Each file is moved individually into a
         *       destination folder that already exists,
         *       and AssetDatabase.MoveAsset carries
         *       each .meta file with its asset, so
         *       GUIDs and scene references survive.
         *       Any refusal is logged in plain words
         *       and stops the move; files already
         *       moved stay moved, and running the menu
         *       item again moves the rest.
         */
        static void MoveRuntime()
        {
            try
            {
                if (!MoveContents(OldRuntimePath,
                        NewRuntimePath,
                        "the UnitySupport host"))
                    return;
                if (!MoveContents(
                        OldPluginsPath + "/x86_64",
                        NewPluginsPath + "/x86_64",
                        "the native plugins"))
                    return;
                DeleteFolderIfEmpty(
                    OldPluginsPath + "/x86_64");
                DeleteFolderIfEmpty(OldPluginsPath);
                DeleteFolderIfEmpty(OldRuntimePath);
                AssetDatabase.Refresh();
                if (Verify(_SessionGuid, _DllGuid,
                        _AsmdefGuid))
                {
                    Debug.Log("[FLOW-TUTORIAL] The Flow " +
                        "runtime now lives in the " +
                        "embedded package " + PackageRoot +
                        ", with its GUIDs preserved. " +
                        "Wait for compiling to finish, " +
                        "then press Play in Lesson_01: " +
                        "the Welcome message should " +
                        "appear exactly as before.");
                }
            }
            finally
            {
                _Running = false;
            }
        }

        /**
         * @brief Move every asset in one folder.
         * @param OldFolder The folder to empty.
         * @param NewFolder The existing destination.
         * @param What Plain words for error messages.
         * @return True when everything moved, or the
         *         old folder was already gone.
         * @note A file that already exists in the
         *       destination while its source also
         *       exists stops the move with a plain
         *       error, rather than overwriting either
         *       copy.  Subfolders move as whole assets
         *       when their destination name is free,
         *       and file by file when it is not.
         */
        static bool MoveContents(string OldFolder,
            string NewFolder, string What)
        {
            if (!AssetDatabase.IsValidFolder(OldFolder))
                return true;
            if (!AssetDatabase.IsValidFolder(NewFolder))
            {
                Debug.LogError("[FLOW-TUTORIAL] Moving " +
                    What + " stopped: destination folder " +
                    NewFolder + " is not a valid asset " +
                    "folder. Nothing in " + OldFolder +
                    " was moved by this step.");
                return false;
            }
            foreach (string SubFolder in
                AssetDatabase.GetSubFolders(OldFolder))
            {
                string Name = Path.GetFileName(SubFolder);
                string Destination =
                    NewFolder + "/" + Name;
                if (AssetDatabase.IsValidFolder(
                        Destination))
                {
                    if (!MoveContents(SubFolder,
                            Destination, What))
                        return false;
                    DeleteFolderIfEmpty(SubFolder);
                }
                else
                {
                    string Error = AssetDatabase
                        .MoveAsset(SubFolder, Destination);
                    if (!string.IsNullOrEmpty(Error))
                    {
                        Debug.LogError("[FLOW-TUTORIAL] " +
                            "Moving " + What + " failed " +
                            "on folder " + SubFolder +
                            ": " + Error);
                        return false;
                    }
                }
            }
            string OldAbsolute = AbsolutePath(OldFolder);
            foreach (string FilePath in
                Directory.GetFiles(OldAbsolute))
            {
                string Name = Path.GetFileName(FilePath);
                if (Name.EndsWith(".meta",
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                string Source = OldFolder + "/" + Name;
                string Destination =
                    NewFolder + "/" + Name;
                if (AssetImporter.GetAtPath(Destination)
                        != null)
                {
                    Debug.LogError("[FLOW-TUTORIAL] " +
                        "Moving " + What + " stopped: " +
                        Destination + " already exists " +
                        "and " + Source + " also exists, " +
                        "so neither copy was touched. " +
                        "Paste the whole Console.");
                    return false;
                }
                string Error = AssetDatabase.MoveAsset(
                    Source, Destination);
                if (!string.IsNullOrEmpty(Error))
                {
                    Debug.LogError("[FLOW-TUTORIAL] " +
                        "Moving " + What + " failed on " +
                        Source + ": " + Error);
                    return false;
                }
            }
            return true;
        }

        /**
         * @brief Delete a folder once it holds nothing.
         * @param Folder The asset folder to remove.
         * @note A folder still holding assets is left
         *       exactly as it is.
         */
        static void DeleteFolderIfEmpty(string Folder)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                return;
            if (AssetDatabase.GetSubFolders(Folder)
                    .Length > 0)
                return;
            foreach (string FilePath in Directory
                .GetFiles(AbsolutePath(Folder)))
            {
                if (!FilePath.EndsWith(".meta",
                        StringComparison
                            .OrdinalIgnoreCase))
                    return;
            }
            AssetDatabase.DeleteAsset(Folder);
        }

        /**
         * @brief The disk path of an asset path.
         * @param AssetPath An Assets/ or Packages/ path.
         * @return The absolute path on disk.
         */
        static string AbsolutePath(string AssetPath)
        {
            return Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", AssetPath));
        }

        /**
         * @brief Check the moved assets and the scene.
         * @param SessionGuid FlowSession.cs GUID before
         *        the move, or null to skip the compare.
         * @param DllGuid RiverFlowControl.dll GUID before
         *        the move, or null to skip the compare.
         * @param AsmdefGuid The UnitySupport asmdef GUID
         *        before the move, or null to skip.
         * @return True when everything checks out.
         * @note Lesson_01 must still depend on the moved
         *       panel registration script and on the
         *       tutorial bootstrap that stayed behind.
         */
        static bool Verify(string SessionGuid,
            string DllGuid, string AsmdefGuid)
        {
            bool Ok = true;
            Ok &= CheckGuid(NewRuntimePath +
                "/FlowSession.cs", SessionGuid);
            Ok &= CheckGuid(NewPluginsPath +
                "/x86_64/RiverFlowControl.dll", DllGuid);
            Ok &= CheckGuid(NewRuntimePath +
                "/UnitySupport-6000.7.1f1.asmdef",
                AsmdefGuid);
            string[] Dlls =
            {
                "RiverFlowControl.dll", "z.dll",
                "libxml2.dll", "libssl-3-x64.dll",
                "libcrypto-3-x64.dll", "iconv-2.dll",
                "charset-1.dll"
            };
            foreach (string Dll in Dlls)
            {
                string Path = NewPluginsPath + "/x86_64/"
                    + Dll;
                if (AssetImporter.GetAtPath(Path) == null)
                {
                    Debug.LogError("[FLOW-TUTORIAL] " +
                        "Expected plugin " + Path +
                        " was not found after the move.");
                    Ok = false;
                }
            }
            bool PanelFound = false;
            bool BootstrapFound = false;
            foreach (string Dependency in
                AssetDatabase.GetDependencies(
                    Lesson01ScenePath, true))
            {
                if (Dependency == NewRuntimePath +
                        "/FlowUIPanelRegistration.cs")
                    PanelFound = true;
                if (Dependency.EndsWith(
                        "FlowTutorialBootstrap.cs",
                        StringComparison.Ordinal))
                    BootstrapFound = true;
            }
            if (!PanelFound || !BootstrapFound)
            {
                Debug.LogError("[FLOW-TUTORIAL] " +
                    "Lesson_01 no longer resolves all " +
                    "its scripts after the move " +
                    "(panel registration found: " +
                    PanelFound + ", bootstrap found: " +
                    BootstrapFound + "). Do not commit " +
                    "until this is fixed.");
                Ok = false;
            }
            return Ok;
        }

        /**
         * @brief Compare one asset GUID after the move.
         * @param Path The asset path in the package.
         * @param Before The GUID before the move, or
         *        null or empty to only check existence.
         * @return True when the asset is there and, when
         *         Before is given, keeps its GUID.
         */
        static bool CheckGuid(string Path, string Before)
        {
            string After = AssetDatabase
                .AssetPathToGUID(Path);
            if (string.IsNullOrEmpty(After))
            {
                Debug.LogError("[FLOW-TUTORIAL] " +
                    "Expected asset " + Path +
                    " was not found after the move.");
                return false;
            }
            if (!string.IsNullOrEmpty(Before)
                && After != Before)
            {
                Debug.LogError("[FLOW-TUTORIAL] " +
                    Path + " changed GUID during the " +
                    "move, so scene references may " +
                    "break. Do not commit until this " +
                    "is fixed.");
                return false;
            }
            return true;
        }
    }
}
