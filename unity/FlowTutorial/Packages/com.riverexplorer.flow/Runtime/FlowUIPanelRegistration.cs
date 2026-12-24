/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowUIPanelRegistration.cs
 * @brief Register this Canvas as a named Flow.UI panel.
 *
 * Attach this component to a Canvas object -- for example
 * the central display -- and set PanelName in the Inspector
 * to the panel name, CentralDisplay unless it is changed.
 * That is all the wiring there is: Flow.UI.Ask builds its
 * message and buttons on this Canvas at runtime, as its
 * child, so a flat overlay and a rotating world-space
 * display both carry the message with no scene code naming
 * the panel, on PC and on Oculus/Android alike (Doug,
 * 2026-12-22: less or no scene or game specific C#; data in
 * the Inspector, behavior generic).  The first panel
 * registered is the default Ask panel.
 *
 * Registration waits until the Flow session is ready,
 * retrying each frame,
 * because a scene object can wake before the Flow file
 * has loaded; a registration handed over before the host
 * exists is held by the session and given to the host
 * when it attaches.  An Ask that arrives
 * before any panel registers waits in the host queue and
 * shows when this panel registers.  Disabling or destroying
 * the component unregisters the panel; the Canvas itself
 * stands.
 */

using UnityEngine;

// The session component, aliased: a global FlowSession type
// already exists (the native session handle), so the bare
// name would be ambiguous.
using FlowSessionBehaviour =
    RiverExplorer.UnitySupport.FlowSession;

/**
 * @brief Inspector-driven Flow.UI panel registration.
 * @note The Canvas is this object's own Canvas component.
 *       At registration, and again when an Ask shows, the
 *       host makes it pressable with no scene wiring: a
 *       GraphicRaycaster when it has none, a camera for a
 *       world-space Canvas that has none assigned, and
 *       the XR ray/poke path found by reflection, so the
 *       Ask buttons answer mouse, touch, a VR ray and a
 *       poke alike.  No test script is needed for that.
 */
[RequireComponent(typeof(Canvas))]
public class FlowUIPanelRegistration : MonoBehaviour
{
    /** @brief The panel name Flow.UI knows this Canvas by. */
    [Tooltip("The panel name for this Canvas, for example " +
        "CentralDisplay. The first panel registered is the " +
        "default Ask panel. No colon.")]
    public string PanelName = "CentralDisplay";

    /** @brief True once the session holds this registration. */
    bool _Registered;

    /** @brief The Canvas registered, kept for unregistering. */
    Canvas _PanelCanvas;

    /** @brief Try to register as soon as the object wakes. */
    void OnEnable()
    {
        TryRegister();
    }

    /**
     * @brief Keep trying until the Flow session is ready.
     * @note One attempt a frame until registered, then
     *       nothing: the session loads its Flow file after
     *       scene objects wake, so the first attempt can be
     *       too early through no fault of the data.
     */
    void Update()
    {
        if (!_Registered)
            TryRegister();
    }

    /** @brief Unregister when the component is disabled. */
    void OnDisable()
    {
        if (_Registered)
            FlowSessionBehaviour.UnregisterNamedUIPanel(
                PanelName, _PanelCanvas);
        _Registered = false;
        _PanelCanvas = null;
    }

    /**
     * @brief Register this Canvas under PanelName when able.
     * @note Missing data registers nothing and says so once
     *       in the Console, in words, naming the field to
     *       set, instead of guessing a name from the object.
     */
    void TryRegister()
    {
        if (_Registered)
            return;
        if (string.IsNullOrEmpty(PanelName))
        {
            Debug.LogError("[FLOW-UI] " + gameObject.name
                + " has FlowUIPanelRegistration with no "
                + "PanelName. Set PanelName in the Inspector, "
                + "for example CentralDisplay.");
            enabled = false;
            return;
        }
        _PanelCanvas = GetComponent<Canvas>();
        if (_PanelCanvas == null)
        {
            Debug.LogError("[FLOW-UI] " + gameObject.name
                + " has FlowUIPanelRegistration but no Canvas. "
                + "Attach it to the Canvas object that should "
                + "show Flow.UI.Ask messages.");
            enabled = false;
            return;
        }
        _Registered = FlowSessionBehaviour.RegisterNamedUIPanel(
            PanelName, _PanelCanvas);
        if (_Registered)
            Debug.Log("[FLOW-UI] Registered panel \""
                + PanelName + "\" on " + gameObject.name
                + ". Flow.UI.Ask messages will show there.");
    }
}
