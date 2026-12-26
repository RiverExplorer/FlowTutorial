/**
 * @copyright (C) 2026 RiverExplorer Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowBootstrap.cs
 * @brief Start Flow in a scene.
 *
 * Add this component to an empty GameObject. It creates the
 * Flow session and loads the Flow file named in the Inspector
 * from StreamingAssets. Your scene also needs a Canvas with
 * FlowUIPanelRegistration (Panel Name MainPanel) and an
 * EventSystem, so Flow.UI.Ask messages have somewhere to show.
 */

using UnityEngine;
using FlowSessionBehaviour =
    RiverExplorer.UnitySupport.FlowSession;

/**
 * @brief Loads one Flow file when the scene starts.
 */
public class FlowBootstrap : MonoBehaviour
{
    /**
     * @brief The Flow file to load, relative to StreamingAssets.
     */
    [Tooltip("The Flow file to load, relative to " +
        "StreamingAssets, for example Flow/HelloFlow.xml.")]
    public string FlowFile = "Flow/HelloFlow.xml";

    /**
     * @brief Create the Flow session and begin loading.
     */
    void Awake()
    {
        if (FlowSessionBehaviour.Instance != null)
        {
            return;
        }
        FlowSessionBehaviour Session =
            gameObject.AddComponent<FlowSessionBehaviour>();
        Session.Configure(FlowFile, null);
        Session.BeginLoad();
    }
}
