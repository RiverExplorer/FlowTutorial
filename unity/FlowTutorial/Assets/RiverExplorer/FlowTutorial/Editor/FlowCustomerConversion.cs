/**
 * @copyright (C) 2026 RiverExplorer Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowCustomerConversion.cs
 * @brief Convert lesson scenes to the customer FlowBootstrap.
 *
 * Authoring only, delete after use. The lesson scenes carry
 * the tutorial bootstrap component. The customer package
 * carries the generic FlowBootstrap sample component with the
 * same FlowFile field. This menu swaps the component script
 * reference in each lesson scene file, preserving the
 * FlowFile value already saved in the scene. It references
 * no Flow types, so it compiles before and after the
 * customer package is imported.
 */

using System.IO;
using UnityEditor;
using UnityEngine;

/**
 * @brief Swap tutorial bootstrap for customer FlowBootstrap.
 */
public static class FlowCustomerConversion
{
    /** @brief Tutorial bootstrap script GUID in the scenes. */
    private const string _OldGuid =
        "a1b3d81746756a249a0a33c8893c170a";

    /** @brief Customer FlowBootstrap script GUID. */
    private const string _NewGuid =
        "1e34642319d479a40d6b93ff9eb44254";

    /** @brief Tutorial bootstrap class identifier in scenes. */
    private const string _OldClass =
        "Assembly-CSharp::RiverExplorer.FlowTutorial." +
        "FlowTutorialBootstrap";

    /** @brief Customer FlowBootstrap class identifier. */
    private const string _NewClass =
        "Assembly-CSharp::FlowBootstrap";

    /** @brief Customer bootstrap asset path. */
    private const string _BootstrapPath =
        "Assets/RiverExplorer/Flow/Samples/HelloFlow/" +
        "FlowBootstrap.cs";

    /**
     * @brief Convert Lesson_01 and Lesson_02 scenes.
     *
     * @note Refuses in Play mode. Each scene file is read as
     * text, the script GUID and class identifier are
     * replaced, and the FlowFile line is left untouched.
     * Running it twice changes nothing the second time.
     */
    [MenuItem("RiverExplorer/Flow Tutorial/" +
        "Convert Scenes To Customer FlowBootstrap")]
    public static void ConvertScenes()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog(
                "Convert scenes",
                "Stop Play first, then choose this menu item " +
                "again. Nothing was changed.",
                "OK");
            return;
        }
        if (!File.Exists(_BootstrapPath))
        {
            EditorUtility.DisplayDialog(
                "Convert scenes",
                "The customer package is not imported yet. " +
                "Import RiverExplorerFlow-0.1.2.unitypackage " +
                "first, wait for compiling to finish, then " +
                "choose this menu item again. Nothing was " +
                "changed.",
                "OK");
            return;
        }
        string[] ScenePaths =
        {
            "Assets/Scenes/Lesson_01.unity",
            "Assets/Scenes/Lesson_02.unity"
        };
        int Changed = 0;
        foreach (string ScenePath in ScenePaths)
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogError("[FLOW-TUTORIAL] Scene not " +
                    "found: " + ScenePath);
                continue;
            }
            string Text = File.ReadAllText(ScenePath);
            if (!Text.Contains(_OldGuid))
            {
                Debug.Log("[FLOW-TUTORIAL] " + ScenePath +
                    " already uses the customer " +
                    "FlowBootstrap. Nothing changed there.");
                continue;
            }
            Text = Text.Replace(_OldGuid, _NewGuid);
            Text = Text.Replace(_OldClass, _NewClass);
            File.WriteAllText(ScenePath, Text);
            Changed++;
            Debug.Log("[FLOW-TUTORIAL] " + ScenePath +
                " now uses the customer FlowBootstrap, " +
                "with its saved FlowFile value kept.");
        }
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog(
            "Convert scenes",
            Changed + " scene file(s) converted. Open " +
            "Lesson_02 and press Play. Success is the four " +
            "Lesson 2 messages in order.",
            "OK");
    }
}
