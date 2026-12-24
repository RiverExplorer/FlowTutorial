/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowTutorialBootstrap.cs
 * @brief Start Flow in a tutorial scene.
 *
 * This is the only tutorial-specific code a lesson scene
 * needs.  It creates the generic FlowSession component,
 * tells it which Flow file to load from StreamingAssets,
 * and begins the load.  Everything else -- the message
 * panel, the buttons, the waiting -- is generic UnitySupport
 * behavior driven by the Flow file itself, so a reader
 * changes the lesson by editing Flow, not C#.
 */

using UnityEngine;
// The session component, aliased: a global FlowSession
// type already exists (the native session handle), so
// the bare name would be ambiguous.
using FlowSessionBehaviour =
    RiverExplorer.UnitySupport.FlowSession;

namespace RiverExplorer.FlowTutorial
{
    /**
     * @brief Loads one Flow file when the scene starts.
     * @note The Editor menu "RiverExplorer/Flow Tutorial/
     *       Set Up Lesson 01 Scene" creates the object that
     *       carries this component, together with the Canvas
     *       Flow.UI.Ask draws on, so no Inspector wiring is
     *       needed by hand.
     */
    public class FlowTutorialBootstrap : MonoBehaviour
    {
        /**
         * @brief The Flow file to load, relative to
         *        StreamingAssets.
         * @note Lesson 1 loads "Flow/Lesson01-Flow.xml",
         *       which is identical to the downloadable
         *       example in the tutorial repository.
         */
        [Tooltip("The Flow file to load, relative to " +
            "StreamingAssets, for example " +
            "Flow/Lesson01-Flow.xml.")]
        public string FlowFile = "Flow/Lesson01-Flow.xml";

        /**
         * @brief Create the Flow session and begin loading.
         * @note Runs once when the scene starts.  A second
         *       bootstrap in the same scene does nothing, so
         *       the Flow file is never loaded twice.
         */
        void Awake()
        {
            if (FlowSessionBehaviour.Instance != null)
            {
                Debug.Log("[FLOW-TUTORIAL] A Flow session " +
                    "already exists, so this bootstrap " +
                    "does nothing.");
                return;
            }
            FlowSessionBehaviour.LogTag = "[FLOW-TUTORIAL]";
            FlowSessionBehaviour Session =
                gameObject.AddComponent<FlowSessionBehaviour>();
            Session.Configure(FlowFile, null);
            Session.BeginLoad();
            Debug.Log("[FLOW-TUTORIAL] Loading Flow file " +
                FlowFile + " from StreamingAssets.");
        }
    }
}
