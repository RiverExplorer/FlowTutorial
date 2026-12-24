using System.IO;
using UnityEditor;
using UnityEngine;

namespace RiverExplorer.FlowTutorial.Editor
{
    /**
     * @brief Authoring menu item that captures the Game view to a PNG
     *        file for the Flow tutorial pages.
     *
     * @note This is an authoring tool for making the tutorial pictures.
     *       A student never needs it. It works during Play: set the
     *       Game view to 1920x1080, press Play, wait for the message
     *       the shot list names, then choose the menu item. The save
     *       dialog starts in D:/Tutorial/images/ and the picture is
     *       saved at the Game view size. Keep the exact filename from
     *       docs/PICTURE-SHOT-LIST.md so the lesson page finds it.
     */
    public static class FlowTutorialScreenshot
    {
        /**
         * @brief Capture the Game view to a PNG chosen in a save dialog.
         */
        [MenuItem("RiverExplorer/Flow Tutorial/Capture Game View Picture")]
        public static void CaptureGameViewPicture()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.LogError("[FLOW-TUTORIAL] Capture Game View Picture works during Play. " +
                    "Press Play, wait for the message you want, then choose the menu item again. " +
                    "Nothing was captured.");
                return;
            }

            string Folder = "D:/Tutorial/images";
            Directory.CreateDirectory(Folder);
            string SceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            string Suggested = SceneName.ToLowerInvariant().Replace("_", "-") + ".png";
            string Path = EditorUtility.SaveFilePanel(
                "Save the Game view picture", Folder, Suggested, "png");
            if (string.IsNullOrEmpty(Path))
            {
                Debug.Log("[FLOW-TUTORIAL] Picture capture cancelled. Nothing was saved.");
                return;
            }

            ScreenCapture.CaptureScreenshot(Path);
            Debug.Log("[FLOW-TUTORIAL] Game view picture saving to " + Path +
                " at the Game view size. Set the Game view to 1920x1080 for tutorial pictures. " +
                "The file appears when the frame finishes rendering.");
        }
    }
}
