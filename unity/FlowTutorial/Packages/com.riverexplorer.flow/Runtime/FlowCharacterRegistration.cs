/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowCharacterRegistration.cs
 * @brief Register this object as a named Flow character.
 *
 * Attach this component to a character object -- for
 * example the RiverDunsel hologram at the PersonalShip
 * projector -- and set CharacterName in the Inspector to
 * the name Flow will use, RiverDunsel unless it is
 * changed.  That is all the wiring there is: Flow.Character
 * calls (Speak, SitOn, MoveTo and the rest) name the
 * character, and no scene code names it, on PC and on
 * Oculus/Android alike (Doug, 2026-12-22: less or no scene
 * or game specific C#; data in the Inspector, behavior
 * generic).  CharacterObject may name a different object
 * than the one carrying this component; left empty, this
 * object itself is the character, and its Animator is
 * found in its children by the host.
 *
 * Registration waits until the Flow session is ready,
 * retrying each frame, because a scene object can wake
 * before the Flow file has loaded.  Disabling or
 * destroying the component unregisters the character; the
 * object itself stands.
 */

using UnityEngine;

// The session component, aliased: a global FlowSession type
// already exists (the native session handle), so the bare
// name would be ambiguous.
using FlowSessionBehaviour =
    RiverExplorer.UnitySupport.FlowSession;

/**
 * @brief Inspector-driven Flow character registration.
 * @note The name registered is the name Flow uses, exactly
 *       as typed: no empty name, no colon.  Missing data
 *       registers nothing and says so in the Console, in
 *       words, naming the field to set, instead of
 *       guessing a name from the object.
 */
public class FlowCharacterRegistration : MonoBehaviour
{
    /** @brief The character name Flow knows this object by. */
    [Tooltip("The character name for this object, for " +
        "example RiverDunsel. Flow.Character calls use " +
        "this exact name. No colon.")]
    public string CharacterName = "";

    /**
     * @brief The character's object, when it is not this one.
     * @note Left empty, the object carrying this component
     *       is registered.  Set it when the registration
     *       data lives on a holder object and the character
     *       stands elsewhere in the scene.
     */
    [Tooltip("The character object to register. Leave " +
        "empty to register the object this component is " +
        "attached to.")]
    public GameObject CharacterObject;

    /** @brief True once the session holds this registration. */
    bool _Registered;

    /** @brief The name registered, kept for unregistering. */
    string _RegisteredName = "";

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
            FlowSessionBehaviour.UnregisterNamedCharacter(
                _RegisteredName);
        _Registered = false;
        _RegisteredName = "";
    }

    /**
     * @brief Register the character under CharacterName.
     * @note Missing data registers nothing and says so once
     *       in the Console, in words, naming the field to
     *       set, instead of guessing a name from the object.
     */
    void TryRegister()
    {
        if (_Registered)
            return;
        if (string.IsNullOrEmpty(CharacterName)
                || CharacterName.IndexOf(':') >= 0)
        {
            Debug.LogError("[FLOW] " + gameObject.name
                + " has FlowCharacterRegistration with no "
                + "usable CharacterName. Set CharacterName "
                + "in the Inspector, for example RiverDunsel, "
                + "with no colon.");
            enabled = false;
            return;
        }
        GameObject Character = CharacterObject != null
            ? CharacterObject : gameObject;
        _Registered =
            FlowSessionBehaviour.RegisterNamedCharacter(
                CharacterName, Character);
        if (_Registered)
        {
            _RegisteredName = CharacterName;
            Debug.Log("[FLOW] Registered character \""
                + CharacterName + "\" on " + Character.name
                + ". Flow.Character calls will name it.");
        }
    }
}
