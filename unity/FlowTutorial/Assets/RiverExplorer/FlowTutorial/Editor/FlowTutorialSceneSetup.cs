/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowTutorialSceneSetup.cs
 * @brief Menu items that set up the tutorial lesson scenes.
 *
 * Each menu item opens its lesson scene and makes sure
 * the scene holds everything the lesson needs: the
 * template camera, a screen-space Canvas registered as
 * the Flow.UI panel, an EventSystem the mouse can use,
 * and the bootstrap object that loads the lesson's Flow
 * file.  A lesson scene that does not exist yet is
 * created by copying the Lesson 1 scene, so every lesson
 * starts from the same proven layout.  Running a menu
 * item again changes nothing that is already right, so
 * it is safe to run after any manual edit.  Nothing is
 * wired by hand in the Inspector.  These menu items are
 * authoring steps for building the tutorial; a reader
 * only opens the finished scene and presses Play.
 */

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RiverExplorer.FlowTutorial.Editor
{
    /**
     * @brief Editor setup for the Flow tutorial scenes.
     */
    public static class FlowTutorialSceneSetup
    {
        /** @brief Where the Lesson 1 scene lives. */
        const string Lesson01ScenePath =
            "Assets/Scenes/Lesson_01.unity";

        /** @brief Where the Lesson 2 scene lives. */
        const string Lesson02ScenePath =
            "Assets/Scenes/Lesson_02.unity";

        /** @brief Where the Lesson 3 scene lives. */
        const string Lesson03ScenePath =
            "Assets/Scenes/Lesson_03.unity";

        /**
         * @brief Open Lesson_01 and give it the Flow pieces.
         * @note Saves the scene when it is done.  If another
         *       scene has unsaved changes, Unity asks about
         *       them first, exactly as opening a scene by
         *       hand would.
         */
        [MenuItem("RiverExplorer/Flow Tutorial/" +
            "Set Up Lesson 01 Scene")]
        public static void SetUpLesson01Scene()
        {
            SetUpLessonScene(Lesson01ScenePath,
                "Flow/Lesson01-Flow.xml", "Lesson_01");
        }

        /**
         * @brief Open Lesson_02 and give it the Flow pieces.
         * @note Lesson_02 is created by copying Lesson_01
         *       when it does not exist yet, so the camera,
         *       Canvas, and EventSystem come with it; the
         *       bootstrap is then pointed at the Lesson 2
         *       Flow file.  Running this again only checks
         *       the scene and saves it.
         */
        [MenuItem("RiverExplorer/Flow Tutorial/" +
            "Set Up Lesson 02 Scene")]
        public static void SetUpLesson02Scene()
        {
            SetUpLessonScene(Lesson02ScenePath,
                "Flow/Lesson02-Flow.xml", "Lesson_02");
        }

        /**
         * @brief Open Lesson_03 and give it the Flow pieces.
         * @note Lesson_03 is created by copying Lesson_01
         *       when it does not exist yet, so the camera,
         *       Canvas, and EventSystem come with it; the
         *       bootstrap is then pointed at the Lesson 3
         *       Flow file.  Running this again only checks
         *       the scene and saves it.
         */
        [MenuItem("RiverExplorer/Flow Tutorial/" +
            "Set Up Lesson 03 Scene")]
        public static void SetUpLesson03Scene()
        {
            SetUpLessonScene(Lesson03ScenePath,
                "Flow/Lesson03-Flow.xml", "Lesson_03");
        }

        /**
         * @brief Set up one lesson scene.
         * @param ScenePath The scene asset path.
         * @param FlowFile The lesson Flow file, relative
         *        to StreamingAssets.
         * @param SceneName The scene name for messages.
         * @note A missing scene is copied from Lesson_01
         *       first, which keeps every script reference
         *       because the copy carries the same GUIDs.
         */
        static void SetUpLessonScene(string ScenePath,
            string FlowFile, string SceneName)
        {
            if (!EditorSceneManager
                    .SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("[FLOW-TUTORIAL] Scene setup " +
                    "cancelled; nothing was changed.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>
                    (ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(
                        Lesson01ScenePath, ScenePath))
                {
                    Debug.LogError("[FLOW-TUTORIAL] Could " +
                        "not create " + ScenePath +
                        " by copying " + Lesson01ScenePath +
                        ". Nothing was changed.");
                    return;
                }
                AssetDatabase.Refresh();
                Debug.Log("[FLOW-TUTORIAL] Created " +
                    ScenePath + " by copying " +
                    Lesson01ScenePath + ".");
            }
            Scene LessonScene = EditorSceneManager.OpenScene(
                ScenePath, OpenSceneMode.Single);
            EnsureCamera();
            EnsureFlowCanvas();
            EnsureEventSystem();
            GameObject Bootstrap = EnsureBootstrap(FlowFile);
            EditorSceneManager.MarkSceneDirty(LessonScene);
            EditorSceneManager.SaveScene(LessonScene);
            Selection.activeGameObject = Bootstrap;
            Debug.Log("[FLOW-TUTORIAL] " + SceneName +
                " is set up and saved. Press Play: the " +
                "first Flow message should appear with " +
                "an ACK button.");
        }

        /**
         * @brief Make sure a Main Camera exists.
         * @note The URP template scene already has one; a
         *       plain camera is created only when none is
         *       found, so the template backdrop is kept.
         */
        static void EnsureCamera()
        {
            if (Camera.main != null)
                return;
            GameObject CameraObject =
                new GameObject("Main Camera");
            CameraObject.tag = "MainCamera";
            CameraObject.AddComponent<Camera>();
            CameraObject.AddComponent<AudioListener>();
            CameraObject.transform.position =
                new Vector3(0f, 1f, -10f);
        }

        /**
         * @brief Make sure the Flow.UI panel Canvas exists.
         * @note The Canvas is a screen-space overlay named
         *       FlowCanvas, scaled to a 1920 by 1080
         *       reference, carrying FlowUIPanelRegistration
         *       with panel name MainPanel.  Flow.UI.Ask
         *       builds its message and buttons on it at
         *       runtime; the scene holds no message objects.
         */
        static void EnsureFlowCanvas()
        {
            FlowUIPanelRegistration Existing =
                Object.FindFirstObjectByType
                    <FlowUIPanelRegistration>();
            if (Existing != null)
            {
                if (string.IsNullOrEmpty(Existing.PanelName))
                    Existing.PanelName = "MainPanel";
                return;
            }
            GameObject CanvasObject =
                new GameObject("FlowCanvas");
            Canvas PanelCanvas =
                CanvasObject.AddComponent<Canvas>();
            PanelCanvas.renderMode =
                RenderMode.ScreenSpaceOverlay;
            CanvasScaler Scaler =
                CanvasObject.AddComponent<CanvasScaler>();
            Scaler.uiScaleMode =
                CanvasScaler.ScaleMode.ScaleWithScreenSize;
            Scaler.referenceResolution =
                new Vector2(1920f, 1080f);
            CanvasObject.AddComponent<GraphicRaycaster>();
            FlowUIPanelRegistration Registration =
                CanvasObject.AddComponent
                    <FlowUIPanelRegistration>();
            Registration.PanelName = "MainPanel";
        }

        /**
         * @brief Make sure the mouse can press the buttons.
         * @note One EventSystem with the Input System UI
         *       module, because this project uses the Input
         *       System package.  A legacy Standalone Input
         *       Module found in its place is replaced.
         */
        static void EnsureEventSystem()
        {
            EventSystem Existing =
                Object.FindFirstObjectByType<EventSystem>();
            if (Existing == null)
            {
                GameObject EventObject =
                    new GameObject("EventSystem");
                Existing = EventObject
                    .AddComponent<EventSystem>();
            }
            StandaloneInputModule Legacy = Existing
                .GetComponent<StandaloneInputModule>();
            if (Legacy != null)
                Object.DestroyImmediate(Legacy);
            if (Existing.GetComponent
                    <InputSystemUIInputModule>() == null)
            {
                Existing.gameObject.AddComponent
                    <InputSystemUIInputModule>();
            }
        }

        /**
         * @brief Make sure the bootstrap object exists.
         * @param FlowFile The lesson Flow file, relative
         *        to StreamingAssets.
         * @return The object carrying FlowTutorialBootstrap.
         * @note The FlowFile field is set to this lesson's
         *       file every time, because a scene copied
         *       from Lesson_01 still names the Lesson 1
         *       file until this step corrects it.
         */
        static GameObject EnsureBootstrap(string FlowFile)
        {
            FlowTutorialBootstrap Existing =
                Object.FindFirstObjectByType
                    <FlowTutorialBootstrap>();
            if (Existing != null)
            {
                Existing.FlowFile = FlowFile;
                return Existing.gameObject;
            }
            GameObject BootstrapObject =
                new GameObject("FlowTutorial");
            FlowTutorialBootstrap Bootstrap =
                BootstrapObject.AddComponent
                    <FlowTutorialBootstrap>();
            Bootstrap.FlowFile = FlowFile;
            return BootstrapObject;
        }
    }
}
