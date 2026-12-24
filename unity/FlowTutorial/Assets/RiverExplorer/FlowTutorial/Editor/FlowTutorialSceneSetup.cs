/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowTutorialSceneSetup.cs
 * @brief One menu item that sets up the Lesson 1 scene.
 *
 * The menu item opens Assets/Scenes/Lesson_01.unity and
 * makes sure the scene holds everything Lesson 1 needs:
 * the template camera, a screen-space Canvas registered
 * as the Flow.UI panel, an EventSystem the mouse can use,
 * and the bootstrap object that loads the Flow file.
 * Running it again changes nothing that is already right,
 * so it is safe to run after any manual edit.  Nothing is
 * wired by hand in the Inspector.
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
            if (!EditorSceneManager
                    .SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("[FLOW-TUTORIAL] Scene setup " +
                    "cancelled; nothing was changed.");
                return;
            }
            Scene LessonScene = EditorSceneManager.OpenScene(
                Lesson01ScenePath, OpenSceneMode.Single);
            EnsureCamera();
            EnsureFlowCanvas();
            EnsureEventSystem();
            GameObject Bootstrap = EnsureBootstrap();
            EditorSceneManager.MarkSceneDirty(LessonScene);
            EditorSceneManager.SaveScene(LessonScene);
            Selection.activeGameObject = Bootstrap;
            Debug.Log("[FLOW-TUTORIAL] Lesson_01 is set " +
                "up and saved. Press Play: the Flow " +
                "message should appear with an ACK button.");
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
         * @return The object carrying FlowTutorialBootstrap.
         * @note Its FlowFile field names the Lesson 1 Flow
         *       file in StreamingAssets; that is the one
         *       value a later lesson changes.
         */
        static GameObject EnsureBootstrap()
        {
            FlowTutorialBootstrap Existing =
                Object.FindFirstObjectByType
                    <FlowTutorialBootstrap>();
            if (Existing != null)
            {
                if (string.IsNullOrEmpty(Existing.FlowFile))
                    Existing.FlowFile =
                        "Flow/Lesson01-Flow.xml";
                return Existing.gameObject;
            }
            GameObject BootstrapObject =
                new GameObject("FlowTutorial");
            FlowTutorialBootstrap Bootstrap =
                BootstrapObject.AddComponent
                    <FlowTutorialBootstrap>();
            Bootstrap.FlowFile = "Flow/Lesson01-Flow.xml";
            return BootstrapObject;
        }
    }
}
