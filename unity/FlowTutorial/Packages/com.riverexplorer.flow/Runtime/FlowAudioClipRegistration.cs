/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file FlowAudioClipRegistration.cs
 * @brief Register one AudioClip as named Flow media.
 *
 * Attach this component anywhere in the scene -- a holder
 * object is fine -- set MediaName in the Inspector to the
 * Loadable Name Flow will use, for example
 * RiverDunselFirstMessage, and set Clip to the AudioClip
 * asset.  That is all the wiring there is: Character.Speak
 * and Media.Play reach the clip by that name, and no scene
 * code names it, on PC and on Oculus/Android alike (Doug,
 * 2026-12-22: less or no scene or game specific C#; data
 * in the Inspector, behavior generic).  One component per
 * clip; a holder may carry several.
 *
 * Registration waits until the Flow session is ready,
 * retrying each frame, because a scene object can wake
 * before the Flow file has loaded.  Disabling or
 * destroying the component unregisters the clip; the clip
 * asset itself stands.
 */

using UnityEngine;

// The session component, aliased: a global FlowSession type
// already exists (the native session handle), so the bare
// name would be ambiguous.
using FlowSessionBehaviour =
    RiverExplorer.UnitySupport.FlowSession;

/**
 * @brief Inspector-driven Flow AudioClip registration.
 * @note The name registered is the Loadable Name Flow
 *       uses, exactly as typed: no empty name, no colon.
 *       Missing data registers nothing and says so in the
 *       Console, in words, naming the field to set,
 *       instead of guessing a name from the clip asset.
 */
public class FlowAudioClipRegistration : MonoBehaviour
{
    /** @brief The media name Flow knows this clip by. */
    [Tooltip("The media name for this clip, for example " +
        "RiverDunselFirstMessage. Character.Speak and " +
        "Media.Play use this exact name. No colon.")]
    public string MediaName = "";

    /** @brief The AudioClip asset Flow will play by name. */
    [Tooltip("The AudioClip asset to register under " +
        "MediaName.")]
    public AudioClip Clip;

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
            FlowSessionBehaviour.UnregisterNamedAudioClip(
                _RegisteredName);
        _Registered = false;
        _RegisteredName = "";
    }

    /**
     * @brief Register Clip under MediaName when able.
     * @note Missing data registers nothing and says so once
     *       in the Console, in words, naming the field to
     *       set, instead of guessing a name from the clip.
     */
    void TryRegister()
    {
        if (_Registered)
            return;
        if (string.IsNullOrEmpty(MediaName)
                || MediaName.IndexOf(':') >= 0)
        {
            Debug.LogError("[FLOW] " + gameObject.name
                + " has FlowAudioClipRegistration with no "
                + "usable MediaName. Set MediaName in the "
                + "Inspector, for example "
                + "RiverDunselFirstMessage, with no colon.");
            enabled = false;
            return;
        }
        if (Clip == null)
        {
            Debug.LogError("[FLOW] " + gameObject.name
                + " has FlowAudioClipRegistration for \""
                + MediaName + "\" but no Clip. Set Clip in "
                + "the Inspector to the AudioClip asset Flow "
                + "should play.");
            enabled = false;
            return;
        }
        _Registered =
            FlowSessionBehaviour.RegisterNamedAudioClip(
                MediaName, Clip);
        if (_Registered)
        {
            _RegisteredName = MediaName;
            Debug.Log("[FLOW] Registered audio clip \""
                + MediaName + "\" (" + Clip.name
                + "). Character.Speak and Media.Play will "
                + "name it.");
        }
    }
}
