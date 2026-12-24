/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @brief The Unity host for FDL Layer 4: Place, Resources,
 *        Interaction, Look, Media (tone, audio, video and
 *        haptic), Character, Input and UI.
 *
 * @note This is the engine half of the Layer 4 seam.  RiverFlowFdl.cs
 *       stays engine-free; this file references UnityEngine, owns the
 *       name-to-GameObject registry Flow names objects by, moves the
 *       objects Flow.Place tells it to move, pushes Bind Read poses
 *       back into Flow variables, and resolves a Loadable Path to a
 *       primitive or a StreamingAssets file.  The DLL owns the other
 *       half: the Bind table and its Write dispatch (a Flow Set of a
 *       Write-bound variable arrives here as an ordinary synchronous
 *       Place.SetPosition or Place.SetTransform call, echo already
 *       suppressed by value compare in the DLL), and the Loadable
 *       reference counts (Load is dispatched only on the 0-to-1 edge,
 *       Unload only on the 1-to-0 edge, so this host never counts).
 *
 * @note A plain class, not a MonoBehaviour, on purpose: the component
 *       that owns the RiverFlowFdl owns one of these too, calls
 *       Attach(Flow) once, and every frame calls Host.Update(dt)
 *       BEFORE Flow.Step(dt).  That order is the contract: moves
 *       advance on the host frame clock, a finished move fires
 *       Flow.Place.Moved and then completes its pending Wait call,
 *       Bind Read poses are pushed, and only then does Step run Flow
 *       with all of it queued in that order -- Moved heard before the
 *       waiting Task resumes.  Update takes its delta explicitly, so
 *       a test drives it deterministically frame by frame and a game
 *       passes Time.deltaTime.  Flow pause does not pause a move:
 *       the host clock is Unity's frame, not Flow's Step clock, and
 *       a move runs to arrival while Flow is paused, its completion
 *       queued for whenever Flow steps again.
 *
 * @note Coordinates are Unity's own, handed over unchanged: Position
 *       is transform.position (world), Rotation is EulerD degrees
 *       through Quaternion.Euler and read back through
 *       transform.eulerAngles (Unity's Euler order, whatever Unity
 *       does with the three angles is what Flow gets), Scale is
 *       transform.localScale.  A parented object's world scale is
 *       therefore not what Bind Read reports; the test scene is
 *       unparented, and a production host that parents placed objects
 *       must decide that question then, in words.  TransformOf and
 *       GetTransform report those same coordinates, as one
 *       Transform64 handed back through LibraryCall.SetResult inside
 *       the handler, before it returns true.
 *
 * @note Layer 4b+4c choices, stated so they can be corrected.
 *       Interaction touch is bounds overlap checked in Update among
 *       Flow-registered living objects, contact-counted per unordered
 *       name pair -- a stated deviation from scope decision 8, which
 *       said trigger colliders the host adds: bounds overlap is
 *       deterministic in Unity and in the headless stub alike and
 *       cannot interfere with Place through kinematic rigidbodies,
 *       and the Events and semantics are the same (Touched once on
 *       the 0-to-1 crossing, Untouched on 1-to-0, neither on
 *       unregister or destroy while touching).  Bounds are the
 *       encapsulated Renderer.bounds of the object's renderers, else
 *       its collider bounds, else a unit cube at its position; faces
 *       merely touching count as contact.  Bounds pairs fire in
 *       registration order; injected pairs fire in the order given;
 *       pair Waits match either order anyway.  Look captures the
 *       original sharedMaterials at the first Look call on an object;
 *       Slot indexes the flattened (renderer, material index) pairs
 *       of GetComponentsInChildren<Renderer>(true) in order; Color32
 *       is sRGB, converted to linear for the material, and a color
 *       fade interpolates in sRGB space, converting each frame;
 *       SetVisible is Renderer.enabled, so colliders and scripts keep
 *       running and Interaction still reports an invisible object.
 *       Media FadeAlpha completes at once -- this host has no
 *       display surface for video to fade on, and audio and haptic
 *       have no alpha to fade -- a Play of what is already playing
 *       or queued updates Volume only (and stops a volume fade),
 *       and the host clock, not AudioSource.time or
 *       VideoPlayer.time, is authoritative for when a playback
 *       ends.  Media kinds are decided here from the resource, as
 *       Section 20 leaves the kind to the application: Tone and
 *       bundle AudioClip assets are audio, a bundle VideoClip or a
 *       Video/<StreamingAssets file> Path is video (played through
 *       a VideoPlayer with no display surface, APIOnly, so its
 *       sound and its clock run and no picture is shown anywhere),
 *       and a Haptic/<Seconds>[/<Amplitude>] Path or a bundle
 *       TextAsset holding "<Seconds>[,<Amplitude>]" is a haptic
 *       pattern buzzed on both XR controllers.  GetLength answers
 *       the one-pass length in seconds, and refuses NoValue for a
 *       record that is not playable media, for a video whose
 *       length is not known yet, and for a playback currently
 *       looping, which has no end to measure.
 *
 * @note Choices this layer makes, stated so they can be corrected:
 *       a stopped move fires no Moved, and its pending Wait call
 *       completes Ok rather than hanging or erroring -- the Task that
 *       waited on a move somebody else replaced simply goes on.  A
 *       Seconds=0 Set fires Moved too: it arrived, instantly.  Load
 *       and Unload complete synchronously in this host, Wait or not;
 *       the pending-completion path is exercised by Place Wait, and
 *       an asynchronous loader later completes the same LibraryCall
 *       when its download lands.
 *
 * @note Section 17.7 slice 7a: a download Loadable's Load arrives
 *       with ContainerPaths (the verified cache files, newline
 *       joined, dependencies first), ContainerLocations, AssetPath
 *       and BaseUrl beside Name, Path and Activate.  This host never
 *       parses ${Base}, the catalog, or the cache: the DLL resolved
 *       and verified (size and digest) before dispatching, so a
 *       bundle Unity will not open here is a Unity-format failure,
 *       LoadFailed in words, never IntegrityFailed.  Each container
 *       is AssetBundle.LoadFromFile, deduplicated by cache path in
 *       this host (two Loadables sharing one container file share
 *       one bundle; LoadFromFile twice on one path errors in
 *       Unity) -- that is bundle-file counting only, the DLL still
 *       owns Loadable counting.  The asset AssetPath names is found
 *       in the containers (exact asset name, else the one asset
 *       whose file name matches its last segment); a GameObject is
 *       instantiated, named the Loadable Name, registered, and set
 *       active as Activate says, exactly as a Primitive is, so
 *       Place, Look and Interaction work on it at once.  A
 *       non-GameObject asset is kept as a bundle record with no
 *       registration.  Unload destroys the instance and releases
 *       the containers, Bundle.Unload(true) only when the host
 *       count for that path reaches 0.  Synchronous in 7a, like
 *       every Load in this host; LoadFromFileAsync plus a pending
 *       LibraryCall is the 7b download shape.
 *
 * @note Flow.Character: the application registers a character by
 *       name with RegisterCharacter (a GameObject, its Animator
 *       found in its children, or an Animator outright); a plain
 *       registered object is not a character and Character calls
 *       naming it refuse NoValue, as the draft's errors require.
 *       Speak (Doug, 2026-12-22) plays a voice Loadable at the
 *       character, shows it unless Show=false, and drives its
 *       mouth from the voice when it carries an expression
 *       player; no scene code names the character.
 *       This host owns the state machine -- gait, direction angle,
 *       speed, stance, item, action, handedness, jump, press --
 *       moves the object itself for Move/MoveTo (a
 *       CharacterController when one is present and enabled, the
 *       plain transform otherwise; MoveTo is a straight line that
 *       turns to face travel, no NavMesh is consulted), and feeds
 *       an Animator only the parameters that Animator actually
 *       declares (Speed in metres per second, SpeedNormalized
 *       and MotionSpeed 0..1, Angle in degrees, Seated and the
 *       other stance bools, InAir, Grounded, FreeFall, Moving, the Stance/Item/Gait/Handedness
 *       integers, and a trigger named for a Play action, Jump,
 *       Press, PressLeft or PressRight), so a controller with
 *       none of them still gets a character that moves, jumps,
 *       sits and fires its Events.  SetStance carries two extra
 *       optional Params beyond the draft's stance alone, at
 *       Doug's direction so Flow can say where to sit: Target, a
 *       String naming any registered object (its SeatPoint or
 *       Seat child when it has one, else the object itself, is
 *       the seat point, and its facing becomes the character's),
 *       and Position, a Vector3D32 seat point in world
 *       coordinates, with HasPosition a Bool saying the Position
 *       was really given -- an all-zero Position with no
 *       HasPosition reads as not given, so a declaration whose
 *       Position defaults to (0,0,0) is safe, and sitting at the
 *       world origin is spelled HasPosition=true.  Either one
 *       places the character on the seat point at once, for Sit
 *       or any stance; neither leaves it where it stands.
 *       SitOn and StandUp are the draft's Sitting pair (Doug,
 *       2026-12-22): SitOn goes to the seat (in front of it),
 *       turns to the seat's facing, and sits as a child of the
 *       seat point -- the Target's SitPoint child when it has
 *       one, else SeatPoint, Seat, or the Target itself -- at
 *       local Position (0,0,0 by default, Doug's rule) and local
 *       Rotation, stance Sit, so the chair moving in Flow
 *       carries the seated character with it; no chair code in
 *       C#.  StandUp stands, unparents to the parent the
 *       character had before sitting, and steps off to where
 *       it sat down from (kept in seat-local coordinates, so a
 *       chair that spun or slid in Flow steps its sitter off
 *       beside where the chair now stands), stance Stand.
 *       Instant seats at once; Wait returns when seated, or
 *       when stood and stepped off.  With no Target, Position
 *       and Rotation are the world seat point itself and
 *       nothing parents.  Flow.Input.SetActionEnabled gates a
 *       named input action the application registered with
 *       RegisterInputAction or RegisterInputActions -- the
 *       actual InputAction objects its code reads, because
 *       Unity keeps no global list of actions to find by name;
 *       an unregistered name refuses NoValue in words, never a
 *       silent no-op.
 * @note Flow.UI (Doug, 2026-12-22): Ask shows one message with
 *       buttons on a Canvas the application registered with
 *       RegisterUIPanel -- the first panel registered is the
 *       default Ask panel -- and the answer comes back as the
 *       Flow.UI.Answered Event, Id and Button, Button empty on
 *       a Seconds timeout.  Ask itself never blocks: the Call
 *       returns at once and Flow waits for the Event, or does
 *       not.  Asks queue first in, first out, one message at a
 *       time on the one default panel, and an Ask that arrives
 *       before any panel registers waits in the queue and shows
 *       when the first panel registers; its Seconds timeout
 *       counts only while it is shown.  The message panel, its
 *       text and its buttons are built at runtime as children
 *       of the registered Canvas, in UnityEngine.UI with no
 *       TextMeshPro dependency, so a flat overlay canvas and a
 *       rotating world-space display both carry it with no
 *       scene wiring: as a child it follows the canvas exactly.
 *       Buttons are ordinary Unity UI Buttons, so mouse, touch,
 *       and a VR ray or poke through the application's XR UI
 *       input all press them the standard EventSystem way.
 *       Registering a panel and showing an Ask both make the
 *       panel pressable with no scene wiring and no hard XR
 *       reference: a GraphicRaycaster is added to its Canvas
 *       when it has none, a world-space Canvas with no camera
 *       assigned is given Camera.main, or the first enabled
 *       Camera in the scene when no camera carries the
 *       MainCamera tag, retrying late every frame while an
 *       Ask shows because a loader may connect the camera
 *       after the scene starts, and the XR Interaction
 *       Toolkit pieces a ray or poke interactor needs -- a
 *       TrackedDeviceGraphicRaycaster on the Canvas and an
 *       enabled XRUIInputModule on the EventSystem -- are
 *       found by reflection and added when missing, so this
 *       host still compiles and runs in a project without
 *       the toolkit, logging in plain words when the toolkit
 *       is not there.  An EventSystem is created (Input
 *       System module when the Input System is present) only
 *       when the scene has none at all, so an application's
 *       own XR EventSystem is never replaced.  Only one
 *       input module can be active on an EventSystem, so
 *       when the XR module stands there the host turns its
 *       mouse and touch input on, turns its built-in
 *       fallback actions on (a module added at runtime
 *       carries no point or click actions of its own, so
 *       without the fallback the mouse is dead), and
 *       disables any other input module on that
 *       EventSystem, logging each in plain words; mouse,
 *       touch, ray and poke then all press the same
 *       buttons through the one XR module.  A direct
 *       mouse raycast in AdvanceUI backs that up, because
 *       the XR module does not support mouse on
 *       world-space UI while running in an XR context.  This absorbs the
 *       test-only UITestCanvasCamera script (Doug,
 *       2026-12-22); that script is not needed any more.
 *       Animation packs are the stated stub: AddAnimations takes
 *       a Loadable pack by name (an AnimatorOverrideController
 *       asset is really applied and really restored on removal;
 *       any other loaded pack is recorded and its Pack.Name
       gait/stance/item/action names become known), a pack
 *       naming no Loadable refuses LoadFailed in the DLL, and
 *       removal falls gait back to
 *       Walk, stance to Stand, item to None and stops a pack
 *       action.  Pressing is a timed state machine per hand with
 *       the Pressed Event at the touch; it sets Animator
 *       parameters and records the press point, but does no bone
 *       IK, because OnAnimatorIK reaches a MonoBehaviour on the
 *       Animator's object and this host is a plain class -- an
 *       application that wants the finger to land adds that
 *       component and reads CharacterStateOf.  Bind Read pushes
 *       the Flow.Character.State Record at once and on change,
 *       private presses withheld; Bind Write polls the variable
 *       each Update and makes the character do what it says, in
 *       place, with the draft's fallbacks for names this host
 *       does not know and no Events fired for a mirrored state.
 *
 * @note Flow.Place.Find, GetChildren and ObjectRef: downloaded
 *       Flow finds its objects itself, with no RegisterObject from
 *       C# -- Find('CaptainChair/SitPoint') searches every loaded
 *       scene's roots recursively, inactive objects included (a
 *       seat under an inactive chair is still the seat, and Place
 *       can move an inactive object), plus every registered object
 *       and every object this host has already handed an ObjectRef
 *       for, each object counted once however many of those lists
 *       it stands in.  A DontDestroyOnLoad object is in no loaded
 *       scene's roots, so it is found only when registered or
 *       already known; that is the stated edge of the search.  The
 *       ObjectRef handed back carries five children -- Id (the
 *       GameObject's instance id as text, "" for empty), Exists,
 *       Name, Path and Transform (the object's current pose, the
 *       same nine numbers TransformOf answers) -- because that
 *       is the shape the C API carries; a text-only ObjectRef is
 *       refused by the DLL.  The empty ObjectRef is Id "",
 *       Exists false, Name and Path "", Transform no value.
 *       Those members are a snapshot from when Find or
 *       GetChildren answered, not a live query: an object moved,
 *       renamed or destroyed afterwards still reads its old
 *       Name, Path and Transform in Flow, and Exists still reads
 *       true, until Flow Finds it again or asks TransformOf.
 *       The DLL turns an ObjectRef Param back into the marker
 *       string this host resolves by that id, so a renamed or
 *       reparented object is still the same object when named,
 *       and a destroyed one resolves to nothing (NoValue) when
 *       named, even though its snapshot members still read.  Every library Object, Target and
 *       Source Param -- Place, Look, Media, Interaction and
 *       Character alike -- goes through the one ResolveObject: a
 *       registered name first (the name the application chose
 *       wins over a same-named scene object, exactly as before),
 *       then the marker, then Find's path matching, case-sensitive
 *       throughout; no match is NoValue, more than one is
 *       Ambiguous and the Call does nothing.  Find itself is pure
 *       scene matching and ignores registration: two SitPoints are
 *       Ambiguous to Find even when one is registered, while a
 *       plain Object Param naming the registered one still gets
 *       it.  State this host keeps per object -- a move, a Look
 *       capture, a Bind, an Interaction registration -- is keyed
 *       by the object's registered name when it has one, else by
 *       its ObjectRef marker, so the same object reached by name,
 *       by path and by ObjectRef is one object here, and Moved or
 *       Faded reports that key.  The search walks the scene on
 *       each unregistered name or path; a registered name and a
 *       known ObjectRef never walk.
 */
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.XR;
#if UNITY_6000_5_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

/**
 * @brief The Flow libraries, implemented against Unity.
 * @note One host serves one RiverFlowFdl.  All calls on the main
 *       thread, the thread that Steps Flow.  Library refusals throw
 *       FlowLibraryException with their Kind -- NoValue for an object
 *       that is not there, Ambiguous for a path matching more
 *       than one object, OutOfRange for a bad Ease, Direction
 *       or negative Seconds, LoadFailed for a Path this host cannot
 *       resolve -- and the shim turns the throw into the Call's Error.
 */
#if UNITY_6000_5_OR_NEWER
[NoAutoStaticsCleanup]
#endif
public sealed class RiverFlowUnityHost
{
    /**
     * @brief The material asset shipped with this host, by
     *        Resources name: Assets/RiverExplorer/Resources/
     *        RiverFlowCube.mat in the host package.
     * @note Why a shipped asset, for every application: a build
     *       strips shaders no scene material references.  Flow
     *       creates objects and materials at runtime, so nothing
     *       referenced URP Lit on their behalf and runtime cubes
     *       rendered pink (missing shader) in Doug's exe,
     *       2026-12-13, while the editor looked right.  A material
     *       in a Resources folder is always included in a build,
     *       so including this host folder keeps URP Lit in any
     *       application's build -- no Always Included Shaders
     *       step, no project settings.  Every material this host
     *       makes clones that asset first; Shader.Find is only
     *       the fallback when the asset did not arrive.
     */
    public const string ShippedMaterialName = "RiverFlowCube";

    /** @brief The missing-asset warning fires once per process. */
    static bool _ShippedMaterialWarned;

    /** @brief The no-Flow.UI-in-this-DLL warning, once per process. */
    static bool _UIHandlerWarned;

    /**
     * @brief A new material on a shader that ships with the host.
     * @return A clone of the shipped Resources material, else a
     *         material on the first built-in shader found, else
     *         null.  The caller owns it; the shipped asset itself
     *         is never handed out or mutated.
     * @note A shipped asset whose shader is missing (the .mat
     *       arrived but its shader GUID does not resolve in this
     *       project's render pipeline package) is treated as not
     *       arrived: warning in words, Shader.Find fallback.
     */
    public static Material CreateHostMaterial()
    {
        Material Asset = Resources.Load<Material>(ShippedMaterialName);
        if (Asset != null && Asset.shader != null
            && !Asset.shader.name.Contains("InternalErrorShader"))
            return new Material(Asset);
        Shader Built = FindBuiltInShader();
        if (!_ShippedMaterialWarned)
        {
            _ShippedMaterialWarned = true;
            Debug.LogWarning("[RiverFlow] Shipped material Assets/"
                + "RiverExplorer/Resources/" + ShippedMaterialName
                + ".mat " + (Asset == null ? "not found" : "has no "
                + "resolvable shader") + "; falling back to Shader.Find ("
                + (Built != null ? Built.name : "none, objects may be pink")
                + "). Check the host Resources folder extracted with "
                + "RiverFlowUnityHost.cs, then rebuild.");
        }
        return Built != null ? new Material(Built) : null;
    }

    /**
     * @brief Dress a runtime-created object in host material.
     * @param Object The object; every renderer slot whose material
     *        is missing or on the error shader gets a host
     *        material clone.  Slots wearing a real material keep
     *        it -- a scene object's own look is not ours to change.
     * @note CreatePrimitive's default material is exactly the
     *       stripped-shader case in a build, and in the editor it
     *       is a shared default no application chose; primitive
     *       Loadables therefore dress every slot.  That is
     *       DressPrimitive below, not this.
     */
    public static void DressObject(GameObject Object)
    {
        if (Object == null)
            return;
        foreach (Renderer One in Object.GetComponentsInChildren<Renderer>(true))
        {
            Material[] Shared = One.sharedMaterials;
            bool Changed = false;
            for (int Index = 0; Index < Shared.Length; Index++)
            {
                Material Worn = Shared[Index];
                if (Worn != null && Worn.shader != null
                    && !Worn.shader.name.Contains("InternalErrorShader"))
                    continue;
                Material Made = CreateHostMaterial();
                if (Made == null)
                    continue;
                if (Worn != null)
                    CopyMainColor(Worn, Made);
                Shared[Index] = Made;
                Changed = true;
            }
            if (Changed)
                One.sharedMaterials = Shared;
        }
    }

    /**
     * @brief Dress a host-created primitive in host material.
     * @param Object The primitive; every renderer slot gets a
     *        host material clone, replacing the shared default
     *        material whose shader a build strips.
     */
    public static void DressPrimitive(GameObject Object)
    {
        if (Object == null)
            return;
        foreach (Renderer One in Object.GetComponentsInChildren<Renderer>(true))
        {
            Material[] Shared = One.sharedMaterials;
            if (Shared.Length == 0)
                Shared = new Material[1];
            for (int Index = 0; Index < Shared.Length; Index++)
            {
                Material Made = CreateHostMaterial();
                if (Made != null)
                    Shared[Index] = Made;
            }
            One.sharedMaterials = Shared;
        }
    }

    /** @brief Carry a main color across a material replacement. */
    static void CopyMainColor(Material From, Material To)
    {
        foreach (string Property in new string[] { "_BaseColor", "_Color" })
            if (From.HasProperty(Property) && To.HasProperty(Property))
                To.SetColor(Property, From.GetColor(Property));
    }

    /** @brief Which parts of a pose one move carries; parts move independently. */
    [Flags]
    enum MovePart
    {
        None = 0,
        Position = 1,
        Rotation = 2,
        Scale = 4,
        All = Position | Rotation | Scale
    }

    /** @brief One running smooth move, host-clock timed. */
    sealed class Move
    {
        public string _ObjectName;
        public GameObject _Object;
        public MovePart _Parts;
        public Vector3 _StartPosition;
        public Vector3 _TargetPosition;
        public Quaternion _StartRotation;
        public Quaternion _TargetRotation;
        public Vector3 _StartScale;
        public Vector3 _TargetScale;
        public double _Seconds;
        public double _Elapsed;
        public string _Ease;
        public LibraryCall _PendingCall;
    }

    /** @brief One Bind Read (or the Read half of Both) this host pushes. */
    sealed class ReadBinding
    {
        public string _ObjectName;
        public string _VarRef;
        public double _Every;
        public bool _IsTransform;
        public double _LastPushTime;
        public double[] _LastComponents;
        public bool _TrailingPending;
    }

    /**
     * @brief One loaded resource: an object, a file, media, a material, a bundle.
     * @note Media records: Tone and Audio hold _Clip (a Tone clip is
     *       generated here and destroyed on Unload; a bundle Audio
     *       clip belongs to its bundle and is never destroyed
     *       directly), Video holds _VideoClip for a bundle asset or
     *       _VideoUrl for a StreamingAssets file, plus the load-time
     *       _VideoProbe player that prepares it so _Duration becomes
     *       known, and Haptic holds its pattern in _Duration and
     *       _Amplitude.  _Duration 0 on a Video record means the
     *       length is not known yet; every other media kind knows
     *       its one-pass length at load.
     */
    sealed class LoadedResource
    {
        public string _Name;
        public string _Path;
        public string _Kind;
        public GameObject _Object;
        public long _ByteCount;
        public AudioClip _Clip;
        public VideoClip _VideoClip;
        public string _VideoUrl;
        public VideoPlayer _VideoProbe;
        public GameObject _VideoProbeObject;
        public double _Amplitude;
        public Material _Material;
        public double _Duration;
        // Section 17.7 slice 7a, bundle records only: the containers
        // this record holds a host count on, the asset loaded from
        // them, and the asset path as the DLL dispatched it.
        public string[] _ContainerPaths;
        public UnityEngine.Object _Asset;
        public string _AssetPath;
    }

    /** @brief Which kind of Look fade is running. */
    enum FadeKind { Scalar, Color, Opacity }

    /** @brief One material slot of one object, flattened in order. */
    sealed class LookSlot
    {
        public Renderer _Renderer;
        public int _MaterialIndex;
        public Material _Original;
        public Material _Instance;
        public string _MaterialName;
    }

    /** @brief What Look captured of one object at its first Look call. */
    sealed class LookState
    {
        public string _ObjectName;
        public GameObject _Object;
        public readonly List<LookSlot> _Slots = new List<LookSlot>();
    }

    /** @brief One running Look fade, host-clock timed. */
    sealed class LookFade
    {
        public string _ObjectName;
        public string _Name;
        public int _Slot;
        public FadeKind _Kind;
        public string _Property;
        public double _StartScalar;
        public double _TargetScalar;
        public Color _StartColor;
        public Color _TargetColor;
        public float[] _StartAlphas;
        public double _TargetAlpha;
        public double _Seconds;
        public double _Elapsed;
        public LibraryCall _PendingCall;
    }

    /** @brief One Media playback, playing, paused or queued. */
    sealed class Playback
    {
        public string _Media;
        public string _Kind;
        public GameObject _SourceObject;
        public AudioSource _Source;
        public VideoPlayer _Video;
        public double _Amplitude;
        public bool _HapticNoDeviceLogged;
        public string _SourceName;
        public bool _Background;
        public bool _Loop;
        public bool _Playing;
        public bool _Paused;
        public bool _Queued;
        public double _Elapsed;
        public double _Duration;
        public double _Volume;
        public readonly List<LibraryCall> _Waiters = new List<LibraryCall>();
        public double _FadeStartVolume;
        public double _FadeTargetVolume;
        public double _FadeSeconds;
        public double _FadeElapsed;
        public LibraryCall _FadePendingCall;
    }

    /** @brief Which part of one press a hand is in. */
    enum PressPhase { None, Out, Back, Linger }

    /** @brief One hand's press, timed on the host clock. */
    sealed class PressSlot
    {
        public string _Hand;
        public string _Target = "";
        public Vector3 _Point;
        public PressPhase _Phase = PressPhase.None;
        public double _Elapsed;
        public bool _Private;
        public bool _Mirrored;
        public LibraryCall _PendingCall;
    }

    /**
     * @brief One registered character and everything Flow set on it.
     * @note The state machine Flow.Character drives: locomotion
     *       (gait, direction, angle, effective speed, a MoveTo
     *       target), stance and the seat it was placed on, item,
     *       the running Play action, handedness, the jump, both
     *       hands' presses, the press style and private targets,
     *       the animation packs added to this character, and the
     *       one Bind, Read or Write, with the last Write state
     *       seen so an unchanged variable is not re-applied.
     *       PressHand/PressAt/PressCount are the latest press;
     *       the Public three are the latest press a Bind Read may
     *       share, private presses never touching them.
     */
    sealed class CharacterState
    {
        public string _Name;
        public GameObject _Object;
        public Animator _Animator;
        public CharacterController _Controller;
        public string _Gait = "Idle";
        public string _Direction = "Forward";
        public double _Angle;
        public double _Speed;
        public double _RequestedSpeed;
        public string _Stance = "Stand";
        public string _SeatTarget = "";
        // SitOn/StandUp (Doug, 2026-12-22): the seating phase
        // ("", Going, Turning, Seated, Standing), the seat point
        // the character parents to, its local offset there, the
        // world seat point when SitOn named no Target, where it
        // sat down from (seat-local, so a moved chair steps it
        // off beside itself), and what to restore on standing.
        public string _SeatPhase = "";
        public Transform _SeatPoint;
        public bool _SeatHasTarget;
        public Vector3 _SeatOffset;
        public Vector3 _SeatRotation;
        public Vector3 _SeatWorldPosition;
        public Vector3 _SeatReturnLocal;
        public Vector3 _SeatStepOffPosition;
        public Transform _SeatOriginalParent;
        public Vector3 _SeatOriginalLocalScale = Vector3.one;
        public Vector3 _SeatOriginalWorldScale = Vector3.one;
        public bool _SeatControllerWasEnabled;
        public double _SeatBlockedSeconds;
        public double _SeatLastDistance = -1.0;
        // The seating walk's obstacle detour (Doug,
        // 2026-12-22: Captain walked straight at his chair,
        // something between spawn and the approach spot
        // stopped the capsule 1.83 metres short, and the
        // walk gave up after two seconds with no steering
        // at all).  Where the walk started and what it is
        // walking to, for the logs; the detour side (0
        // direct, +1 the character's right of its heading,
        // -1 its left) and the last side tried, so a second
        // block on the same obstacle retries the side that
        // was working; seconds on this side, seconds wedged
        // on it (barely moving at all), and the stall
        // budget: seconds since the walk last got closer
        // to its spot than it had ever been, which is the
        // only clock that ends the walk in error.
        public Vector3 _SeatWalkStart;
        public string _SeatWalkTarget = "";
        public bool _SeatWalkSeatKnown;
        public int _SeatDetourSide;
        public int _SeatLastDetourSide;
        public double _SeatDetourSeconds;
        public double _SeatDetourWedgedSeconds;
        public double _SeatDetourProgressSeconds;
        public double _SeatStallSeconds;
        public double _SeatBestDistance = -1.0;
        // The Turning phase's own yaw: an application that
        // rewrites its avatar's rotation every frame (the
        // local player's look yaw) must not trap the turn
        // forever, so the turn advances from this, not from
        // reading the transform back.
        public double _SeatTurnYaw;
        public bool _SeatTurnYawKnown;
        // The visible seated pose (Doug, 2026-12-22: Captain
        // walked to the SitPoint, turned correctly, and stayed
        // standing -- the pin and the stance ran, the pose
        // never showed; and again in the next run, where the
        // Animator declared the Seated Bool and was fed it
        // every frame, yet he still stood at the chair: a
        // declared Bool with no usable transition changes no
        // clip).  What Flow itself put on the body while
        // seated, so standing restores exactly what was there
        // before: the body transform dropped -- the Animator's
        // ancestor directly under the character root, the
        // body the application's manual sit drops, not the
        // Animator's own transform nested inside it -- and
        // its original local position, the drop amount, the
        // Animator state cross-faded to only when the
        // controller declares no Seated Bool (a seated clip
        // carries its own hip offset, so cross-fading one on
        // top of the manual drop seated Captain inside the
        // chair, Doug's screenshot 2026-12-22), and the
        // humanoid leg bones bent on the manual-pose path --
        // with their rest rotations, captured
        // before bending.  _SeatPoseBegun says the pose was
        // put on the Animator now held (_SeatPoseAnimator); a
        // body spawned after registration, or swapped under a
        // sitter, begins it again on the new body.  The
        // readback fields hold the one diagnostic sentence
        // logged about a second after seating, naming the
        // Animator's current state hash and the Seated Bool
        // read back, so a run proves what the controller
        // actually did with what Flow fed it.
        public bool _SeatPoseBegun;
        public bool _SeatPoseNoBodyLogged;
        public Animator _SeatPoseAnimator;
        public bool _SeatPoseReadbackPending;
        public float _SeatPoseReadbackAt;
        public Transform _SeatBodyTransform;
        public Vector3 _SeatBodyOriginalLocalPosition;
        public float _SeatBodyDrop;
        public bool _SeatBodyDropped;
        public string _SeatPoseState = "";
        public string _SeatPoseStateName = "";
        public Transform _SeatLeftUpperLeg;
        public Transform _SeatLeftLowerLeg;
        public Transform _SeatRightUpperLeg;
        public Transform _SeatRightLowerLeg;
        public Quaternion _SeatLeftUpperLegRest;
        public Quaternion _SeatLeftLowerLegRest;
        public Quaternion _SeatRightUpperLegRest;
        public Quaternion _SeatRightLowerLegRest;
        public bool _SeatLegsBent;
        // The seated arm pose (Doug, 2026-12-22: seated on
        // the cushion at last, Captain's arms stayed high and
        // reaching forward, manual sit and Flow sit alike --
        // the Sit clip's own arm shape).  Flow lowers the
        // arms late in the frame, after the Animator has
        // posed them: upper arms aimed down and a little
        // forward and out, forearms aimed forward, so the
        // hands rest near the armrests or thighs instead of
        // reaching at the consoles.  Aiming is in world
        // space from the bones' actual positions, so no
        // bone-local axis convention is assumed.  Rest
        // rotations are captured before lowering and put
        // back exactly on standing, cancelling, a Move order
        // and unregister, through RestoreSeatedPose.  The
        // wrists are oriented too (Doug, 2026-12-22: arms
        // lowered, the hands stayed twisted, fingers curled
        // down off the armrests): lowering aimed the upper
        // arms and forearms only, so each hand kept the
        // clip's wrist twist relative to its forearm.  After
        // the forearms are aimed, each hand is turned in
        // world space palms down, fingers forward along the
        // forearm, from the finger bones' actual positions
        // -- middle, index, little and thumb proximal where
        // the rig has them, the hand's own children or the
        // forearm direction where it does not -- so no
        // bone-local axis convention is assumed there
        // either.  Hand rest rotations are captured and
        // restored with the arms'.
        public Transform _SeatLeftUpperArm;
        public Transform _SeatLeftLowerArm;
        public Transform _SeatLeftHand;
        public Transform _SeatLeftMiddle;
        public Transform _SeatLeftIndex;
        public Transform _SeatLeftLittle;
        public Transform _SeatLeftThumb;
        public Transform _SeatRightUpperArm;
        public Transform _SeatRightLowerArm;
        public Transform _SeatRightHand;
        public Transform _SeatRightMiddle;
        public Transform _SeatRightIndex;
        public Transform _SeatRightLittle;
        public Transform _SeatRightThumb;
        public Quaternion _SeatLeftUpperArmRest;
        public Quaternion _SeatLeftLowerArmRest;
        public Quaternion _SeatLeftHandRest;
        public Quaternion _SeatRightUpperArmRest;
        public Quaternion _SeatRightLowerArmRest;
        public Quaternion _SeatRightHandRest;
        public bool _SeatFingerBonesFound;
        public bool _SeatArmsLowered;
        public float _SeatArmsLoweredAt;
        // The application seated this character itself (Doug,
        // 2026-12-22: automated Flow sit arms lowered and
        // wrists flat, manual E sit arms high and hands
        // drooping, because only Flow seating ran the arm
        // pose).  While the application's own Seated Bool
        // reads true late in the frame and Flow did not seat
        // the character, the same arm lowering and wrist
        // orientation are applied and nothing else -- the
        // application owns the seat, the body drop and the
        // legs.  The Animator it was begun on is held so a
        // swapped body begins again, and the pose comes off
        // when the Bool reads false again.
        public bool _ManualSeatPose;
        public Animator _ManualSeatPoseAnimator;
        public LibraryCall _PendingSeat;
        public string _Item = "None";
        public string _Action = "";
        public uint _ActionCount;
        public double _ActionElapsed;
        public double _ActionDuration;
        public LibraryCall _PendingPlay;
        public AudioSource _SpeechSource;
        public string _SpeechMedia = "";
        public double _SpeechElapsed;
        public double _SpeechDuration;
        public LibraryCall _PendingSpeak;
        public Component _ExpressionPlayer;
        public string _JawExpressionId;
        public double _SpeechLevel;
        public string _Handedness = "Right";
        public bool _InAir;
        public double _VerticalVelocity;
        public double _GroundY;
        public bool _JumpInPlace;
        public double _JumpRise;
        public LibraryCall _PendingJump;
        public bool _Moving;
        public bool _MoveTo;
        public bool _InPlace;
        public Vector3 _TargetPosition;
        public double _Near;
        public LibraryCall _PendingMoveTo;
        public double _BlockedSeconds;
        public double _LastMoveToDistance = -1.0;
        public bool _TurnToTravel;
        public double _LastYaw;
        public bool _HasLastYaw;
        public bool _ActionMirrored;
        public readonly PressSlot _PressLeft = new PressSlot();
        public readonly PressSlot _PressRight = new PressSlot();
        public string _PressHand = "";
        public string _PressTarget = "";
        public Vector3 _PressAt;
        public uint _PressCount;
        public string _PublicPressHand = "";
        public Vector3 _PublicPressAt;
        public uint _PublicPressCount;
        public double _PressReach;
        public double _PressOut = 0.1;
        public double _PressBack = 0.2;
        public double _PressLinger = 0.5;
        public readonly HashSet<string> _PrivateTargets =
            new HashSet<string>();
        public bool _AutoPress;
        public readonly List<string> _Packs = new List<string>();
        public RuntimeAnimatorController _OriginalController;
        public bool _HasOriginalController;
        public string _BindVarRef = "";
        public string _BindDirection = "";
        public bool _BindDirty;
        public string _WriteSeen = "";
        public uint _WriteActionCount;
        public uint _WritePressCount;
        public bool _WriteBoundSeen;
        public Dictionary<string, AnimatorControllerParameterType>
            _AnimatorParams;
        public RuntimeAnimatorController _AnimatorParamsFor;
        public CharacterState()
        {
            _PressLeft._Hand = "Left";
            _PressRight._Hand = "Right";
        }
    }

    /**
     * @brief One Flow.UI.Ask, queued or showing.
     * @note _Elapsed counts only while the Ask is shown, so a
     *       queued Ask and an Ask waiting for a panel do not
     *       time out unseen.  _Root is the runtime-built message
     *       panel, a child of the panel Canvas; it is destroyed
     *       on answer, timeout, panel loss and Detach, and the
     *       Canvas itself is the application's, never destroyed
     *       here.
     */
    sealed class UIAskState
    {
        public string _Id = "";
        public string _Message = "";
        public readonly List<string> _Buttons = new List<string>();
        public double _Seconds;
        public double _Elapsed;
        public string _PanelName = "";
        public GameObject _Root;
        public float _CanvasWidth;
        public float _CanvasHeight;
        public bool _CursorSaved;
        public CursorLockMode _CursorLockBefore;
        public bool _CursorVisibleBefore;
    }

    RiverFlowFdl _Flow;
    readonly Dictionary<string, GameObject> _Objects =
        new Dictionary<string, GameObject>();
    // Every object this host has handed an ObjectRef for, by
    // entity id: the marker an ObjectRef Param arrives as
    // resolves here first, and a known object stays findable even
    // out of the loaded scenes' roots (DontDestroyOnLoad).
    // Destroyed entries prune themselves on the next look.
    readonly Dictionary<EntityId, GameObject> _KnownObjects =
        new Dictionary<EntityId, GameObject>();
    readonly List<Move> _Moves = new List<Move>();
    readonly List<ReadBinding> _ReadBindings = new List<ReadBinding>();
    readonly Dictionary<string, LoadedResource> _Loaded =
        new Dictionary<string, LoadedResource>();
    // Section 17.7 slice 7a: open AssetBundles by cache path, with
    // this host's count of loaded records holding each one.  The
    // DLL counts Loadables; this counts bundle files, because
    // AssetBundle.LoadFromFile on an already-open path errors.
    readonly Dictionary<string, AssetBundle> _Bundles =
        new Dictionary<string, AssetBundle>();
    readonly Dictionary<string, int> _BundleCounts =
        new Dictionary<string, int>();
    readonly List<string> _InteractionOrder = new List<string>();
    readonly Dictionary<string, int> _Contacts =
        new Dictionary<string, int>();
    readonly HashSet<string> _BoundsPairs = new HashSet<string>();
    readonly Dictionary<string, LookState> _Look =
        new Dictionary<string, LookState>();
    readonly List<LookFade> _Fades = new List<LookFade>();
    readonly Dictionary<string, Playback> _Playbacks =
        new Dictionary<string, Playback>();
    readonly List<Playback> _ForegroundQueue = new List<Playback>();
    Playback _ForegroundCurrent;
    readonly Dictionary<string, CharacterState> _Characters =
        new Dictionary<string, CharacterState>();
    readonly List<string> _CharacterOrder = new List<string>();
    readonly List<string> _GlobalPacks = new List<string>();
    string _AutoPressCharacter = "";
    // Flow.Input: the application's input actions by the name
    // Flow uses, and the enabled state Flow last asked for each
    // name, so an action registered after Flow disabled it is
    // disabled on registration, not left live by timing.
#if ENABLE_INPUT_SYSTEM
    readonly Dictionary<string, UnityEngine.InputSystem.InputAction>
        _InputActions =
            new Dictionary<string,
                UnityEngine.InputSystem.InputAction>();
    readonly Dictionary<string, bool> _InputActionEnabled =
        new Dictionary<string, bool>();
#endif
    // Flow.UI: the application's panels by name, in
    // registration order -- the first live one is the default
    // Ask panel -- and the Ask queue, one showing at a time.
    readonly Dictionary<string, Canvas> _UIPanels =
        new Dictionary<string, Canvas>();
    readonly List<string> _UIPanelOrder = new List<string>();
    readonly List<UIAskState> _UIAskQueue = new List<UIAskState>();

    /** @brief Panels whose XR interactor path has logged. */
    readonly HashSet<string> _UIInteractableLogged =
        new HashSet<string>();

    /** @brief True once the missing-toolkit warning logged. */
    bool _UIXrToolkitWarned;

    /** @brief Cached XR raycaster type, found by reflection. */
    static Type _TrackedDeviceRaycasterType;

    /** @brief Cached XR input module type, by reflection. */
    static Type _XrUiInputModuleType;

    /** @brief True once the XR types have been looked up. */
    static bool _XrUiTypesSearched;
    UIAskState _UICurrentAsk;
    GameObject _MediaRoot;
    Vector3 _MouseClickPoint;
    bool _HasMouseClickPoint;
    string _MouseDownObject;
    double _Time;

    /**
     * @brief Whether Update watches the mouse for Clicked (Layer 4b).
     * @note False until the application turns it on: a production
     *       host decides when clicks are Flow's business, and the
     *       test turns it on only for its manual click window after
     *       the counted checks.  A click is press and release of the
     *       left button on the same Interaction-registered object, found by
     *       a Camera.main raycast, reported with Source "Mouse".
     */
    /**
     * @brief This host's own Walk speed, metres per second.
     * @note What Move and MoveTo use for Gait Walk with Speed 0,
     *       the draft's "the application's own speed"; a Speed
     *       Flow gives is used as given.  Run and Sprint below
     *       are the same for their gaits, a pack gait walks at
     *       the Walk speed, and a default speed is slowed by
     *       stance: Crouch half, Prone three tenths, Swim seven
     *       tenths, Sit not at all -- sitting ends locomotion.
     */
    public float CharacterWalkSpeed { get; set; }

    /** @brief This host's own Run speed; see CharacterWalkSpeed. */
    public float CharacterRunSpeed { get; set; }

    /** @brief This host's own Sprint speed; see CharacterWalkSpeed. */
    public float CharacterSprintSpeed { get; set; }

    /**
     * @brief This host's own jump height, metres.
     * @note What Jump uses with Height 0.  The rise is ballistic
     *       under CharacterGravity: takeoff speed is the square
     *       root of twice gravity times height, so the character
     *       really reaches the height asked for.
     */
    public float CharacterJumpHeight { get; set; }

    /** @brief Gravity a jump falls under, metres per second squared. */
    public float CharacterGravity { get; set; }

    /**
     * @brief This host's own press reach, metres.
     * @note What Press and SetPressStyle use with Reach 0: how
     *       far the pressing hand may be from the target point
     *       and still press.  Farther is not pressed and not an
     *       error, as the draft says.
     */
    public float CharacterPressReach { get; set; }

    public bool EnableMouseClicks { get; set; }

    /**
     * @brief Log every mouse press/release pick, hit or miss.
     * @note Diagnostic for a click that does not land: each edge
     *       logs the screen point, the closest hit, and the
     *       registered object picked (or none), so a click eaten
     *       by an unregistered occluder, or aimed at the wrong
     *       cube, is visible in the Console instead of silent.
     */
    public bool ClickDiagnostics { get; set; }

    /**
     * @brief Offload downloads to dtspcd when one is present (7c).
     * @note False until the application turns it on, so existing
     *       scenes download exactly as slice 7b did.  Turning it on
     *       and calling ConfigureDtspcdOffload (Attach does, when
     *       this is already true) starts discovery on a background
     *       thread in the DLL: no frame blocks on dtspcd, a daemon
     *       killed mid-download falls back to Flow downloading the
     *       container itself, and a handed-over container is
     *       re-verified before Downloaded fires.  The daemon must
     *       download into the very cache the application named with
     *       SetDownloadCache; DtspcdStatus says in words when it
     *       does not, and when no daemon answered at all.
     */
    public bool DtspcdOffloadEnabled { get; set; }

    /** @brief A daemon command port named outright, or 0 to discover. */
    public int DtspcdCommandPort { get; set; }

    /** @brief The UDP discovery port, or 0 for the standard 6112. */
    public int DtspcdDiscoveryPort { get; set; }

    /**
     * @brief How long a download waits for first discovery (7c).
     * @note Milliseconds a job queued while discovery is still
     *       looking is held before downloading direct; 0 never
     *       holds.  The standing choice is 1000.
     */
    public int DtspcdGraceMs { get; set; }

    /** @brief A daemon host named outright, or "" to discover. */
    public string DtspcdHost { get; set; }

    /**
     * @brief A one-time pairing code the daemon shows (7c).
     * @note Used only when no token is held.  After pairing,
     *       DtspcdStatus.IssuedToken holds the token to store in
     *       the app's own protected storage for later runs; clear
     *       this once it is stored, the code is single-use.
     */
    public string DtspcdPairingCode { get; set; }

    /** @brief The session file to read as a hint, or "" for default. */
    public string DtspcdSessionFile { get; set; }

    /** @brief A stored token, or "" to take the session file's. */
    public string DtspcdToken { get; set; }

    /**
     * @brief The LAN daemon's certificate fingerprint (7e), or "".
     * @note The 64 hex digits the daemon operator showed beside
     *       the pairing code; colons and capitals are accepted.
     *       A daemon on another machine is used only over TLS
     *       matching this fingerprint, checked before the pairing
     *       code or token proof is sent, and its containers
     *       transfer over that TLS into Flow's own cache.  ""
     *       means loopback only: a LAN daemon is then refused and
     *       Flow downloads directly, with DtspcdStatus saying so.
     *       Store it with the issued token (see IDtspcdPairingStore)
     *       and set both before ConfigureDtspcdOffload.
     */
    public string DtspcdFingerprint { get; set; }

    /**
     * @brief Where a LAN pairing is kept between runs (7e), or null.
     * @note The application sets this once; the host reads it in
     *       LoadDtspcdPairing and writes it in SaveDtspcdPairing.
     *       The token inside is a credential for 90 days, so the
     *       store belongs in the application's protected storage
     *       (DPAPI on Windows, Keystore on Android); the seam is
     *       here so that choice stays the application's.
     */
    public IDtspcdPairingStore DtspcdPairingStore { get; set; }

    /**
     * @brief Why the last registry or Attach call refused, in words.
     * @note "" when nothing has refused.  Registry refusals answer
     *       false and say why here instead of throwing: registering a
     *       scene object is application setup, not a Flow Call, so no
     *       Error Event belongs to it.
     */
    public string LastError { get; private set; }

    /** @brief The Flow this host is attached to, or null. */
    public RiverFlowFdl Flow { get { return _Flow; } }

    /** @brief A host with an empty registry, attached to nothing yet. */
    public RiverFlowUnityHost()
    {
        LastError = "";
        CharacterWalkSpeed = 1.4f;
        CharacterRunSpeed = 3.5f;
        CharacterSprintSpeed = 6.0f;
        CharacterJumpHeight = 0.6f;
        CharacterGravity = 9.81f;
        CharacterPressReach = 0.9f;
        DtspcdGraceMs = 1000;
        DtspcdHost = "";
        DtspcdPairingCode = "";
        DtspcdSessionFile = "";
        DtspcdToken = "";
        DtspcdFingerprint = "";
    }

    /**
     * @brief Load a stored LAN pairing into the Dtspcd fields (7e).
     * @return True when a pairing was stored and loaded (host,
     *         port, fingerprint, token set; pairing code cleared);
     *         false when no store is set or nothing is stored.
     *         Call before Attach, or call ConfigureDtspcdOffload
     *         after it.  Nothing connects here.
     */
    public bool LoadDtspcdPairing()
    {
        if (DtspcdPairingStore == null)
            return false;
        DtspcdPairing Held;
        if (!DtspcdPairingStore.TryLoad(out Held) || Held == null
                || string.IsNullOrEmpty(Held.Host)
                || string.IsNullOrEmpty(Held.Token)
                || RiverFlowFdl.NormalizeDtspcdFingerprint(Held.Fingerprint)
                    .Length == 0)
            return false;
        DtspcdHost = Held.Host;
        DtspcdCommandPort = Held.CommandPort;
        DtspcdFingerprint =
            RiverFlowFdl.NormalizeDtspcdFingerprint(Held.Fingerprint);
        DtspcdToken = Held.Token;
        DtspcdPairingCode = "";
        return true;
    }

    /**
     * @brief Store the pairing that just succeeded (7e).
     * @note Call when DtspcdStatus.IssuedToken first appears after
     *       pairing: this saves host, port, fingerprint, and that
     *       token through DtspcdPairingStore, adopts the token as
     *       DtspcdToken, and clears the single-use pairing code.
     *       The token is never logged here.
     * @param IssuedToken DtspcdStatus.IssuedToken, non-empty.
     * @return True stored (or adopted, with no store set, so the
     *         running session keeps working); false when the
     *         token is empty or the store refused.
     */
    public bool SaveDtspcdPairing(string IssuedToken)
    {
        if (string.IsNullOrEmpty(IssuedToken))
            return false;
        DtspcdPairing Held = new DtspcdPairing();
        Held.Host = DtspcdHost;
        Held.CommandPort = DtspcdCommandPort;
        Held.Fingerprint =
            RiverFlowFdl.NormalizeDtspcdFingerprint(DtspcdFingerprint);
        Held.Token = IssuedToken;
        bool Stored = DtspcdPairingStore == null
            || DtspcdPairingStore.Save(Held);
        if (Stored)
        {
            DtspcdToken = IssuedToken;
            DtspcdPairingCode = "";
        }
        return Stored;
    }

    /**
     * @brief Forget a stored LAN pairing (7e).
     * @note Clears the store and the host/token/code/fingerprint
     *       fields; call ConfigureDtspcdOffload after it to fall
     *       back to loopback discovery.  This does not revoke the
     *       token on the daemon; that is the operator's
     *       `dtspcd revoke` on the daemon machine.
     */
    public void ForgetDtspcdPairing()
    {
        if (DtspcdPairingStore != null)
            DtspcdPairingStore.Clear();
        DtspcdHost = "";
        DtspcdCommandPort = 0;
        DtspcdFingerprint = "";
        DtspcdToken = "";
        DtspcdPairingCode = "";
    }

    /**
     * @brief Apply the Dtspcd fields above to the attached Flow (7c).
     * @return True applied; false refused, with LastError saying
     *         why (no Flow attached, a port or grace out of range).
     *         Attach calls this when DtspcdOffloadEnabled is already
     *         true; call it again after changing any Dtspcd field,
     *         including turning offload off.  It returns at once:
     *         discovery proceeds in the DLL's background thread.
     */
    public bool ConfigureDtspcdOffload()
    {
        if (_Flow == null)
        {
            LastError = "ConfigureDtspcdOffload has no Flow instance attached.";
            return false;
        }
        if (!_Flow.SetDtspcdOffload(DtspcdOffloadEnabled, DtspcdSessionFile,
                DtspcdHost, DtspcdCommandPort, DtspcdToken, DtspcdPairingCode,
                DtspcdFingerprint, DtspcdDiscoveryPort, DtspcdGraceMs))
        {
            LastError = "dtspcd offload was refused: " + _Flow.LastErrorText();
            return false;
        }
        LastError = "";
        return true;
    }

    /**
     * @brief Where dtspcd offload stands, for a status line (7c).
     * @note Detail is the standing explanation in words; the counts
     *       say which path served each download.  Unattached, the
     *       snapshot is Disabled with the reason in Detail.
     */
    public FlowDtspcdStatus DtspcdStatus
    {
        get
        {
            if (_Flow == null)
            {
                FlowDtspcdStatus Made = new FlowDtspcdStatus();
                Made.State = FlowDtspcdState.Disabled;
                Made.Detail = "no Flow instance attached; downloading directly";
                Made.DaemonRunning = -1;
                return Made;
            }
            return _Flow.DtspcdStatus;
        }
    }

    /**
     * @brief Serve all seven libraries for one Flow instance.
     * @param Flow The instance; handlers are registered on it at once,
     *        before or after its files load, as the shim allows.
     * @return True attached.  False refused, with LastError saying why
     *         (the DLL would not take a handler), and nothing left
     *         half-registered.  Attaching to a second Flow detaches
     *         from the first; attaching to the same Flow again is a
     *         no-op that answers true.
     * @note The host also subscribes to the shim's LibraryHandlerError
     *       and writes handler faults to the Unity Console: the shim
     *       is engine-free and cannot log, this file can.
     */
    public bool Attach(RiverFlowFdl Flow)
    {
        if (Flow == null)
        {
            LastError = "Attach was given no Flow instance.";
            return false;
        }
        if (_Flow == Flow)
            return true;
        Detach();
        if (!Flow.RegisterLibraryHandler("Flow.Place", OnPlaceCall)
            || !Flow.RegisterLibraryHandler("Flow.Resources", OnResourcesCall)
            || !Flow.RegisterLibraryHandler("Flow.Interaction", OnInteractionCall)
            || !Flow.RegisterLibraryHandler("Flow.Look", OnLookCall)
            || !Flow.RegisterLibraryHandler("Flow.Media", OnMediaCall)
            || !Flow.RegisterLibraryHandler("Flow.Character", OnCharacterCall)
            || !Flow.RegisterLibraryHandler("Flow.Input", OnInputCall))
        {
            LastError = "The DLL refused a library handler: " + Flow.LastErrorText();
            Flow.RegisterLibraryHandler("Flow.Place", null);
            Flow.RegisterLibraryHandler("Flow.Resources", null);
            Flow.RegisterLibraryHandler("Flow.Interaction", null);
            Flow.RegisterLibraryHandler("Flow.Look", null);
            Flow.RegisterLibraryHandler("Flow.Media", null);
            Flow.RegisterLibraryHandler("Flow.Character", null);
            Flow.RegisterLibraryHandler("Flow.Input", null);
            return false;
        }
        _Flow = Flow;
        _Flow.LibraryHandlerError += OnLibraryHandlerError;
        // Flow.UI registers on its own and a refusal is not
        // fatal, unlike the libraries above: a DLL from before
        // the UI library refuses the handler by name, and that
        // must not take Place, Character and Input down with
        // it when a host and a DLL are updated in either order.
        // The warning says plainly that Ask is unavailable
        // until the DLL carries Flow.UI; every other library
        // stands either way.
        if (!Flow.RegisterLibraryHandler("Flow.UI", OnUICall)
                && !_UIHandlerWarned)
        {
            _UIHandlerWarned = true;
            Debug.LogWarning("[RiverFlow] Flow.UI.Ask is not "
                + "available: the DLL refused the Flow.UI "
                + "handler (" + Flow.LastErrorText() + "). "
                + "Every other Flow library is attached; update "
                + "the DLL to one that carries Flow.UI and Ask "
                + "will show on the registered panel.");
        }
        LastError = "";
        if (DtspcdOffloadEnabled)
            ConfigureDtspcdOffload();
        return true;
    }

    /**
     * @brief Stop serving Flow; the registry and loaded objects stay.
     * @note Running moves and fades stop without Moved or Faded,
     *       playback stops without Finished, and every pending Wait
     *       call completes Ok, so no Task is left waiting on a host
     *       that has gone; Read bindings and Interaction
     *       registrations are dropped.  Registered and
     *       loaded GameObjects are the scene's, not the host's to
     *       destroy, so they stand.  Bundle records and their open
     *       AssetBundles stand with them, for the same reason: a
     *       re-Attach finds them loaded, and Unload -- not Detach --
     *       is what destroys a bundle instance and releases its
     *       containers.  Safe to call unattached, and safe twice.
     */
    public void Detach()
    {
        foreach (Move One in _Moves)
            CompletePending(One);
        _Moves.Clear();
        _ReadBindings.Clear();
        _KnownObjects.Clear();
        foreach (LookFade One in _Fades)
            CompleteFade(One);
        _Fades.Clear();
        StopAllPlayback();
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState One;
            if (_Characters.TryGetValue(Name, out One))
                SettleCharacter(One);
        }
        _AutoPressCharacter = "";
        ClearUIAsks();
        _InteractionOrder.Clear();
        _Contacts.Clear();
        _BoundsPairs.Clear();
        _MouseDownObject = null;
        if (_Flow != null)
        {
            _Flow.LibraryHandlerError -= OnLibraryHandlerError;
            if (!_Flow.IsDisposed)
            {
                _Flow.RegisterLibraryHandler("Flow.Place", null);
                _Flow.RegisterLibraryHandler("Flow.Resources", null);
                _Flow.RegisterLibraryHandler("Flow.Interaction", null);
                _Flow.RegisterLibraryHandler("Flow.Look", null);
                _Flow.RegisterLibraryHandler("Flow.Media", null);
                _Flow.RegisterLibraryHandler("Flow.Character", null);
                _Flow.RegisterLibraryHandler("Flow.Input", null);
                _Flow.RegisterLibraryHandler("Flow.UI", null);
            }
            _Flow = null;
        }
    }

    /** @brief A handler fault, to the Console where Doug reads it. */
    void OnLibraryHandlerError(string CallableName, Exception Caught)
    {
        Debug.LogError("[RiverFlow] Library handler fault in " + CallableName
            + ": " + Caught);
    }

    /**
     * @brief The canonical Global spelling of a bare name, or null.
     * @param Name A name as Flow or the application spelled it.
     * @return "Global." + Name for a bare single-segment name;
     *         null for a dotted name, whose spelling is already
     *         its own (Global.Crate, Ship.Fuel, a path).
     * @note The Global part is also the reserved Global namespace
     *       (Doug, 2026-12-20): a Loadable declared directly in
     *       Global is dispatched, loaded and registered here as
     *       Global.<Name>, while Flow code and the application may
     *       still spell it bare.  Every name lookup in this host
     *       therefore tries the spelling given first -- a Local
     *       Crate hides a Global Crate for the bare name, as in
     *       Flow itself -- and then the canonical Global spelling.
     *       A qualified spelling never falls back to the bare one:
     *       Global.Crate is never the Local Crate.
     */
    static string CanonicalGlobalName(string Name)
    {
        return Name != null && Name.Length > 0 && Name.IndexOf('.') < 0
            && Name.IndexOf('/') < 0 && Name.IndexOf(':') < 0
            ? "Global." + Name : null;
    }

    /** @brief One loaded record by bare or canonical name. */
    bool TryLoadedRecord(string Name, out LoadedResource Record,
        out string Key)
    {
        Key = Name;
        if (Name != null && _Loaded.TryGetValue(Name, out Record))
            return true;
        string Canonical = CanonicalGlobalName(Name);
        if (Canonical != null
            && _Loaded.TryGetValue(Canonical, out Record))
        {
            Key = Canonical;
            return true;
        }
        Record = null;
        return false;
    }

    /** @brief One playback by bare or canonical Media name. */
    bool TryPlayback(string Media, out Playback One)
    {
        if (Media != null && _Playbacks.TryGetValue(Media, out One))
            return true;
        string Canonical = CanonicalGlobalName(Media);
        if (Canonical != null
            && _Playbacks.TryGetValue(Canonical, out One))
            return true;
        One = null;
        return false;
    }

    /** @brief The registry key one object name resolves to, or null. */
    string RegisteredKey(string Name)
    {
        if (Name == null)
            return null;
        if (_Objects.ContainsKey(Name))
            return Name;
        string Canonical = CanonicalGlobalName(Name);
        return Canonical != null && _Objects.ContainsKey(Canonical)
            ? Canonical : null;
    }

    /**
     * @brief Name one scene object for Flow to place.
     * @param Name The exact, case-sensitive name Flow will use.  No
     *        colon: Interaction pair Waits spell two names around one,
     *        so a colon in a name would make those Waits ambiguous.
     * @param Object The object; it keeps whatever transform it has.
     * @return True registered.  False refused, with LastError saying
     *         why: an empty name, a colon in the name, no object, or
     *         the name already registered to a different object --
     *         never guessed, never silently replaced.  Registering
     *         the same object under its own name again answers true:
     *         it is already exactly what was asked.
     */
    public bool RegisterObject(string Name, GameObject Object)
    {
        if (string.IsNullOrEmpty(Name))
        {
            LastError = "An object name must not be empty.";
            return false;
        }
        if (Name.IndexOf(':') >= 0)
        {
            LastError = "Object name \"" + Name + "\" holds a colon, which object names must not.";
            return false;
        }
        if (Object == null)
        {
            LastError = "RegisterObject(\"" + Name + "\") was given no object.";
            return false;
        }
        GameObject Existing;
        if (_Objects.TryGetValue(Name, out Existing) && Existing != null)
        {
            if (Existing == Object)
            {
                LastError = "";
                return true;
            }
            LastError = "Object name \"" + Name + "\" is already registered to a different object.";
            return false;
        }
        if (FindObject(Name) == Object)
        {
            // Already registered under the canonical Global
            // spelling of this bare name (a Global Loadable the
            // host created): the one registration answers both
            // spellings, and a second key would only split its
            // moves, bindings and Events between two names.
            LastError = "";
            return true;
        }
        _Objects[Name] = Object;
        LastError = "";
        return true;
    }

    /**
     * @brief Take one name out of the registry; the object stands.
     * @param Name The registered name.
     * @return True unregistered; false it was not registered, with
     *         LastError saying so.  Its running moves stop without
     *         Moved, pending Wait calls complete Ok, and its Read
     *         bindings are dropped host-side.  A loaded resource of
     *         this name stays loaded: Unload is what destroys it.
     *         Registering the name again later is a new object with
     *         no inherited bindings or moves.
     */
    public bool UnregisterObject(string Name)
    {
        string Key = RegisteredKey(Name);
        if (Key == null || FindObject(Name) == null)
        {
            LastError = "Object \"" + (Name ?? "") + "\" is not registered.";
            return false;
        }
        StopMovesFor(Key);
        DropReadBindingsFor(Key);
        ForgetInteraction(Key);
        StopFadesFor(Key, -1, true);
        _Look.Remove(Key);
        ForgetCharacter(Key);
        _Objects.Remove(Key);
        LastError = "";
        return true;
    }

    /**
     * @brief The object one name is registered to, or null.
     * @param Name The exact name.
     * @return The object, or null when the name is not registered --
     *         including an object Unity has destroyed since it was
     *         registered, which unregisters itself here: its moves
     *         stop without Moved, its bindings and loaded record are
     *         dropped, and a later Call naming it hears NoValue.
     */
    public GameObject FindObject(string Name)
    {
        string Key = RegisteredKey(Name);
        if (Key == null)
            return null;
        GameObject Found = _Objects[Key];
        if (Found == null)
        {
            ForgetDestroyed(Key);
            return null;
        }
        return Found;
    }

    /** @brief Whether one name is registered to a living object. */
    public bool IsRegistered(string Name)
    {
        return FindObject(Name) != null;
    }

    /** @brief Every registered name, alphabetical, for a log line. */
    public string[] RegisteredNames()
    {
        PruneDestroyed();
        List<string> Names = new List<string>(_Objects.Keys);
        Names.Sort(StringComparer.Ordinal);
        return Names.ToArray();
    }

    /**
     * @brief Name one scene object as a character for Flow.Character.
     * @param Name The exact, case-sensitive name Flow will use, under
     *        RegisterObject's rules: no empty name, no colon.
     * @param Object The character's object.  It is registered as an
     *        object too, so Place, Look and Interaction name it the
     *        same way; a name already registered to a different
     *        object refuses, never guessed.  Its Animator is the
     *        first Animator in its children, itself included, and
     *        its CharacterController, when it has one on itself,
     *        is what locomotion moves through; either may be
     *        absent and the character still works, moving its
     *        transform and firing its Events with no animation.
     * @return True registered.  False refused, LastError in words.
     *        Registering the same name and object again answers
     *        true and refreshes the Animator and controller it
     *        found, keeping the character's state; registering
     *        the name to a different object refuses.
     */
    public bool RegisterCharacter(string Name, GameObject Object)
    {
        return RegisterCharacter(Name, Object, null);
    }

    /**
     * @brief Name one Animator as a character for Flow.Character.
     * @param Name The exact name Flow will use, as above.
     * @param Animator The character's Animator; its GameObject is
     *        the character's object, registered as an object too.
     * @return True registered; false refused, LastError in words:
     *        no Animator, or the name already a different object.
     */
    public bool RegisterCharacter(string Name, Animator Animator)
    {
        if (Animator == null)
        {
            LastError = "RegisterCharacter(\"" + (Name ?? "")
                + "\") was given no Animator.";
            return false;
        }
        return RegisterCharacter(Name, Animator.gameObject, Animator);
    }

    /**
     * @brief Name one object and its Animator as a character.
     * @param Name The exact name Flow will use.
     * @param Object The character's object.
     * @param Animator Its Animator, or null to find the first
     *        Animator in the object's children.  An Animator on
     *        a child of the object is the usual shape: the object
     *        is what moves and sits, the child is what animates.
     * @return True registered; false refused, LastError in words.
     */
    public bool RegisterCharacter(string Name, GameObject Object,
        Animator Animator)
    {
        if (string.IsNullOrEmpty(Name))
        {
            LastError = "A character name must not be empty.";
            return false;
        }
        if (Name.IndexOf(':') >= 0)
        {
            LastError = "Character name \"" + Name
                + "\" holds a colon, which character names must not:"
                + " per-character Event Waits spell the name after one.";
            return false;
        }
        if (Object == null)
        {
            LastError = "RegisterCharacter(\"" + Name
                + "\") was given no object.";
            return false;
        }
        CharacterState Existing = FindCharacter(Name);
        if (Existing != null && Existing._Object != Object)
        {
            LastError = "Character name \"" + Name
                + "\" is already registered to a different object.";
            return false;
        }
        if (!RegisterObject(Name, Object))
            return false;
        Animator Found = Animator != null ? Animator
            : Object.GetComponentInChildren<Animator>(true);
        if (Existing != null)
        {
            Existing._Animator = Found;
            Existing._Controller =
                Object.GetComponent<CharacterController>();
            Existing._AnimatorParams = null;
            ApplyAnimator(Existing, null);
            LastError = "";
            return true;
        }
        CharacterState Made = new CharacterState();
        Made._Name = Name;
        Made._Object = Object;
        Made._Animator = Found;
        Made._Controller = Object.GetComponent<CharacterController>();
        Made._GroundY = Object.transform.position.y;
        Made._PressAt = Object.transform.position;
        Made._PublicPressAt = Object.transform.position;
        _Characters[Name] = Made;
        _CharacterOrder.Add(Name);
        foreach (string Pack in _GlobalPacks)
        {
            LoadedResource Record;
            if (_Loaded.TryGetValue(Pack, out Record))
                ApplyPackController(Made, Pack, Record);
        }
        ApplyAnimator(Made, null);
        LastError = "";
        return true;
    }

    /**
     * @brief Take one character out of the registry; the object stands.
     * @param Name The registered character name.
     * @return True unregistered; false it was not a character, with
     *         LastError saying so.  Its locomotion, action, jump
     *         and presses stop without their Events, pending Wait
     *         calls complete Ok, and its Bind is dropped host-side.
     *         The object stays registered as an object -- Place
     *         can still move it -- until UnregisterObject, which
     *         unregisters the character with it.  Registering the
     *         name again later is a fresh character at Stand, None,
     *         Right, Idle, inheriting nothing.
     */
    public bool UnregisterCharacter(string Name)
    {
        if (Name == null || FindCharacter(Name) == null)
        {
            LastError = "Character \"" + (Name ?? "")
                + "\" is not registered.";
            return false;
        }
        ForgetCharacter(Name);
        LastError = "";
        return true;
    }

    /**
     * @brief Name one application AudioClip as playable Flow media.
     * @param Name The exact name Flow will use: the Name of a
     *        Loadable in the Flow file, whose Path may then be
     *        "Registered/<Name>" to say the application supplies
     *        the clip.  When Flow loads that Loadable the host
     *        already holds this record and answers loaded, so
     *        Media.Play and Character.Speak play this clip.
     * @param Clip The clip the application holds, for example one
     *        set in an Inspector field.  It stays the
     *        application's asset: Flow Unload of the Loadable
     *        drops this record and never destroys the clip.
     * @return True registered.  False refused, LastError in words:
     *        empty name, no clip, or the name already loaded as
     *        something else.  Registering the same name and clip
     *        again answers true.
     * @note Generic host behavior, Doug 2026-12-22: a voice clip
     *       an application already holds reaches Flow by name,
     *       with no scene code and no file path invented.  Works
     *       the same on PC and Oculus/Android; the clip ships in
     *       the build as any referenced asset does.
     */
    public bool RegisterAudioClip(string Name, AudioClip Clip)
    {
        if (string.IsNullOrEmpty(Name))
        {
            LastError = "A media name must not be empty.";
            return false;
        }
        if (Clip == null)
        {
            LastError = "RegisterAudioClip(\"" + Name
                + "\") was given no AudioClip.";
            return false;
        }
        LoadedResource Existing;
        if (_Loaded.TryGetValue(Name, out Existing))
        {
            if (Existing._Kind == "Audio" && Existing._Clip == Clip)
            {
                LastError = "";
                return true;
            }
            LastError = "Media name \"" + Name
                + "\" is already loaded as a " + Existing._Kind
                + " record, so this clip cannot take the name.";
            return false;
        }
        LoadedResource Made = new LoadedResource();
        Made._Name = Name;
        Made._Path = "Registered/" + Name;
        Made._Kind = "Audio";
        Made._Clip = Clip;
        Made._Duration = Clip.length;
        _Loaded[Name] = Made;
        LastError = "";
        return true;
    }

    /**
     * @brief Take one registered AudioClip out of Flow media.
     * @param Name The registered media name.
     * @return True removed; false it was not a registered clip,
     *         with LastError saying so.  The clip itself stands.
     */
    public bool UnregisterAudioClip(string Name)
    {
        LoadedResource Existing;
        if (Name == null || !_Loaded.TryGetValue(Name, out Existing)
            || Existing._Kind != "Audio"
            || Existing._Path != "Registered/" + Name)
        {
            LastError = "Media \"" + (Name ?? "")
                + "\" is not a registered AudioClip.";
            return false;
        }
        _Loaded.Remove(Name);
        LastError = "";
        return true;
    }

    /**
     * @brief Name one Canvas as a panel for Flow.UI.Ask.
     * @param Name The exact name the application uses for this
     *        panel, for example CentralDisplay.  No empty name,
     *        no colon.  Flow code does not name a panel in this
     *        build: the first panel registered is the default
     *        Ask panel, and later panels stand registered for
     *        when the default goes away.
     * @param PanelCanvas The Canvas Ask messages are built on,
     *        flat overlay or world-space alike.  The message
     *        panel is built as its child at runtime, so it
     *        follows the canvas -- a rotating display carries
     *        the message with it, with no per-frame code.
     * @return True registered.  False refused, LastError in
     *         words: an empty or colon name, or no Canvas.
     *         Registering the same name and Canvas again
     *         answers true and changes nothing, so a component
     *         may retry until the session is ready.
     *         Registering the same name to a different Canvas
     *         replaces it in its registration place -- the
     *         default stays the default -- and an Ask showing
     *         on the old Canvas is rebuilt on the new one, its
     *         timeout clock kept.
     * @note The panel is made pressable here, with no scene
     *       wiring: a GraphicRaycaster when the Canvas has
     *       none, a camera for a world-space Canvas that has
     *       none assigned, and the XR ray/poke path found by
     *       reflection (EnsureUIPanelInteractable).  An Ask already queued with no panel to
     *       show on shows on this panel at once, which is how
     *       a panel that registers late still gets the
     *       message Flow asked for before it existed.
     */
    public bool RegisterUIPanel(string Name, Canvas PanelCanvas)
    {
        if (string.IsNullOrEmpty(Name))
        {
            LastError = "A UI panel name must not be empty.";
            return false;
        }
        if (Name.IndexOf(':') >= 0)
        {
            LastError = "UI panel name \"" + Name + "\" holds a "
                + "colon, which panel names must not.";
            return false;
        }
        if (PanelCanvas == null)
        {
            LastError = "RegisterUIPanel(\"" + Name + "\") was "
                + "given no Canvas.";
            return false;
        }
        Canvas Existing;
        bool Known = _UIPanels.TryGetValue(Name, out Existing);
        if (Known && Existing == PanelCanvas)
        {
            LastError = "";
            EnsureUIPanelInteractable(Name, PanelCanvas);
            ShowNextUIAsk();
            return true;
        }
        _UIPanels[Name] = PanelCanvas;
        if (!Known)
            _UIPanelOrder.Add(Name);
        EnsureUIPanelInteractable(Name, PanelCanvas);
        LastError = "";
        Debug.Log("[RiverFlow] Flow.UI panel \"" + Name
            + "\" registered on Canvas \"" + PanelCanvas.name
            + "\""
            + (DefaultUIPanelName() == Name
                ? "; it is the default Ask panel." : "."));
        if (_UICurrentAsk != null
                && _UICurrentAsk._PanelName == Name)
            RebuildUIAskPanel(_UICurrentAsk,
                "its panel registered a new Canvas");
        else
            ShowNextUIAsk();
        return true;
    }

    /**
     * @brief Take one named panel out of Flow.UI.
     * @param Name The registered panel name.
     * @return True unregistered; false it was not registered,
     *         with LastError saying so.  The Canvas itself
     *         stands; only the registration goes.
     * @note An Ask showing on this panel is rebuilt on the
     *       next registered panel, its timeout clock kept, or
     *       goes back to the head of the queue when no panel
     *       remains, to show when one registers again.
     */
    public bool UnregisterUIPanel(string Name)
    {
        Canvas Existing;
        if (Name == null
                || !_UIPanels.TryGetValue(Name, out Existing))
        {
            LastError = "UI panel \"" + (Name ?? "") + "\" is "
                + "not registered.";
            return false;
        }
        return UnregisterUIPanel(Name, Existing);
    }

    /**
     * @brief Take one named panel out, only if it is this Canvas.
     * @param Name The registered panel name.
     * @param PanelCanvas The Canvas the caller registered.
     * @return True unregistered; false the name is not
     *         registered, or is registered to a different
     *         Canvas -- a component disabling late must not
     *         unregister the panel that replaced it.
     */
    public bool UnregisterUIPanel(string Name, Canvas PanelCanvas)
    {
        Canvas Existing;
        if (Name == null
                || !_UIPanels.TryGetValue(Name, out Existing)
                || Existing != PanelCanvas)
        {
            LastError = "UI panel \"" + (Name ?? "") + "\" is "
                + "not registered to that Canvas.";
            return false;
        }
        _UIPanels.Remove(Name);
        _UIPanelOrder.Remove(Name);
        LastError = "";
        Debug.Log("[RiverFlow] Flow.UI panel \"" + Name
            + "\" unregistered; its Canvas stands.");
        if (_UICurrentAsk != null
                && _UICurrentAsk._PanelName == Name)
        {
            DestroyUIAskPanel(_UICurrentAsk);
            if (DefaultUIPanelName().Length > 0)
                RebuildUIAskPanel(_UICurrentAsk,
                    "its panel unregistered");
            else
            {
                // No panel left: the Ask was never answered,
                // so it waits at the head of the queue and
                // its timeout starts again when it next shows.
                _UICurrentAsk._PanelName = "";
                _UICurrentAsk._Elapsed = 0.0;
                _UIAskQueue.Insert(0, _UICurrentAsk);
                _UICurrentAsk = null;
                Debug.Log("[RiverFlow] Flow.UI.Ask \""
                    + _UIAskQueue[0]._Message + "\" is waiting: "
                    + "no UI panel is registered yet. It will "
                    + "show when a panel registers.");
            }
        }
        return true;
    }

    /** @brief Whether one name is a registered, living panel. */
    public bool IsUIPanel(string Name)
    {
        Canvas Found;
        return Name != null
            && _UIPanels.TryGetValue(Name, out Found)
            && Found != null;
    }

    /**
     * @brief Every panel name, in registration order.
     * @return The names; the first is the default Ask panel.
     */
    public string[] UIPanelNames()
    {
        List<string> Names = new List<string>();
        foreach (string Name in _UIPanelOrder)
            if (IsUIPanel(Name))
                Names.Add(Name);
        return Names.ToArray();
    }

    /** @brief True while one Ask message is on a panel. */
    public bool IsUIAskShowing
    {
        get { return _UICurrentAsk != null; }
    }

    /** @brief How many Asks wait behind the one showing. */
    public int QueuedUIAskCount
    {
        get { return _UIAskQueue.Count; }
    }

    /** @brief The default panel's name, or "" when none stands. */
    string DefaultUIPanelName()
    {
        foreach (string Name in _UIPanelOrder)
            if (IsUIPanel(Name))
                return Name;
        return "";
    }

    /**
     * @brief Give a Canvas a GraphicRaycaster when it has none.
     * @note Mouse and touch reach Unity UI buttons through a
     *       GraphicRaycaster; a Canvas built for a VR display
     *       may carry only the XR raycaster, and adding this
     *       one beside it changes nothing for the ray or poke
     *       while making the same buttons clickable flat.
     */
    static void EnsureGraphicRaycaster(Canvas PanelCanvas)
    {
        if (PanelCanvas == null)
            return;
        // Exact type: a TrackedDeviceGraphicRaycaster is a
        // GraphicRaycaster subclass, so a plain component
        // check would call it enough and the mouse would
        // have no raycaster of its own.
        foreach (GraphicRaycaster Raycaster in
                PanelCanvas.gameObject
                    .GetComponents<GraphicRaycaster>())
            if (Raycaster.GetType()
                    == typeof(GraphicRaycaster))
            {
                // A raycaster standing disabled raycasts
                // nothing at all, mouse included.
                if (!Raycaster.enabled)
                    Raycaster.enabled = true;
                return;
            }
        PanelCanvas.gameObject.AddComponent<GraphicRaycaster>();
    }

    /**
     * @brief Make one panel Canvas show and take presses.
     * @param Name The registered panel name, for the log.
     * @param PanelCanvas The panel's Canvas.
     * @note The whole no-scene-wiring promise in one call,
     *       made when a panel registers, when an Ask is
     *       built on it, and late every frame while an Ask
     *       shows: a GraphicRaycaster for mouse and touch, a
     *       camera for a world-space Canvas that has none,
     *       and the XR ray/poke path.  Each piece is added
     *       only when missing and an assigned camera is
     *       never overridden, so calling this every frame
     *       costs a few component checks and logs nothing
     *       once the panel stands ready.
     */
    void EnsureUIPanelInteractable(string Name,
        Canvas PanelCanvas)
    {
        if (PanelCanvas == null)
            return;
        EnsureGraphicRaycaster(PanelCanvas);
        EnsureUIPanelCamera(Name, PanelCanvas);
        EnsureXrUiInput(Name, PanelCanvas);
    }

    /**
     * @brief Give a world-space panel Canvas a camera.
     * @param Name The registered panel name, for the log.
     * @param PanelCanvas The panel's Canvas.
     * @note A world-space Canvas with no event camera does
     *       not show and takes no clicks.  Camera.main is
     *       tried first; when no camera carries the
     *       MainCamera tag -- in AdventureHUB a loader
     *       connects the camera after the scene starts and
     *       it is not tagged -- the first enabled Camera in
     *       the scene is used instead.  Called at
     *       registration, at Ask creation, and late every
     *       frame through AdvanceUI and
     *       EnsureUIPanelCameras, so a camera connected
     *       after the panel registered is still picked up
     *       the first frame it exists.  An assigned camera
     *       is never overridden, and a Canvas that is not
     *       world-space is left alone.
     */
    static void EnsureUIPanelCamera(string Name,
        Canvas PanelCanvas)
    {
        if (PanelCanvas == null
                || PanelCanvas.renderMode
                    != RenderMode.WorldSpace
                || PanelCanvas.worldCamera != null)
            return;
        Camera SceneCamera = Camera.main;
        if (SceneCamera != null && !SceneCamera.enabled)
            SceneCamera = null;
        if (SceneCamera == null)
        {
            Camera[] Cameras =
                UnityEngine.Object.FindObjectsByType<Camera>(
                    FindObjectsInactive.Exclude);
            for (int Index = 0; Index < Cameras.Length; Index++)
                if (Cameras[Index] != null
                        && Cameras[Index].enabled)
                {
                    SceneCamera = Cameras[Index];
                    break;
                }
        }
        if (SceneCamera == null)
            return;
        PanelCanvas.worldCamera = SceneCamera;
        Debug.Log("[RiverFlow] Flow.UI panel \"" + Name
            + "\" is world-space with no camera assigned, so "
            + "camera \"" + SceneCamera.name + "\" was "
            + "assigned to it. Its message can now show and "
            + "take clicks.");
    }

    /**
     * @brief Retry every panel's camera and XR path, late.
     * @note For the application's late tick, beside
     *       ReassertSeatedCharacters: a camera or player
     *       rig connected by a loader after the scene
     *       starts is picked up the first frame it exists,
     *       even when no Ask is showing yet.  AdvanceUI
     *       already retries the showing Ask's panel every
     *       frame; this covers the panels standing by.
     *       Once a panel stands ready this logs nothing.
     */
    public void EnsureUIPanelCameras()
    {
        foreach (string Name in new List<string>(_UIPanelOrder))
        {
            Canvas PanelCanvas;
            if (_UIPanels.TryGetValue(Name, out PanelCanvas)
                    && PanelCanvas != null)
                EnsureUIPanelInteractable(Name, PanelCanvas);
        }
    }

    /**
     * @brief Make sure a VR ray or poke can press the panel.
     * @param Name The registered panel name, for the log.
     * @param PanelCanvas The panel's Canvas.
     * @note Adds a TrackedDeviceGraphicRaycaster to the
     *       Canvas when it has none and makes sure the
     *       scene EventSystem carries an enabled
     *       XRUIInputModule, creating the EventSystem when
     *       the scene has none.  That one raycaster covers
     *       both interactors: ray interaction, and poke
     *       interaction, which the
     *       TrackedDeviceGraphicRaycaster supports natively
     *       for uGUI since XR Interaction Toolkit 2.3 -- no
     *       collider and no poke interactable component are
     *       required on a uGUI panel, and none is added,
     *       since a collider could block the ray
     *       interactor's own cast.  The interactors
     *       themselves belong to the player rig and are
     *       never created here.  Both XR types are found by
     *       reflection, so this host carries no hard XR
     *       Interaction Toolkit reference and still compiles
     *       and runs without it; when the toolkit is not in
     *       the project that is logged once, in plain
     *       words, and mouse and touch still press the
     *       buttons through the GraphicRaycaster and the
     *       direct mouse raycast.  Only one input module
     *       can be active on an EventSystem: the XR module
     *       is that one, with its mouse, touch and XR input
     *       and its built-in fallback actions turned on by
     *       reflection, and any other input module on the
     *       same EventSystem is disabled and logged, so
     *       flat and VR presses stand side by side through
     *       the single module the toolkit requires.
     */
    void EnsureXrUiInput(string Name, Canvas PanelCanvas)
    {
        if (!_XrUiTypesSearched)
        {
            _XrUiTypesSearched = true;
            _TrackedDeviceRaycasterType = FindLoadedType(
                "UnityEngine.XR.Interaction.Toolkit.UI."
                + "TrackedDeviceGraphicRaycaster");
            _XrUiInputModuleType = FindLoadedType(
                "UnityEngine.XR.Interaction.Toolkit.UI."
                + "XRUIInputModule");
        }
        if (_TrackedDeviceRaycasterType == null
                || _XrUiInputModuleType == null)
        {
            if (!_UIXrToolkitWarned)
            {
                _UIXrToolkitWarned = true;
                Debug.LogWarning("[RiverFlow] The XR "
                    + "Interaction Toolkit types "
                    + "TrackedDeviceGraphicRaycaster and "
                    + "XRUIInputModule were not found in this "
                    + "project, so a VR ray or poke cannot "
                    + "press Flow.UI.Ask buttons. Mouse and "
                    + "touch still can. Nothing was added.");
            }
            return;
        }
        bool RaycasterAdded =
            PanelCanvas.gameObject.GetComponent(
                _TrackedDeviceRaycasterType) == null;
        if (RaycasterAdded)
            PanelCanvas.gameObject.AddComponent(
                _TrackedDeviceRaycasterType);
        EventSystem SceneEventSystem = EnsureEventSystem();
        Component Module =
            SceneEventSystem.GetComponent(_XrUiInputModuleType);
        bool ModuleAdded = Module == null;
        if (ModuleAdded)
            Module = SceneEventSystem.gameObject.AddComponent(
                _XrUiInputModuleType);
        Behaviour ModuleBehaviour = Module as Behaviour;
        bool ModuleEnabled = ModuleBehaviour != null
            && !ModuleBehaviour.enabled;
        if (ModuleEnabled)
            ModuleBehaviour.enabled = true;
        bool MouseTurnedOn = EnsureXrModuleMouse(Module);
        List<string> OthersDisabled = new List<string>();
        foreach (BaseInputModule Other in
                SceneEventSystem
                    .GetComponents<BaseInputModule>())
        {
            if (Other == null || Other == Module
                    || !Other.enabled)
                continue;
            Other.enabled = false;
            OthersDisabled.Add(Other.GetType().Name);
        }
        if (!RaycasterAdded && !ModuleAdded && !ModuleEnabled
                && !MouseTurnedOn && OthersDisabled.Count == 0
                && _UIInteractableLogged.Contains(Name))
            return;
        _UIInteractableLogged.Add(Name);
        Debug.Log("[RiverFlow] The XR ray and poke path is "
            + "ready for Flow.UI panel \"" + Name
            + "\": TrackedDeviceGraphicRaycaster is on \""
            + PanelCanvas.gameObject.name + "\" ("
            + (RaycasterAdded ? "added by Flow" : "already there")
            + ") and XRUIInputModule is enabled on "
            + "EventSystem \""
            + SceneEventSystem.gameObject.name + "\" ("
            + (ModuleAdded ? "added by Flow" : "already there")
            + "), with mouse, touch and built-in fallback "
            + "actions on"
            + (OthersDisabled.Count > 0
                ? " and the other input module"
                    + (OthersDisabled.Count == 1 ? " " : "s ")
                    + string.Join(", ", OthersDisabled)
                    + " disabled, because only one input "
                    + "module can be active"
                : "")
            + ". A VR ray or poke can now press its "
            + "buttons, and mouse and touch still can.");
    }

    /**
     * @brief Turn the XR module's mouse and touch input on.
     * @param Module The XRUIInputModule component.
     * @return True when a setting was changed.
     * @note A module added at runtime carries no Input
     *       System point or click actions, and its
     *       enableMouseInput gate can stand off, so the
     *       flat mouse is dead through it until
     *       enableMouseInput, enableTouchInput,
     *       enableXRInput and
     *       enableBuiltinActionsAsFallback stand true:
     *       the fallback gives it the default mouse,
     *       touch, gamepad and joystick actions.  Set by
     *       reflection, so no toolkit reference is taken
     *       and a toolkit version without one of these
     *       properties is simply left as it stands.  The
     *       module is re-enabled after a change so it
     *       rebuilds its actions with the new settings.
     */
    static bool EnsureXrModuleMouse(Component Module)
    {
        if (Module == null)
            return false;
        bool Changed = false;
        foreach (string PropertyName in new string[] {
                "enableMouseInput", "enableTouchInput",
                "enableXRInput",
                "enableBuiltinActionsAsFallback" })
        {
            PropertyInfo Property = Module.GetType()
                .GetProperty(PropertyName);
            if (Property == null || !Property.CanWrite
                    || Property.PropertyType != typeof(bool))
                continue;
            if (!(bool) Property.GetValue(Module, null))
            {
                Property.SetValue(Module, true, null);
                Changed = true;
            }
        }
        Behaviour ModuleBehaviour = Module as Behaviour;
        if (Changed && ModuleBehaviour != null
                && ModuleBehaviour.enabled)
        {
            ModuleBehaviour.enabled = false;
            ModuleBehaviour.enabled = true;
        }
        return Changed;
    }

    /**
     * @brief Press a showing Ask button under the mouse.
     * @param Ask The Ask now showing.
     * @param PanelCanvas The panel's Canvas.
     * @note The direct flat-mouse path, beside the input
     *       module: the XR module does not support mouse
     *       on world-space UI while running in an XR
     *       context, which is exactly a world-space test
     *       or display panel in the editor, so a left
     *       mouse press is raycast through the panel's
     *       GraphicRaycaster here and the Ask button
     *       under it is pressed.  AnswerUIAsk refuses a
     *       stale Ask, so when the module also delivers
     *       the same click the button answers once.  Ray
     *       and poke never come through here; they press
     *       through the XR module as before, on PC and
     *       on Oculus alike.
     */
    void PressUIAskWithMouse(UIAskState Ask,
        Canvas PanelCanvas)
    {
        bool Down;
        bool Up;
        Vector3 At;
        if (Ask == null || Ask._Root == null
                || PanelCanvas == null
                || !MouseButtonEdges(out Down, out Up, out At)
                || !Down)
            return;
        GraphicRaycaster Raycaster = null;
        foreach (GraphicRaycaster Candidate in
                PanelCanvas.gameObject
                    .GetComponents<GraphicRaycaster>())
            if (Candidate.GetType()
                    == typeof(GraphicRaycaster))
                Raycaster = Candidate;
        List<string> HitNames = new List<string>();
        Button Found = null;
        string How = "";
        if (Raycaster != null)
        {
            PointerEventData Pointer = new PointerEventData(
                EventSystem.current);
            Pointer.position = new Vector2(At.x, At.y);
            List<RaycastResult> Hits =
                new List<RaycastResult>();
            Raycaster.Raycast(Pointer, Hits);
            foreach (RaycastResult Hit in Hits)
            {
                if (Hit.gameObject == null)
                    continue;
                HitNames.Add(Hit.gameObject.name);
                if (Found != null
                        || !Hit.gameObject.transform
                            .IsChildOf(Ask._Root.transform))
                    continue;
                Button Pressable = Hit.gameObject
                    .GetComponentInParent<Button>();
                if (Pressable != null
                        && Pressable.interactable
                        && Pressable.transform
                            .IsChildOf(Ask._Root.transform))
                {
                    Found = Pressable;
                    How = "the panel GraphicRaycaster";
                }
            }
        }
        if (Found == null)
        {
            // Geometric fallback: ask each button's own rect
            // whether the mouse point stands inside it,
            // through the panel camera.  This presses even
            // when the raycaster path is blocked -- a
            // disabled raycaster, a CanvasGroup refusing
            // raycasts, reversed graphics, or another
            // graphic standing in front.
            // The camera rendering the Game view may not be
            // the panel camera (a first-person camera can be
            // assigned while another camera draws), so the
            // rect check tries the panel camera, Camera.main,
            // and every enabled camera.  Whichever camera
            // the player actually sees through contains the
            // point they clicked.
            List<Camera> Eyes = new List<Camera>();
            if (PanelCanvas.renderMode
                    == RenderMode.ScreenSpaceOverlay)
                Eyes.Add(null);
            else
            {
                if (PanelCanvas.worldCamera != null)
                    Eyes.Add(PanelCanvas.worldCamera);
                if (Camera.main != null
                        && !Eyes.Contains(Camera.main))
                    Eyes.Add(Camera.main);
                foreach (Camera Candidate in
                        UnityEngine.Object
                            .FindObjectsByType<Camera>(
                                FindObjectsInactive.Exclude))
                    if (Candidate != null && Candidate.enabled
                            && !Eyes.Contains(Candidate))
                        Eyes.Add(Candidate);
            }
            foreach (Button Pressable in
                    Ask._Root.GetComponentsInChildren<Button>())
            {
                if (Found != null || Pressable == null
                        || !Pressable.interactable)
                    continue;
                RectTransform Rect = Pressable.transform
                    as RectTransform;
                if (Rect == null)
                    continue;
                foreach (Camera Eye in Eyes)
                    if (RectTransformUtility
                            .RectangleContainsScreenPoint(
                                Rect,
                                new Vector2(At.x, At.y), Eye))
                    {
                        Found = Pressable;
                        How = "the button rect check through "
                            + "camera \""
                            + (Eye != null ? Eye.name : "overlay")
                            + "\"";
                        break;
                    }
            }
        }
        Debug.Log("[RiverFlow] Mouse press at ("
            + At.x.ToString("0", CultureInfo.InvariantCulture)
            + ", "
            + At.y.ToString("0", CultureInfo.InvariantCulture)
            + ") on a " + Screen.width + " by "
            + Screen.height + " screen, cursor lock "
            + Cursor.lockState + ", cursor visible "
            + Cursor.visible + ", panel camera \""
            + (PanelCanvas.worldCamera != null
                ? PanelCanvas.worldCamera.name : "none")
            + "\": the GraphicRaycaster hit "
            + (HitNames.Count > 0
                ? string.Join(", ", HitNames) : "nothing")
            + (Found != null
                ? "; button \"" + Found.gameObject.name
                    + "\" pressed through " + How + "."
                : "; no Ask button stands under that point, "
                    + "so nothing was pressed.")
            + DescribeUIAskGeometry(Ask, PanelCanvas));
        if (Found != null)
            Found.onClick.Invoke();
    }


    /** @brief Button screen rects and canvas geometry, for the log. */
    static string DescribeUIAskGeometry(UIAskState Ask,
        Canvas PanelCanvas)
    {
        System.Text.StringBuilder Text =
            new System.Text.StringBuilder();
        RectTransform CanvasRect =
            PanelCanvas.transform as RectTransform;
        Text.Append(" Canvas mode ").Append(PanelCanvas.renderMode)
            .Append(", canvas rect ")
            .Append(CanvasRect != null
                ? CanvasRect.rect.width.ToString("0",
                    CultureInfo.InvariantCulture) + " by "
                    + CanvasRect.rect.height.ToString("0",
                        CultureInfo.InvariantCulture)
                : "none")
            .Append(", canvas scale ")
            .Append(PanelCanvas.transform.lossyScale.x
                .ToString("0.####", CultureInfo.InvariantCulture))
            .Append(", canvas at ")
            .Append(PanelCanvas.transform.position.ToString(
                "0.00", CultureInfo.InvariantCulture))
            .Append(".");
        foreach (Button Pressable in
                Ask._Root.GetComponentsInChildren<Button>())
        {
            RectTransform Rect = Pressable.transform
                as RectTransform;
            if (Rect == null)
                continue;
            Vector3[] Corners = new Vector3[4];
            Rect.GetWorldCorners(Corners);
            Text.Append(" Button \"")
                .Append(Pressable.gameObject.name)
                .Append("\" world centre ")
                .Append(Rect.position.ToString("0.00",
                    CultureInfo.InvariantCulture));
            foreach (Camera Eye in new Camera[] {
                    PanelCanvas.worldCamera, Camera.main })
            {
                if (Eye == null)
                    continue;
                float MinX = float.MaxValue, MinY = float.MaxValue;
                float MaxX = float.MinValue, MaxY = float.MinValue;
                foreach (Vector3 Corner in Corners)
                {
                    Vector3 ScreenPoint =
                        Eye.WorldToScreenPoint(Corner);
                    MinX = Math.Min(MinX, ScreenPoint.x);
                    MinY = Math.Min(MinY, ScreenPoint.y);
                    MaxX = Math.Max(MaxX, ScreenPoint.x);
                    MaxY = Math.Max(MaxY, ScreenPoint.y);
                }
                Text.Append("; through \"").Append(Eye.name)
                    .Append("\" (viewport ")
                    .Append(Eye.rect.ToString())
                    .Append(") screen rect x ")
                    .Append(MinX.ToString("0",
                        CultureInfo.InvariantCulture))
                    .Append(" to ")
                    .Append(MaxX.ToString("0",
                        CultureInfo.InvariantCulture))
                    .Append(", y ")
                    .Append(MinY.ToString("0",
                        CultureInfo.InvariantCulture))
                    .Append(" to ")
                    .Append(MaxY.ToString("0",
                        CultureInfo.InvariantCulture));
            }
            Text.Append(".");
        }
        return Text.ToString();
    }

    /**
     * @brief Free the mouse while an Ask waits for an answer.
     * @note A locked cursor stands at screen centre,
     *       invisible, so a flat player cannot aim it at a
     *       button at all -- AdventureHUB locks it for
     *       mouse look when the F7 panel closes.  While an
     *       Ask shows and a mouse exists, the cursor is
     *       freed and shown every frame, so game code
     *       re-locking it for look does not win; the lock
     *       state found when the Ask built is restored
     *       when it answers.  With no mouse -- Oculus
     *       standalone -- nothing is touched, and ray and
     *       poke answer as before.
     */
    void FreeMouseForUIAsk(UIAskState Ask)
    {
        bool Down;
        bool Up;
        Vector3 At;
        if (Ask == null
                || !MouseButtonEdges(out Down, out Up, out At))
            return;
        if (!Ask._CursorSaved)
        {
            Ask._CursorSaved = true;
            Ask._CursorLockBefore = Cursor.lockState;
            Ask._CursorVisibleBefore = Cursor.visible;
        }
        if (Cursor.lockState != CursorLockMode.None)
            Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible)
            Cursor.visible = true;
    }

    /** @brief Put the cursor back as the answered Ask found it. */
    static void RestoreMouseAfterUIAsk(UIAskState Ask)
    {
        if (Ask == null || !Ask._CursorSaved)
            return;
        Ask._CursorSaved = false;
        Cursor.lockState = Ask._CursorLockBefore;
        Cursor.visible = Ask._CursorVisibleBefore;
    }

    /**
     * @brief Find a type by full name in any loaded assembly.
     * @param FullName The namespace-qualified type name.
     * @return The type, or null when no loaded assembly
     *         carries it.
     * @note This is how the XR Interaction Toolkit is used
     *       without referencing it: the toolkit assembly is
     *       loaded by Unity when the package is in the
     *       project, and absent -- answered null, in words
     *       at the call site -- when it is not.
     */
    static Type FindLoadedType(string FullName)
    {
        Type Found = Type.GetType(FullName);
        if (Found != null)
            return Found;
        Assembly[] Assemblies =
            AppDomain.CurrentDomain.GetAssemblies();
        for (int Index = 0; Index < Assemblies.Length; Index++)
        {
            Found = Assemblies[Index].GetType(FullName);
            if (Found != null)
                return Found;
        }
        return null;
    }

#if ENABLE_INPUT_SYSTEM
    /**
     * @brief Name one application input action for Flow.Input.
     * @param Name The exact name Flow will use, for example
     *        SitStand.  No empty name, no colon.
     * @param Action The actual InputAction the application's
     *        code reads.  This matters: Unity keeps no global
     *        list of input actions, and an action from another
     *        instance of the same asset is a different object --
     *        disabling it gates nothing the application reads.
     *        Register the objects themselves, once, generically:
     *        every action the application may want Flow to gate,
     *        with no per-scene or per-action code after that.
     * @return True registered.  False refused, LastError in
     *         words: empty name, a colon, no action, or the name
     *         already registered to a different action.
     * @note When Flow already asked for this name disabled (or
     *       enabled) before it was registered, that state is
     *       applied to the action now, so registration order
     *       cannot leave a gated action live.  Works the same
     *       on PC and Oculus/Android: an InputAction is an
     *       InputAction on both.
     */
    public bool RegisterInputAction(string Name,
        UnityEngine.InputSystem.InputAction Action)
    {
        if (string.IsNullOrEmpty(Name))
        {
            LastError = "An input action name must not be empty.";
            return false;
        }
        if (Name.IndexOf(':') >= 0)
        {
            LastError = "Input action name \"" + Name
                + "\" holds a colon, which action names must not.";
            return false;
        }
        if (Action == null)
        {
            LastError = "RegisterInputAction(\"" + Name
                + "\") was given no action.";
            return false;
        }
        UnityEngine.InputSystem.InputAction Existing;
        if (_InputActions.TryGetValue(Name, out Existing)
                && Existing != null && Existing != Action)
        {
            LastError = "Input action name \"" + Name
                + "\" is already registered to a different action.";
            return false;
        }
        bool WasRegistered = _InputActions.ContainsKey(Name);
        _InputActions[Name] = Action;
        bool Enabled;
        if (_InputActionEnabled.TryGetValue(Name, out Enabled))
        {
            ApplyInputActionEnabled(Action, Enabled);
            if (!WasRegistered)
                Debug.Log("[RiverFlow] Flow.Input action \"" + Name
                    + "\" registered; Flow had already asked for it "
                    + (Enabled ? "enabled" : "disabled")
                    + ", so that state applies now.");
        }
        LastError = "";
        return true;
    }

    /**
     * @brief Name every action in one asset for Flow.Input.
     * @param Asset The InputActionAsset whose actions the
     *        application reads -- the live instance, for example
     *        the asset inside a generated wrapper the
     *        application already holds, not a second copy of
     *        the same .inputactions file.
     * @return How many actions this call newly registered.
     * @note Each action registers under its own name when that
     *       name is unique in the asset, and always under
     *       "Map/Action", so Flow can name SitStand plainly or
     *       Player/SitStand exactly.  A name already registered
     *       to a different action is left standing and reported
     *       in LastError, never silently replaced.
     */
    public int RegisterInputActions(
        UnityEngine.InputSystem.InputActionAsset Asset)
    {
        if (Asset == null)
        {
            LastError = "RegisterInputActions was given no asset.";
            return 0;
        }
        Dictionary<string, int> Counts =
            new Dictionary<string, int>();
        foreach (UnityEngine.InputSystem.InputActionMap Map
                 in Asset.actionMaps)
            foreach (UnityEngine.InputSystem.InputAction Action
                     in Map.actions)
            {
                int Seen;
                Counts.TryGetValue(Action.name, out Seen);
                Counts[Action.name] = Seen + 1;
            }
        int Added = 0;
        List<string> Refused = new List<string>();
        foreach (UnityEngine.InputSystem.InputActionMap Map
                 in Asset.actionMaps)
            foreach (UnityEngine.InputSystem.InputAction Action
                     in Map.actions)
            {
                string Qualified = Map.name + "/" + Action.name;
                bool WasThere = _InputActions.ContainsKey(Qualified);
                if (RegisterInputAction(Qualified, Action))
                {
                    if (!WasThere)
                        Added++;
                }
                else
                    Refused.Add(Qualified + " (" + LastError + ")");
                if (Counts[Action.name] == 1)
                {
                    WasThere = _InputActions.ContainsKey(Action.name);
                    if (RegisterInputAction(Action.name, Action))
                    {
                        if (!WasThere)
                            Added++;
                    }
                    else
                        Refused.Add(Action.name + " (" + LastError
                            + ")");
                }
            }
        LastError = Refused.Count > 0
            ? "RegisterInputActions refused: "
                + string.Join("; ", Refused) + "."
            : "";
        if (Refused.Count > 0)
            Debug.LogWarning("[RiverFlow] " + LastError);
        return Added;
    }
#endif

    /**
     * @brief Take one input action name out of the registry.
     * @param Name The registered name.
     * @return True unregistered; false it was not registered,
     *         with LastError saying so.  The action itself is
     *         left in whatever enabled state it stands in, and
     *         Flow's last asked state for the name is forgotten
     *         with it, so registering the name again starts
     *         from the action as it stands.
     */
    public bool UnregisterInputAction(string Name)
    {
#if ENABLE_INPUT_SYSTEM
        if (Name == null || !_InputActions.ContainsKey(Name))
        {
            LastError = "Input action \"" + (Name ?? "")
                + "\" is not registered.";
            return false;
        }
        _InputActions.Remove(Name);
        _InputActionEnabled.Remove(Name);
        LastError = "";
        return true;
#else
        LastError = "Input action \"" + (Name ?? "")
            + "\" is not registered: this host was built "
            + "without the Input System (ENABLE_INPUT_SYSTEM).";
        return false;
#endif
    }

    /** @brief Whether one name is a registered input action. */
    public bool IsInputAction(string Name)
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.InputAction Action;
        return Name != null
            && _InputActions.TryGetValue(Name, out Action)
            && Action != null;
#else
        return false;
#endif
    }

    /**
     * @brief Whether one registered input action is enabled.
     * @param Name The registered name.
     * @return True enabled, false disabled, null not registered
     *         -- so "gated" and "unknown" are never confused.
     *         This reads the action itself, not Flow's last
     *         request, so application code enabling an action
     *         behind Flow's back is visible here.
     */
    public bool? InputActionEnabled(string Name)
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.InputAction Action;
        if (Name == null
                || !_InputActions.TryGetValue(Name, out Action)
                || Action == null)
            return null;
        return Action.enabled;
#else
        return null;
#endif
    }

    /** @brief Every registered action name, alphabetical. */
    public string[] InputActionNames()
    {
#if ENABLE_INPUT_SYSTEM
        List<string> Names =
            new List<string>(_InputActions.Keys);
        Names.Sort(StringComparer.Ordinal);
        return Names.ToArray();
#else
        return new string[0];
#endif
    }

    /**
     * @brief Re-enable every action Flow disabled.
     * @return How many names were restored.
     * @note The error-path guard (Doug, 2026-12-22): a Flow
     *       task that disabled the stand-up key and then
     *       errored before its re-enable statement left E
     *       dead for the rest of the session.  The session
     *       calls this when Flow reports an Error, so a
     *       failed task cannot leave the application's
     *       input gated; the restore is logged in words,
     *       and Flow may disable an action again with a
     *       later statement when it really means to.
     */
    public int RestoreInputActionsDisabledByFlow()
    {
#if ENABLE_INPUT_SYSTEM
        int Restored = 0;
        foreach (string Name in
                new List<string>(_InputActionEnabled.Keys))
        {
            if (_InputActionEnabled[Name])
                continue;
            _InputActionEnabled[Name] = true;
            Restored++;
            UnityEngine.InputSystem.InputAction Action;
            if (_InputActions.TryGetValue(Name, out Action)
                    && Action != null)
                ApplyInputActionEnabled(Action, true);
            Debug.Log("[RiverFlow] Flow.Input restored \""
                + Name + "\" to enabled after a Flow error, "
                + "so the application is not left with its "
                + "input gated by a failed task.");
        }
        return Restored;
#else
        return 0;
#endif
    }

#if ENABLE_INPUT_SYSTEM
    /** @brief Enable or disable one action, only on a change. */
    static void ApplyInputActionEnabled(
        UnityEngine.InputSystem.InputAction Action, bool Enabled)
    {
        if (Enabled && !Action.enabled)
            Action.Enable();
        else if (!Enabled && Action.enabled)
            Action.Disable();
    }
#endif

    /**
     * @brief One Flow.Input Call: SetActionEnabled.
     * @param Call Action, a String naming a registered input
     *        action; Enabled, a Bool.
     * @return True, always synchronous: the action is gated
     *         before Flow's next statement runs.
     * @note An unregistered Action is remembered, not an
     *       error: the application may register its actions
     *       after Flow first gates one, and a storyline must
     *       not fail for that order (Doug, 2026-12-22).  The
     *       asked state applies the moment the name registers;
     *       a warning in words keeps a misspelled name
     *       visible.  Only an unusable name (empty, a colon)
     *       throws NoValue.
     */
    bool OnInputCall(LibraryCall Call)
    {
#if ENABLE_INPUT_SYSTEM
        if (Call.Name != "Flow.Input.SetActionEnabled")
            throw new FlowLibraryException("NoImplementation",
                "This host does not implement " + Call.Name + ".");
        string ActionName = ParamString(Call, "Action", "");
        if (!HasParam(Call, "Enabled"))
            throw new FlowLibraryException("NoValue",
                Call.Name + " was given no Enabled to set.");
        bool Enabled = ParamBool(Call, "Enabled", false);
        if (ActionName.Length == 0
                || ActionName.IndexOf(':') >= 0)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Action \"" + ActionName
                + "\" is not a usable input action name: a name"
                + " must not be empty and must not hold a colon.");
        _InputActionEnabled[ActionName] = Enabled;
        UnityEngine.InputSystem.InputAction Action;
        if (!_InputActions.TryGetValue(ActionName, out Action)
                || Action == null)
        {
            // Late registration is normal, not an error: the
            // application may name its actions after Flow has
            // already gated one (Doug's run, 2026-12-22, the
            // task's Wait elapsed before the per-frame hook
            // registered SitStand, and the storyline errored).
            // Remember the asked state; RegisterInputAction
            // applies it the moment the name registers.  The
            // warning keeps a misspelled name visible in words
            // without failing the task.
            Debug.LogWarning("[RiverFlow] Flow.Input.SetActionEnabled \""
                + ActionName + "\" -> "
                + (Enabled ? "enabled" : "disabled")
                + " is remembered, but no action of that name is"
                + " registered yet (registered: "
                + (InputActionNames().Length > 0
                    ? string.Join(", ", InputActionNames())
                    : "none")
                + "); it applies as soon as the application"
                + " registers that name, and if the name is a"
                + " misspelling it will never apply.");
            return true;
        }
        ApplyInputActionEnabled(Action, Enabled);
        Debug.Log("[RiverFlow] Flow.Input.SetActionEnabled \""
            + ActionName + "\" -> " + (Enabled ? "enabled" : "disabled")
            + ".");
        return true;
#else
        throw new FlowLibraryException("NoValue",
            Call.Name + " cannot gate an input action: this "
            + "host was built without the Input System "
            + "(ENABLE_INPUT_SYSTEM), so no action is "
            + "registered and nothing was changed.");
#endif
    }

    /**
     * @brief One Flow.UI Call: Ask.
     * @param Call Text, required, the message to show; Buttons,
     *        a comma-separated String of button names, "OK"
     *        when not given; Seconds, a timeout in seconds, 0
     *        or not given for no timeout; Id, a String the
     *        Answered Event carries back, "" when not given.
     * @return True, always synchronous: Ask never blocks Flow.
     *         The message shows now, or queues behind the one
     *         showing, or waits for a panel to register, and
     *         the answer arrives later as the Flow.UI.Answered
     *         Event with this Id and the pressed Button, or an
     *         empty Button when Seconds runs out.
     * @note Asks show one at a time, first in first out, on
     *       the default panel -- the first panel registered.
     *       A missing or empty Text throws NoValue, a negative
     *       or non-finite Seconds OutOfRange.  Buttons that
     *       parse to nothing read as the default "OK": an Ask
     *       with no button and no timeout could never be
     *       answered, and a storyline must not hang on it.
     */
    bool OnUICall(LibraryCall Call)
    {
        if (Call.Name != "Flow.UI.Ask")
            throw new FlowLibraryException("NoImplementation",
                "This host does not implement " + Call.Name + ".");
        string Message = ParamString(Call, "Text", "");
        if (!HasParam(Call, "Text") || Message.Length == 0)
            throw new FlowLibraryException("NoValue",
                Call.Name + " was given no Text to show; Text "
                + "is required.");
        double Seconds = ParamSeconds(Call, "Seconds", 0.0);
        if (double.IsNaN(Seconds) || double.IsInfinity(Seconds)
                || Seconds < 0.0)
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Seconds must be 0 for no timeout "
                + "or a positive number of seconds, not "
                + Seconds.ToString(CultureInfo.InvariantCulture)
                + ".");
        UIAskState Ask = new UIAskState();
        Ask._Id = ParamString(Call, "Id", "");
        Ask._Message = Message;
        Ask._Seconds = Seconds;
        foreach (string Part in
                ParamString(Call, "Buttons", "OK").Split(','))
        {
            string ButtonName = Part.Trim();
            if (ButtonName.Length > 0)
                Ask._Buttons.Add(ButtonName);
        }
        if (Ask._Buttons.Count == 0)
            Ask._Buttons.Add("OK");
        _UIAskQueue.Add(Ask);
        if (_UICurrentAsk != null)
            Debug.Log("[RiverFlow] Flow.UI.Ask \"" + Message
                + "\" is queued behind the message showing; "
                + "one message shows at a time, in order.");
        else if (DefaultUIPanelName().Length == 0)
            Debug.Log("[RiverFlow] Flow.UI.Ask \"" + Message
                + "\" is waiting: no UI panel is registered "
                + "yet. It will show when a panel registers.");
        ShowNextUIAsk();
        return true;
    }

    /**
     * @brief One Seconds Param, Float or whole, or the default.
     * @note The other libraries declare Seconds a Float; a
     *       whole-number spelling is taken too, so the timeout
     *       never silently reads as no timeout over a type.
     */
    static double ParamSeconds(LibraryCall Call, string Name,
        double Default)
    {
        FlowValue Value = Call.Param(Name);
        if (!Value.HasValue)
            return Default;
        if (Value.Type == FlowType.Float32)
            return Value.Float32Value;
        if (Value.Type == FlowType.Float64)
            return Value.Float64Value;
        if (Value.Type == FlowType.Int32)
            return Value.Int32Value;
        if (Value.Type == FlowType.Int64)
            return Value.Int64Value;
        return Default;
    }

    /**
     * @brief Show the head of the Ask queue when nothing shows.
     * @note No panel, no show: the Ask stays queued and the
     *       next RegisterUIPanel calls this again, which is
     *       the late-registration path.  The timeout clock
     *       starts here, at the showing, never in the queue.
     */
    void ShowNextUIAsk()
    {
        if (_UICurrentAsk != null || _UIAskQueue.Count == 0)
            return;
        string PanelName = DefaultUIPanelName();
        if (PanelName.Length == 0)
            return;
        UIAskState Ask = _UIAskQueue[0];
        _UIAskQueue.RemoveAt(0);
        Ask._Elapsed = 0.0;
        _UICurrentAsk = Ask;
        BuildUIAskPanel(Ask, PanelName);
    }

    /** @brief Rebuild a showing Ask's panel where it now stands. */
    void RebuildUIAskPanel(UIAskState Ask, string Why)
    {
        DestroyUIAskPanel(Ask);
        string PanelName = DefaultUIPanelName();
        if (PanelName.Length == 0)
        {
            Ask._PanelName = "";
            Ask._Elapsed = 0.0;
            _UIAskQueue.Insert(0, Ask);
            if (_UICurrentAsk == Ask)
                _UICurrentAsk = null;
            Debug.Log("[RiverFlow] Flow.UI.Ask \"" + Ask._Message
                + "\" is waiting: no UI panel is registered "
                + "yet. It will show when a panel registers.");
            return;
        }
        Debug.Log("[RiverFlow] Flow.UI.Ask \"" + Ask._Message
            + "\" moved to panel \"" + PanelName + "\" because "
            + Why + ".");
        BuildUIAskPanel(Ask, PanelName);
    }

    /** @brief Take a showing Ask's runtime panel down, if it stands. */
    static void DestroyUIAskPanel(UIAskState Ask)
    {
        if (Ask._Root != null)
            UnityEngine.Object.Destroy(Ask._Root);
        Ask._Root = null;
    }

    /** @brief Drop every Ask, showing and queued, with no Event. */
    void ClearUIAsks()
    {
        if (_UICurrentAsk != null)
        {
            RestoreMouseAfterUIAsk(_UICurrentAsk);
            DestroyUIAskPanel(_UICurrentAsk);
        }
        if (_UICurrentAsk != null || _UIAskQueue.Count > 0)
            Debug.Log("[RiverFlow] Flow.UI Ask messages were "
                + "taken down because the host detached; no "
                + "Answered Event was fired for them.");
        _UICurrentAsk = null;
        _UIAskQueue.Clear();
    }

    /**
     * @brief Advance the showing Ask one frame: timeout, resize.
     * @param Delta This frame's seconds, the host clock.
     * @note A Seconds timeout fires Flow.UI.Answered with an
     *       empty Button and the next queued Ask shows.  A
     *       panel Canvas destroyed under a showing Ask, or a
     *       message panel destroyed by the scene, rebuilds on
     *       the panel that now stands or waits in the queue;
     *       a canvas that changed size rescales the message.
     */
    void AdvanceUI(double Delta)
    {
        UIAskState Ask = _UICurrentAsk;
        if (Ask == null)
            return;
        if (!IsUIPanel(Ask._PanelName) || Ask._Root == null)
        {
            RebuildUIAskPanel(Ask, "its panel went away");
            return;
        }
        Canvas PanelCanvas = _UIPanels[Ask._PanelName];
        // Late retry, every frame the Ask shows: a camera
        // or player rig a loader connects after the scene
        // starts is picked up the first frame it exists.
        EnsureUIPanelInteractable(Ask._PanelName, PanelCanvas);
        FreeMouseForUIAsk(Ask);
        PressUIAskWithMouse(Ask, PanelCanvas);
        if (_UICurrentAsk != Ask)
            return;
        RectTransform CanvasRect =
            PanelCanvas.transform as RectTransform;
        float Width = CanvasRect != null ? CanvasRect.rect.width : 0.0f;
        float Height = CanvasRect != null
            ? CanvasRect.rect.height : 0.0f;
        if (Width > 0.0f && Height > 0.0f
                && (Math.Abs(Width - Ask._CanvasWidth) > 0.5f
                    || Math.Abs(Height - Ask._CanvasHeight) > 0.5f))
        {
            Ask._CanvasWidth = Width;
            Ask._CanvasHeight = Height;
            float Scale = UIAskScale(Width, Height);
            Ask._Root.transform.localScale =
                new Vector3(Scale, Scale, 1.0f);
        }
        Ask._Elapsed += Delta;
        if (Ask._Seconds > 0.0 && Ask._Elapsed >= Ask._Seconds)
            AnswerUIAsk(Ask, "", true);
    }

    /**
     * @brief Answer one Ask: panel down, Event fired, next shows.
     * @param Ask The showing Ask; a stale button from an Ask
     *        already answered answers nothing.
     * @param ButtonName The pressed button, "" on timeout.
     * @param TimedOut True the Seconds timeout ran out.
     * @note The Answered Event fires before the next queued
     *       Ask shows, so Flow hears the answers in the order
     *       the messages were shown.
     */
    void AnswerUIAsk(UIAskState Ask, string ButtonName,
        bool TimedOut)
    {
        if (Ask == null || _UICurrentAsk != Ask)
            return;
        RestoreMouseAfterUIAsk(Ask);
        DestroyUIAskPanel(Ask);
        _UICurrentAsk = null;
        if (TimedOut)
            Debug.Log("[RiverFlow] Flow.UI.Ask \"" + Ask._Message
                + "\" timed out after "
                + Ask._Seconds.ToString(
                    CultureInfo.InvariantCulture)
                + " seconds with no answer; Flow.UI.Answered "
                + "fires with Id \"" + Ask._Id
                + "\" and an empty Button.");
        else
            Debug.Log("[RiverFlow] Flow.UI.Ask \"" + Ask._Message
                + "\" was answered with button \"" + ButtonName
                + "\"; Flow.UI.Answered fires with Id \""
                + Ask._Id + "\" and Button \"" + ButtonName
                + "\".");
        if (_Flow != null && !_Flow.IsDisposed
                && !_Flow.FireLibraryEvent("Flow.UI.Answered",
                    new FlowNamedValue("Id",
                        FlowValue.FromString(Ask._Id)),
                    new FlowNamedValue("Button",
                        FlowValue.FromString(ButtonName))))
            Debug.LogError("[RiverFlow] Flow.UI.Answered (Id \""
                + Ask._Id + "\", Button \"" + ButtonName
                + "\") was refused: " + _Flow.LastErrorText());
        ShowNextUIAsk();
    }

    /**
     * @brief The message panel's scale on one Canvas.
     * @param CanvasWidth The Canvas rect width, in its units.
     * @param CanvasHeight The Canvas rect height, in its units.
     * @return The scale that makes the 800 by 400 design panel
     *         about half the canvas wide and under half tall,
     *         whatever units the canvas is authored in --
     *         screen pixels on a flat overlay, metres on a
     *         world-space display -- so the same message reads
     *         the same on both, font included.
     */
    static float UIAskScale(float CanvasWidth, float CanvasHeight)
    {
        if (CanvasWidth <= 0.0f || CanvasHeight <= 0.0f)
            return 1.0f;
        float Scale = Math.Min(CanvasWidth * 0.55f / 800.0f,
            CanvasHeight * 0.45f / 400.0f);
        return Scale > 0.0f ? Scale : 1.0f;
    }

    /** @brief The built-in font every Ask text wears, once found. */
    static Font _UIFont;
    static bool _UIFontWarned;

    /**
     * @brief Unity's built-in font, no asset or package needed.
     * @return The LegacyRuntime font, the older Arial spelling
     *         behind it, or null with a warning in words --
     *         text with no font shows nothing, so that is said
     *         once instead of failing silently.
     */
    static Font BuiltInUIFont()
    {
        if (_UIFont == null)
            _UIFont = Resources.GetBuiltinResource<Font>(
                "LegacyRuntime.ttf");
        if (_UIFont == null)
            _UIFont = Resources.GetBuiltinResource<Font>(
                "Arial.ttf");
        if (_UIFont == null && !_UIFontWarned)
        {
            _UIFontWarned = true;
            Debug.LogWarning("[RiverFlow] Flow.UI.Ask found no "
                + "built-in font (LegacyRuntime.ttf or "
                + "Arial.ttf), so its message text may not "
                + "show. The buttons still answer.");
        }
        return _UIFont;
    }

    /**
     * @brief The scene EventSystem, made when there is none.
     * @return The EventSystem the Ask buttons hear through.
     * @note Buttons need an EventSystem to hear mouse, touch
     *       and VR ray or poke alike.  An application with XR
     *       UI already has one and it is never replaced, only
     *       enabled when it stands disabled; only a scene
     *       with none gets a new one, with the Input System
     *       module when the Input System is present and the
     *       standard module otherwise.  EnsureXrUiInput
     *       then makes the XR module the one active module
     *       on it, mouse and touch included.
     */
    static EventSystem EnsureEventSystem()
    {
        EventSystem SceneEventSystem = EventSystem.current;
        if (SceneEventSystem == null)
            SceneEventSystem =
                UnityEngine.Object
                    .FindFirstObjectByType<EventSystem>();
        if (SceneEventSystem != null)
        {
            if (!SceneEventSystem.enabled)
                SceneEventSystem.enabled = true;
            return SceneEventSystem;
        }
        GameObject Holder = new GameObject("Flow UI EventSystem");
        SceneEventSystem = Holder.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        Holder.AddComponent<
            UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        Holder.AddComponent<StandaloneInputModule>();
#endif
        Debug.Log("[RiverFlow] Flow.UI.Ask made an EventSystem "
            + "because the scene had none, so its buttons can "
            + "be pressed.");
        return SceneEventSystem;
    }

    /**
     * @brief Build one Ask's message panel on one panel Canvas.
     * @param Ask The Ask now showing.
     * @param PanelName The default panel's registered name.
     * @note Runtime UnityEngine.UI only, no TextMeshPro and no
     *       scene wiring: a panel Image, the message Text, and
     *       one standard Button per name, all children of the
     *       Canvas so a rotating display carries the message.
     *       The panel is built in an 800 by 400 design space
     *       and scaled to the canvas, so font sizes mean the
     *       same on a flat overlay and a world-space display.
     *       It is put last among the canvas children, on top
     *       of what the canvas already shows.
     */
    void BuildUIAskPanel(UIAskState Ask, string PanelName)
    {
        Canvas PanelCanvas = _UIPanels[PanelName];
        EnsureUIPanelInteractable(PanelName, PanelCanvas);
        Ask._PanelName = PanelName;
        GameObject Root = new GameObject("Flow UI Ask",
            typeof(RectTransform));
        Root.transform.SetParent(PanelCanvas.transform, false);
        RectTransform RootRect = (RectTransform) Root.transform;
        RootRect.anchorMin = new Vector2(0.5f, 0.5f);
        RootRect.anchorMax = new Vector2(0.5f, 0.5f);
        RootRect.pivot = new Vector2(0.5f, 0.5f);
        RootRect.anchoredPosition = Vector2.zero;
        RootRect.sizeDelta = new Vector2(800.0f, 400.0f);
        RectTransform CanvasRect =
            PanelCanvas.transform as RectTransform;
        Ask._CanvasWidth = CanvasRect != null
            ? CanvasRect.rect.width : 0.0f;
        Ask._CanvasHeight = CanvasRect != null
            ? CanvasRect.rect.height : 0.0f;
        float Scale = UIAskScale(Ask._CanvasWidth,
            Ask._CanvasHeight);
        Root.transform.localScale = new Vector3(Scale, Scale, 1.0f);
        Image Backing = Root.AddComponent<Image>();
        Backing.color = new Color(0.08f, 0.12f, 0.20f, 0.94f);
        Backing.raycastTarget = true;
        Font Face = BuiltInUIFont();

        GameObject MessageObject = new GameObject("Message",
            typeof(RectTransform));
        MessageObject.transform.SetParent(Root.transform, false);
        RectTransform MessageRect =
            (RectTransform) MessageObject.transform;
        MessageRect.anchorMin = Vector2.zero;
        MessageRect.anchorMax = Vector2.one;
        MessageRect.offsetMin = new Vector2(36.0f, 118.0f);
        MessageRect.offsetMax = new Vector2(-36.0f, -30.0f);
        Text MessageLabel = MessageObject.AddComponent<Text>();
        MessageLabel.text = Ask._Message;
        MessageLabel.font = Face;
        MessageLabel.fontSize = 32;
        MessageLabel.alignment = TextAnchor.MiddleCenter;
        MessageLabel.color = Color.white;
        MessageLabel.raycastTarget = false;
        MessageLabel.supportRichText = false;
        MessageLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        MessageLabel.verticalOverflow = VerticalWrapMode.Truncate;

        float Gap = 16.0f;
        float ButtonWidth = (800.0f - 72.0f
            - Gap * (Ask._Buttons.Count - 1)) / Ask._Buttons.Count;
        for (int Index = 0; Index < Ask._Buttons.Count; Index++)
        {
            string ButtonName = Ask._Buttons[Index];
            GameObject ButtonObject = new GameObject(
                "Button " + ButtonName, typeof(RectTransform));
            ButtonObject.transform.SetParent(Root.transform, false);
            RectTransform ButtonRect =
                (RectTransform) ButtonObject.transform;
            ButtonRect.anchorMin = Vector2.zero;
            ButtonRect.anchorMax = Vector2.zero;
            ButtonRect.pivot = Vector2.zero;
            ButtonRect.anchoredPosition = new Vector2(
                36.0f + Index * (ButtonWidth + Gap), 28.0f);
            ButtonRect.sizeDelta = new Vector2(ButtonWidth, 64.0f);
            Image ButtonBacking =
                ButtonObject.AddComponent<Image>();
            ButtonBacking.color =
                new Color(0.16f, 0.38f, 0.62f, 1.0f);
            ButtonBacking.raycastTarget = true;
            Button Pressable = ButtonObject.AddComponent<Button>();
            Pressable.targetGraphic = ButtonBacking;
            UIAskState Answered = Ask;
            string Pressed = ButtonName;
            Pressable.onClick.AddListener(
                delegate { AnswerUIAsk(Answered, Pressed, false); });

            GameObject LabelObject = new GameObject("Label",
                typeof(RectTransform));
            LabelObject.transform.SetParent(
                ButtonObject.transform, false);
            RectTransform LabelRect =
                (RectTransform) LabelObject.transform;
            LabelRect.anchorMin = Vector2.zero;
            LabelRect.anchorMax = Vector2.one;
            LabelRect.offsetMin = new Vector2(8.0f, 4.0f);
            LabelRect.offsetMax = new Vector2(-8.0f, -4.0f);
            Text ButtonLabel = LabelObject.AddComponent<Text>();
            ButtonLabel.text = ButtonName;
            ButtonLabel.font = Face;
            ButtonLabel.fontSize = 26;
            ButtonLabel.alignment = TextAnchor.MiddleCenter;
            ButtonLabel.color = Color.white;
            ButtonLabel.raycastTarget = false;
            ButtonLabel.supportRichText = false;
            ButtonLabel.horizontalOverflow =
                HorizontalWrapMode.Wrap;
            ButtonLabel.verticalOverflow =
                VerticalWrapMode.Truncate;
        }
        Root.transform.SetAsLastSibling();
        Ask._Root = Root;
        Debug.Log("[RiverFlow] Flow.UI.Ask shown on panel \""
            + PanelName + "\": \"" + Ask._Message
            + "\" Buttons: " + string.Join(", ", Ask._Buttons)
            + ". Id \"" + Ask._Id + "\""
            + (Ask._Seconds > 0.0
                ? ", answering itself empty in "
                    + Ask._Seconds.ToString(
                        CultureInfo.InvariantCulture)
                    + " seconds if nobody presses a button."
                : "."));
    }

    /** @brief Whether one name is a registered, living character. */
    public bool IsCharacter(string Name)
    {
        return FindCharacter(Name) != null;
    }

    /** @brief Every character name, alphabetical, for a log line. */
    public string[] CharacterNames()
    {
        List<string> Names = new List<string>();
        foreach (string Name in _CharacterOrder)
            if (FindCharacter(Name) != null)
                Names.Add(Name);
        Names.Sort(StringComparer.Ordinal);
        return Names.ToArray();
    }

    /**
     * @brief One character's state, copied out for the application.
     * @param Name The character name.
     * @return A snapshot -- gait, angle, speed, stance, seat target,
     *         item, action, handedness, airborne, the latest press
     *         and where it lands, whether it is Write-bound -- or
     *         null when the name is not a character.  This is the
     *         seam an application reads to place a finger, show a
     *         held item, or log what Flow last asked the character
     *         to do; changing the snapshot changes nothing.
     */
    public FlowCharacterSnapshot CharacterStateOf(string Name)
    {
        CharacterState One = FindCharacter(Name);
        if (One == null)
            return null;
        FlowCharacterSnapshot Made = new FlowCharacterSnapshot();
        Made.Name = One._Name;
        Made.Object = One._Object;
        Made.Animator = One._Animator;
        Made.Gait = One._Gait;
        Made.Direction = One._Direction;
        Made.Angle = One._Angle;
        Made.Speed = One._Speed;
        Made.Stance = One._Stance;
        Made.SeatTarget = One._SeatTarget;
        Made.SeatPhase = One._SeatPhase;
        Made.Seated = One._SeatPhase == "Seated";
        Made.Item = One._Item;
        Made.Action = One._Action;
        Made.ActionCount = One._ActionCount;
        Made.Handedness = One._Handedness;
        Made.InAir = One._InAir;
        Made.Moving = One._Moving;
        Made.PressHand = One._PressHand;
        Made.PressTarget = One._PressTarget;
        Made.PressAt = One._PressAt;
        Made.PressCount = One._PressCount;
        Made.AutoPress = One._AutoPress;
        Made.WriteBound = One._BindDirection == "Write"
            || One._BindDirection == "Both";
        Made.BoundVariable = One._BindVarRef;
        return Made;
    }

    /**
     * @brief Register every uniquely named scene object by its name.
     * @return How many objects this scan newly registered.
     * @note A convenience over RegisterObject, with its rules: a name
     *       two scene objects share is refused for both and reported
     *       in LastError and the Console, never guessed; an empty or
     *       colon name is refused the same way; a name already
     *       registered is left as it stands.  Inactive objects are
     *       included: a Load with Activate false must still be
     *       placeable by name.
     */
    public int ScanScene()
    {
        GameObject[] Scene = UnityEngine.Object.FindObjectsByType<GameObject>(
            FindObjectsInactive.Include);
        Dictionary<string, int> Counts = new Dictionary<string, int>();
        foreach (GameObject One in Scene)
        {
            if (One == null)
                continue;
            int Seen;
            Counts.TryGetValue(One.name ?? "", out Seen);
            Counts[One.name ?? ""] = Seen + 1;
        }
        int Added = 0;
        List<string> Refused = new List<string>();
        foreach (GameObject One in Scene)
        {
            if (One == null)
                continue;
            string Name = One.name ?? "";
            if (Counts[Name] > 1)
            {
                if (!Refused.Contains(Name))
                    Refused.Add(Name + " (the scene holds " + Counts[Name] + " of that name)");
                continue;
            }
            if (FindObject(Name) != null)
                continue;
            if (RegisterObject(Name, One))
                Added++;
            else
                Refused.Add(Name + " (" + LastError + ")");
        }
        if (Refused.Count > 0)
        {
            LastError = "ScanScene refused: " + string.Join("; ", Refused) + ".";
            Debug.LogWarning("[RiverFlow] " + LastError);
        }
        else
            LastError = "";
        return Added;
    }

    /** @brief Whether one Loadable Name is loaded in this host. */
    public bool IsLoaded(string Name)
    {
        LoadedResource Found;
        string Key;
        return TryLoadedRecord(Name, out Found, out Key);
    }

    /**
     * @brief How many AssetBundles this host holds open (Section 17.7).
     * @return Distinct container cache paths with a live bundle.
     *         Two loaded Loadables sharing one container count once
     *         here; the count falls to 0 only when the last record
     *         holding a container unloads.
     */
    public int LoadedBundleCount { get { return _Bundles.Count; } }

    /**
     * @brief How many octets a loaded StreamingAssets file holds.
     * @param Name The Loadable Name.
     * @return The file's length; 0 for a loaded primitive, which has
     *         no file; the containers' total length for a bundle
     *         record; -1 when the Name is not loaded.
     */
    public long LoadedByteCount(string Name)
    {
        LoadedResource Found;
        string Key;
        return TryLoadedRecord(Name, out Found, out Key)
            ? Found._ByteCount : -1;
    }

    /**
     * @brief Advance the host one frame: clicks, touch, moves, fades,
     *        playback, completions, Read pushes.
     * @param DeltaSeconds This frame's seconds, Time.deltaTime in a
     *        game, a fixed step in a test.  Zero is legal; negative is
     *        taken as zero, the host clock never runs backwards.
     * @note Call BEFORE Flow.Step, every frame -- see the file note.
     *       Destroyed objects unregister first, their moves stopping
     *       without Moved and their pending Wait calls completing Ok.
     *       Each move then advances by the eased fraction of its
     *       Seconds; a move that arrives is put exactly on its target
     *       (endpoints are exact, never a lerp's rounding), fires
     *       Flow.Place.Moved, and only then completes its pending
     *       Wait call, so Flow hears Moved before the Task resumes.
     *       Read bindings push last, so the pose Flow reads after this
     *       frame is the pose the object ended the frame in, throttled
     *       by Every with the trailing update guaranteed: a change
     *       inside the throttle window is remembered and pushed when
     *       the window ends, even if the object has stopped moving.
     */
    public void Update(float DeltaSeconds)
    {
        double Delta = DeltaSeconds > 0.0f ? DeltaSeconds : 0.0;
        _Time += Delta;
        PruneDestroyed();
        PollMouseClick();
        PollBoundsTouch();
        List<Move> Finished = new List<Move>();
        foreach (Move One in new List<Move>(_Moves))
        {
            if (One._Object == null)
            {
                _Moves.Remove(One);
                CompletePending(One);
                continue;
            }
            One._Elapsed += Delta;
            double Fraction = One._Seconds > 0.0 ? One._Elapsed / One._Seconds : 1.0;
            if (Fraction >= 1.0)
            {
                ApplyMove(One, 1.0);
                _Moves.Remove(One);
                Finished.Add(One);
            }
            else
                ApplyMove(One, EaseFraction(One._Ease, Fraction));
        }
        foreach (Move One in Finished)
        {
            FireMoved(One._ObjectName, PartName(One._Parts));
            CompletePending(One);
        }
        AdvanceCharacters(Delta);
        AdvanceSpeech(Delta);
        AdvanceFades(Delta);
        AdvanceMedia(Delta);
        AdvanceUI(Delta);
        PushReadBindings();
        PushCharacterBindings();
    }

    /**
     * @brief One Flow.Place Call: the four Sets, TransformOf,
     *        GetTransform, Find, GetChildren, Bind and Unbind.
     * @param Call The call, Params copied by the shim.
     * @return True done synchronously; false a Wait="true" move is
     *         running and this call completes on arrival.
     * @note Unknown Object throws FlowLibraryException NoValue, a bad
     *       Ease or Direction or a negative Seconds or Every throws
     *       OutOfRange, a bad VarRef throws NoValue -- the DLL
     *       validates what it can at load, these are the refusals only
     *       the host can know.  The Write half of Bind needs nothing
     *       here: the DLL dispatches a Write-bound Set as an ordinary
     *       SetPosition or SetTransform call into this same handler.
     *       TransformOf and GetTransform are the reading half, and
     *       both are synchronous by construction: the DLL dispatches
     *       them inside the Step that asked, this handler hands the
     *       pose back through LibraryCall.SetResult, and only then
     *       returns true.
     */
    bool OnPlaceCall(LibraryCall Call)
    {
        switch (Call.Name)
        {
            case "Flow.Place.SetTransform":
                return PlaceSet(Call, MovePart.All, "Transform", 9);
            case "Flow.Place.SetPosition":
                return PlaceSet(Call, MovePart.Position, "Position", 3);
            case "Flow.Place.SetRotation":
                return PlaceSet(Call, MovePart.Rotation, "Rotation", 3);
            case "Flow.Place.SetScale":
                return PlaceSet(Call, MovePart.Scale, "Scale", 3);
            case "Flow.Place.TransformOf":
            case "Flow.Place.GetTransform":
                return PlaceTransformResult(Call);
            case "Flow.Place.Find":
                return PlaceFind(Call);
            case "Flow.Place.GetChildren":
                return PlaceGetChildren(Call);
            case "Flow.Place.Bind":
                return PlaceBind(Call);
            case "Flow.Place.Unbind":
                return PlaceUnbind(Call);
            default:
                throw new FlowLibraryException("NoImplementation",
                    "This host does not implement " + Call.Name + ".");
        }
    }

    /**
     * @brief One Place Set, instant or smooth, one part or the whole pose.
     * @param Call The call: Object, the value Param, Seconds, Wait, Ease.
     * @param Parts Which parts this Set carries; a new Set of a part
     *        stops that part of a running move (its pending Wait call
     *        completes Ok, no Moved) and starts from where the object
     *        stands now; the other parts of a running move keep
     *        moving, and SetTransform stops all of them.
     * @param ValueParam The value Param's name, and the Moved Part word.
     * @param ComponentCount 3, or 9 for a Transform.
     * @return True synchronous: Seconds=0 applied at once, Moved
     *         fired, Wait or not; or a smooth move started with
     *         Wait=false, Moved to fire on arrival.  False pending:
     *         Wait=true and the move is running.
     */
    bool PlaceSet(LibraryCall Call, MovePart Parts, string ValueParam, int ComponentCount)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        GameObject Object;
        string ObjectKey = ResolveObjectKey(ObjectName, Call.Name,
            out Object);
        double[] Components = ParamComponents(Call, ValueParam, ComponentCount);
        double Seconds = ParamFloat(Call, "Seconds", 0.0);
        bool Wait = ParamBool(Call, "Wait", false);
        string Ease = ParamString(Call, "Ease", "Linear");
        if (Seconds < 0.0 || double.IsNaN(Seconds))
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Seconds must not be negative; " + Seconds + " was given.");
        if (!IsEase(Ease))
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Ease \"" + Ease + "\" is not Linear, EaseIn, EaseOut or EaseInOut.");

        Vector3 TargetPosition = Parts == MovePart.All || Parts == MovePart.Position
            ? new Vector3((float)Components[0], (float)Components[1], (float)Components[2])
            : Object.transform.position;
        int RotationAt = Parts == MovePart.All ? 3 : 0;
        Quaternion TargetRotation = Parts == MovePart.All || Parts == MovePart.Rotation
            ? Quaternion.Euler((float)Components[RotationAt],
                (float)Components[RotationAt + 1], (float)Components[RotationAt + 2])
            : Object.transform.rotation;
        int ScaleAt = Parts == MovePart.All ? 6 : 0;
        Vector3 TargetScale = Parts == MovePart.All || Parts == MovePart.Scale
            ? new Vector3((float)Components[ScaleAt],
                (float)Components[ScaleAt + 1], (float)Components[ScaleAt + 2])
            : Object.transform.localScale;

        StopOverlappingMoves(ObjectKey, Parts);
        if (Seconds == 0.0)
        {
            ApplyParts(Object, Parts, TargetPosition, TargetRotation, TargetScale);
            FireMoved(ObjectKey, ValueParam);
            return true;
        }
        Move Running = new Move();
        Running._ObjectName = ObjectKey;
        Running._Object = Object;
        Running._Parts = Parts;
        Running._StartPosition = Object.transform.position;
        Running._TargetPosition = TargetPosition;
        Running._StartRotation = Object.transform.rotation;
        Running._TargetRotation = TargetRotation;
        Running._StartScale = Object.transform.localScale;
        Running._TargetScale = TargetScale;
        Running._Seconds = Seconds;
        Running._Elapsed = 0.0;
        Running._Ease = Ease;
        Running._PendingCall = Wait ? Call : null;
        _Moves.Add(Running);
        return !Wait;
    }

    /**
     * @brief Answer TransformOf or GetTransform with the object's pose.
     * @param Call The call: Object, and on GetTransform the VarRef
     *        the DLL assigns -- this host never reads the VarRef,
     *        because the assignment, and taking the position three
     *        out of the pose when that variable is a Vector3D rather
     *        than a Transform, is the DLL's half of the seam.
     * @return True, always synchronous: the result is set before
     *         this returns, which is the whole contract of a
     *         value-returning call.
     * @note The pose crosses as a Transform64 -- transform.position,
     *       rotation Euler degrees as Unity reads them back,
     *       transform.localScale, the same nine numbers PoseComponents
     *       builds for a Bind Read push, at full precision so the DLL
     *       narrows to the receiving variable and nothing is rounded
     *       twice.  An Object that is not there throws
     *       FlowLibraryException NoValue (Ambiguous for a path
     *       matching more than one) and no result is set, so
     *       Flow hears the refusal and the variable or expression
     *       that asked keeps what it had.  A result the DLL itself
     *       refuses is likewise NoValue in words, never a silent
     *       true with nothing handed back.
     */
    bool PlaceTransformResult(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        GameObject Object = ResolveObject(ObjectName, Call.Name);
        FlowValue Pose = FlowValue.FromTransform64(PoseComponents(Object, true));
        if (!Call.SetResult(Pose))
            throw new FlowLibraryException("NoValue",
                Call.Name + " could not hand back the pose of \"" + ObjectName + "\": "
                + (_Flow == null ? "no Flow instance is attached." : _Flow.LastErrorText()));
        return true;
    }

    /**
     * @brief Bind one object to one variable, Read half host-side.
     * @param Call The call: Object, VarRef, Direction, Every.
     * @return True, always synchronous.
     * @note Read and Both record a binding here and push the object's
     *       current pose into the variable at once, inside this
     *       handler, before Bind returns: which pose shape is read
     *       from the variable itself -- a Transform variable gets all
     *       nine numbers, a Vector3D variable gets the position --
     *       and a VarRef naming neither, or nothing, refuses NoValue.
     *       Write records nothing here (the DLL dispatches its Sets);
     *       a Write re-Bind of a pair that was Read replaces the
     *       binding, dropping the Read half, as a duplicate Bind of
     *       the same Object and VarRef replaces in every direction.
     */
    bool PlaceBind(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        GameObject Object;
        string ObjectKey = ResolveObjectKey(ObjectName, Call.Name,
            out Object);
        string VarRef = ParamString(Call, "VarRef", "");
        string Direction = ParamString(Call, "Direction", "Read");
        double Every = ParamFloat(Call, "Every", 0.0);
        if (Direction != "Read" && Direction != "Write" && Direction != "Both")
            throw new FlowLibraryException("OutOfRange",
                "Flow.Place.Bind Direction \"" + Direction + "\" is not Read, Write or Both.");
        if (Every < 0.0 || double.IsNaN(Every))
            throw new FlowLibraryException("OutOfRange",
                "Flow.Place.Bind Every must not be negative; " + Every + " was given.");
        DropReadBinding(ObjectKey, VarRef);
        if (Direction == "Write")
            return true;
        if (_Flow == null)
            throw new FlowLibraryException("LibraryUnavailable",
                "Flow.Place.Bind has no Flow instance to push " + VarRef + " into.");
        FlowValue Variable = _Flow.GetVariable(VarRef);
        bool IsTransform = Variable.Type >= FlowType.Transform16
            && Variable.Type <= FlowType.Transform128;
        bool IsVector = Variable.Type >= FlowType.Vector3D16
            && Variable.Type <= FlowType.Vector3D128;
        if (Variable.Presence == FlowPresence.Missing || (!IsTransform && !IsVector))
            throw new FlowLibraryException("NoValue",
                "Flow.Place.Bind VarRef \"" + VarRef + "\" is not a Transform or Vector3D variable.");
        ReadBinding Binding = new ReadBinding();
        Binding._ObjectName = ObjectKey;
        Binding._VarRef = VarRef;
        Binding._Every = Every;
        Binding._IsTransform = IsTransform;
        Binding._LastPushTime = _Time;
        _ReadBindings.Add(Binding);
        if (!PushBinding(Binding, Object, true))
        {
            _ReadBindings.Remove(Binding);
            throw new FlowLibraryException("NoValue",
                "Flow.Place.Bind could not set " + VarRef + ": " + _Flow.LastErrorText());
        }
        return true;
    }

    /**
     * @brief Drop the Read binding of one pair, or of one object whole.
     * @param Call The call: Object, VarRef ("" for every binding of
     *        the object).
     * @return True, always: unbinding what is not bound is a no-op,
     *         an unknown object included, so cleanup code in Flow
     *         never needs to know whether a Bind ever landed.  The
     *         Write half is the DLL's table; this drops only the
     *         host's Read push.
     */
    bool PlaceUnbind(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        string VarRef = ParamString(Call, "VarRef", "");
        // Bind keyed its binding by the object's canonical key, so
        // Unbind by path or ObjectRef drops that same binding; the
        // literal spelling drops too, and neither resolving nor
        // matching is an error here, as the note above says.
        string ObjectKey = KeyForGiven(ObjectName);
        if (VarRef.Length == 0)
        {
            DropReadBindingsFor(ObjectKey);
            if (ObjectKey != ObjectName)
                DropReadBindingsFor(ObjectName);
        }
        else
        {
            DropReadBinding(ObjectKey, VarRef);
            if (ObjectKey != ObjectName)
                DropReadBinding(ObjectName, VarRef);
        }
        return true;
    }

    /**
     * @brief One Flow.Resources Call: Load and Unload, dispatched by the DLL.
     * @param Call The call: Name, Path, Wait, and Activate on Load.
     * @return True, always synchronous in this host: a primitive is
     *         created and a StreamingAssets file is checked on the
     *         spot, Wait or not, so the calling Task resumes in this
     *         Step and Loaded or Unloaded fires from the DLL as the
     *         completion lands.  An asynchronous production loader
     *         returns false here and completes the same call later.
     * @note The DLL reference-counts Loadables and dispatches Load
     *       only when the count goes 0 to 1 and Unload only 1 to 0,
     *       so a second Load of an already-loaded Name never reaches
     *       this host; Loaded still fires for it, from the DLL.
     */
    bool OnResourcesCall(LibraryCall Call)
    {
        switch (Call.Name)
        {
            case "Flow.Resources.Load":
                return ResourcesLoad(Call);
            case "Flow.Resources.Unload":
                return ResourcesUnload(Call);
            default:
                throw new FlowLibraryException("NoImplementation",
                    "This host does not implement " + Call.Name + ".");
        }
    }

    /**
     * @brief Resolve one Loadable Path and load it under its Name.
     * @param Call The call: Name, Path, Wait, Activate.
     * @return True loaded.  Refuses by throwing FlowLibraryException
     *         LoadFailed, in words, when the Path resolves to nothing
     *         this host knows.
     * @note Path "Tone/<Hz>[/<Seconds>]" generates a sine AudioClip
     *       (44100 Hz, enveloped, 1.0 seconds by default; Hz may be
     *       written A440 style; Hz 20 to 20000 and Seconds 0.05 to
     *       60, else LoadFailed in words), Path
     *       "Haptic/<Seconds>[/<Amplitude>]" records a haptic pattern
     *       (Seconds 0.05 to 60, Amplitude 0 to 1, 1 by default),
     *       Path "Video/<relative file>" loads that StreamingAssets
     *       file as video and prepares it so its length becomes
     *       known, and "Material/<ColorName>"
     *       or "Material/#RRGGBB" makes a plain material record of
     *       that sRGB color.  Path "Primitive/Cube" -- and Sphere, Capsule, Cylinder,
     *       Plane, Quad the same way -- creates that primitive, names
     *       it the Loadable Name, registers it under that Name so
     *       Flow.Place can move it at once, and sets it active or
     *       inactive as Activate says; an inactive object is still
     *       registered and placeable.  Any other Path is a file under
     *       Application.streamingAssetsPath, Path as written relative
     *       to it: the file must exist, its length is recorded
     *       (LoadedByteCount), and no object is created -- what a
     *       production host does with the bytes is its own business,
     *       Addressables or CDN later without Flow changing.  A Path
     *       climbing out of StreamingAssets with ".." is refused.
     *       A download Loadable (Section 17.7) is told apart by its
     *       ContainerPaths Param, never by parsing Path: those cache
     *       files were verified whole by the DLL, and LoadDownloaded
     *       opens them as AssetBundles.  No ContainerPaths, no
     *       download: the Section 17.6 behaviour above, unchanged.
     */
    bool ResourcesLoad(LibraryCall Call)
    {
        string Name = ParamString(Call, "Name", "");
        string Path = ParamString(Call, "Path", "");
        bool Activate = ParamBool(Call, "Activate", true);
        if (Name.Length == 0)
            throw new FlowLibraryException("LoadFailed", "A Loadable with no Name cannot load.");
        LoadedResource Already;
        if (_Loaded.TryGetValue(Name, out Already))
        {
            if (Already._Object != null)
                Already._Object.SetActive(Activate);
            return true;
        }
        string ContainerPaths = ParamString(Call, "ContainerPaths", "");
        if (ContainerPaths.Length > 0)
            return LoadDownloaded(Name, Path, Activate,
                ParamString(Call, "AssetPath", ""),
                ParamString(Call, "ContainerLocations", ""),
                ContainerPaths.Split('\n'));
        if (Path.StartsWith("Tone/", StringComparison.Ordinal))
            return LoadTone(Name, Path);
        if (Path.StartsWith("Haptic/", StringComparison.Ordinal))
            return LoadHaptic(Name, Path);
        if (Path.StartsWith("Video/", StringComparison.Ordinal))
            return LoadVideo(Name, Path);
        if (Path.StartsWith("Material/", StringComparison.Ordinal))
            return LoadMaterial(Name, Path);
        PrimitiveType Primitive;
        if (TryPrimitive(Path, out Primitive))
        {
            GameObject Created = GameObject.CreatePrimitive(Primitive);
            Created.name = Name;
            // The primitive's default material shader is stripped
            // from builds nothing references it in; dress it in
            // the shipped host material (see ShippedMaterialName).
            DressPrimitive(Created);
            if (!RegisterObject(Name, Created))
            {
                string Why = LastError;
                UnityEngine.Object.Destroy(Created);
                throw new FlowLibraryException("LoadFailed",
                    "Loadable \"" + Name + "\" (" + Path + ") could not register: " + Why);
            }
            Created.SetActive(Activate);
            LoadedResource Made = new LoadedResource();
            Made._Name = Name;
            Made._Path = Path;
            Made._Kind = "Primitive";
            Made._Object = Created;
            Made._ByteCount = 0;
            _Loaded[Name] = Made;
            return true;
        }
        if (Path.Length == 0 || Path.IndexOf("..") >= 0)
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path + "\" is not a path this host resolves.");
        string FullPath = System.IO.Path.Combine(Application.streamingAssetsPath, Path);
        if (!File.Exists(FullPath))
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path + "\" was not found under StreamingAssets.");
        LoadedResource Recorded = new LoadedResource();
        Recorded._Name = Name;
        Recorded._Path = Path;
        Recorded._Kind = "File";
        Recorded._Object = null;
        Recorded._ByteCount = new FileInfo(FullPath).Length;
        _Loaded[Name] = Recorded;
        return true;
    }

    /**
     * @brief Load one download Loadable from its verified containers (7a).
     * @param Name The Loadable Name.  @param Path As written in Flow.
     * @param Activate Set the instantiated object active or not.
     * @param AssetPath The asset path after ${Base}/, as dispatched.
     * @param Locations The container Locations, newline joined, for words.
     * @param Paths The container cache files, dependencies first.
     * @return True loaded.  Throws FlowLibraryException LoadFailed,
     *         in words, when a container will not open as an
     *         AssetBundle, when no container holds the asset, or
     *         when the object cannot register; every container
     *         taken on the way is released again first, so a failed
     *         Load holds nothing.  The digest was already verified
     *         DLL-side, so none of these is IntegrityFailed.
     * @note The asset is found by name across the containers: an
     *       exact asset-name match (case-insensitive, leading slash
     *       insignificant), else the single asset whose file name,
     *       with or without its extension, is AssetPath's last
     *       segment.  Several such assets is refused in words, never
     *       guessed.  A GameObject asset is instantiated and
     *       registered under Name; any other asset is kept on the
     *       record unregistered, and the log line says which
     *       happened.  The media kinds are decided from the asset
     *       itself, as Section 20 leaves the kind to the
     *       application: an AudioClip asset is playable Audio, a
     *       VideoClip asset is playable Video (prepared at load so
     *       its length becomes known), and a TextAsset whose text
     *       is "<Seconds>[,<Amplitude>]" is a Haptic pattern; a
     *       TextAsset that does not parse as one, and every other
     *       asset, stays a plain Bundle record, which Media.Play
     *       and Media.GetLength refuse in words.
     */
    bool LoadDownloaded(string Name, string Path, bool Activate,
        string AssetPath, string Locations, string[] Paths)
    {
        List<string> Taken = new List<string>();
        try
        {
            List<AssetBundle> Bundles = new List<AssetBundle>();
            long Bytes = 0;
            foreach (string One in Paths)
            {
                string CachePath = One.TrimEnd('\r');
                if (CachePath.Length == 0)
                    continue;
                AssetBundle Bundle = AcquireBundle(CachePath);
                if (Bundle == null)
                    throw new FlowLibraryException("LoadFailed",
                        "Loadable \"" + Name + "\" (" + Path + ") container \""
                        + CachePath + "\" would not open as an AssetBundle. "
                        + "Its size and digest already verified in the cache, "
                        + "so the file is whole; Unity cannot read its format "
                        + "(wrong engine, wrong Unity version, or not a bundle).");
                Taken.Add(CachePath);
                Bundles.Add(Bundle);
                if (File.Exists(CachePath))
                    Bytes += new FileInfo(CachePath).Length;
            }
            if (Bundles.Count == 0)
                throw new FlowLibraryException("LoadFailed",
                    "Loadable \"" + Name + "\" (" + Path
                    + ") arrived with no container cache path to open.");

            string Wanted = AssetPath.TrimStart('/');
            string Leaf = Wanted;
            int Slash = Leaf.LastIndexOf('/');
            if (Slash >= 0)
                Leaf = Leaf.Substring(Slash + 1);
            AssetBundle FoundIn = null;
            string FoundName = null;
            List<string> Near = new List<string>();
            foreach (AssetBundle Bundle in Bundles)
            {
                string[] Names = Bundle.GetAllAssetNames();
                if (Names == null)
                    continue;
                foreach (string AssetName in Names)
                {
                    string Held = AssetName.TrimStart('/');
                    if (string.Equals(Held, Wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        FoundIn = Bundle;
                        FoundName = AssetName;
                        break;
                    }
                    string HeldLeaf = Held;
                    int HeldSlash = HeldLeaf.LastIndexOf('/');
                    if (HeldSlash >= 0)
                        HeldLeaf = HeldLeaf.Substring(HeldSlash + 1);
                    int Dot = HeldLeaf.LastIndexOf('.');
                    string HeldStem = Dot > 0 ? HeldLeaf.Substring(0, Dot) : HeldLeaf;
                    if (string.Equals(HeldLeaf, Leaf, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(HeldStem, Leaf, StringComparison.OrdinalIgnoreCase))
                        Near.Add(AssetName);
                }
                if (FoundName != null)
                    break;
            }
            if (FoundName == null && Near.Count == 1)
            {
                FoundName = Near[0];
                foreach (AssetBundle Bundle in Bundles)
                {
                    string[] Names = Bundle.GetAllAssetNames();
                    if (Names != null && Array.IndexOf(Names, FoundName) >= 0)
                    {
                        FoundIn = Bundle;
                        break;
                    }
                }
            }
            if (FoundName == null || FoundIn == null)
                throw new FlowLibraryException("LoadFailed",
                    "Loadable \"" + Name + "\" (" + Path + ") asset \""
                    + AssetPath + "\" is in none of its containers ("
                    + Locations.Replace('\n', ',') + ")"
                    + (Near.Count > 1
                        ? "; " + Near.Count + " assets share its file name ("
                            + string.Join(", ", Near.ToArray())
                            + "), so none was guessed."
                        : "."));

            LoadedResource Made = new LoadedResource();
            Made._Name = Name;
            Made._Path = Path;
            Made._Kind = "Bundle";
            Made._ByteCount = Bytes;
            Made._ContainerPaths = Taken.ToArray();
            Made._AssetPath = AssetPath;
            GameObject Prefab = FoundIn.LoadAsset<GameObject>(FoundName);
            if (Prefab != null)
            {
                GameObject Created = UnityEngine.Object.Instantiate(Prefab);
                Created.name = Name;
                Made._Asset = Prefab;
                if (!RegisterObject(Name, Created))
                {
                    string Why = LastError;
                    UnityEngine.Object.Destroy(Created);
                    throw new FlowLibraryException("LoadFailed",
                        "Loadable \"" + Name + "\" (" + Path
                        + ") could not register: " + Why);
                }
                Created.SetActive(Activate);
                Made._Object = Created;
                Debug.Log("[RiverFlow] Loadable \"" + Name + "\" loaded from cache: asset \""
                    + FoundName + "\" instantiated and registered, "
                    + Taken.Count + " container(s), " + Bytes + " bytes, Activate="
                    + Activate + ".");
            }
            else
            {
                UnityEngine.Object Asset = FoundIn.LoadAsset<UnityEngine.Object>(FoundName);
                if (Asset == null)
                    throw new FlowLibraryException("LoadFailed",
                        "Loadable \"" + Name + "\" (" + Path + ") asset \""
                        + FoundName + "\" would not load from its container.");
                Made._Asset = Asset;
                string MediaNote = ClassifyBundleMedia(Made, Asset);
                Debug.Log("[RiverFlow] Loadable \"" + Name + "\" loaded from cache: asset \""
                    + FoundName + "\" is a " + Asset.GetType().Name
                    + ", not a GameObject, so it is held on the record "
                    + "unregistered" + MediaNote + "; " + Taken.Count
                    + " container(s), " + Bytes + " bytes.");
            }
            _Loaded[Name] = Made;
            return true;
        }
        catch
        {
            foreach (string CachePath in Taken)
                ReleaseBundle(CachePath);
            throw;
        }
    }

    /**
     * @brief Open one container, or take a count on the open one (7a).
     * @param CachePath The verified cache file.
     * @return The bundle, or null when Unity will not open the file;
     *         a null takes no count.
     */
    AssetBundle AcquireBundle(string CachePath)
    {
        AssetBundle Held;
        if (_Bundles.TryGetValue(CachePath, out Held) && Held != null)
        {
            _BundleCounts[CachePath] = _BundleCounts[CachePath] + 1;
            return Held;
        }
        if (!HasBundleHeader(CachePath))
            return null;
        AssetBundle Opened = AssetBundle.LoadFromFile(CachePath);
        if (Opened == null)
            return null;
        _Bundles[CachePath] = Opened;
        _BundleCounts[CachePath] = 1;
        return Opened;
    }

    /**
     * @brief Whether one cache file starts with a bundle signature.
     * @param CachePath The verified cache file.
     * @return True for UnityFS, UnityWeb or UnityRaw.  The DLL has
     *         already verified size and digest; this is the host's
     *         format gate, so a placeholder text container or a
     *         container for another engine is refused in words by
     *         LoadDownloaded instead of making Unity log archive
     *         header errors from LoadFromFile.
     */
    static bool HasBundleHeader(string CachePath)
    {
        try
        {
            byte[] Head = new byte[8];
            using (FileStream Stream = File.OpenRead(CachePath))
            {
                int Read = Stream.Read(Head, 0, Head.Length);
                if (Read < 7)
                    return false;
                string Magic = System.Text.Encoding.ASCII.GetString(Head, 0, Read);
                return Magic.StartsWith("UnityFS", StringComparison.Ordinal)
                    || Magic.StartsWith("UnityWeb", StringComparison.Ordinal)
                    || Magic.StartsWith("UnityRaw", StringComparison.Ordinal);
            }
        }
        catch
        {
            return false;
        }
    }

    /**
     * @brief Drop one host count on a container (Section 17.7, 7a).
     * @param CachePath The container cache file.
     * @note Bundle.Unload(true) only when the count reaches 0: a
     *       container another loaded record still holds stays open,
     *       and its assets stay alive with it.
     */
    void ReleaseBundle(string CachePath)
    {
        int Count;
        if (!_BundleCounts.TryGetValue(CachePath, out Count))
            return;
        if (Count > 1)
        {
            _BundleCounts[CachePath] = Count - 1;
            return;
        }
        _BundleCounts.Remove(CachePath);
        AssetBundle Held;
        if (_Bundles.TryGetValue(CachePath, out Held))
        {
            _Bundles.Remove(CachePath);
            if (Held != null)
                Held.Unload(true);
        }
    }

    /**
     * @brief Unload one Loadable: stop its use, destroy, drop the record.
     * @param Call The call: Name, Path, Wait.
     * @return True, always: unloading what is not loaded is a no-op,
     *         and Unloaded still fires from the DLL.  Scope decision
     *         4 host-side: a media record's playback stops first (no
     *         Finished, its Wait completing Ok, the queue advancing,
     *         a haptic buzz cut, a video player stopped), its
     *         playback source object and a video's load-time probe
     *         player are destroyed, and a Tone's generated clip is
     *         destroyed with it -- bundle Audio and Video clips
     *         belong to their bundle and go when the containers
     *         release below, never destroyed directly; a
     *         material's slots reset to their captured originals
     *         before the record goes; a created object's moves and
     *         fades stop, its Interaction registration and Read
     *         bindings drop, media sourced from it stops, it
     *         unregisters, and Unity destroys it.  A bundle record
     *         (Section 17.7) does the same, then releases its
     *         containers, Bundle.Unload(true) at host count 0.  A
     *         StreamingAssets record simply goes.  This can arrive synchronously
     *         inside FireLibraryEvent for Finished, when the DLL
     *         releases the implicit hold; the playback is already
     *         out of the table by then, so it finds a record to
     *         drop and nothing half-ended.
     */
    bool ResourcesUnload(LibraryCall Call)
    {
        string Name = ParamString(Call, "Name", "");
        LoadedResource Found;
        string Key;
        if (!TryLoadedRecord(Name, out Found, out Key))
            return true;
        Name = Key;
        _Loaded.Remove(Name);
        if (IsPlayableKind(Found._Kind))
        {
            Playback One;
            GameObject SourceObject = null;
            if (_Playbacks.TryGetValue(Name, out One))
            {
                SourceObject = One._SourceObject;
                EndPlayback(One, false);
            }
            if (SourceObject != null)
                UnityEngine.Object.Destroy(SourceObject);
            if (Found._VideoProbe != null)
                Found._VideoProbe.Stop();
            if (Found._VideoProbeObject != null)
                UnityEngine.Object.Destroy(Found._VideoProbeObject);
            if (Found._Kind == "Tone" && Found._Clip != null)
                UnityEngine.Object.Destroy(Found._Clip);
            // A bundle media record still holds its containers:
            // release them exactly as a plain bundle record does,
            // so Bundle.Unload(true) at host count 0 is what frees
            // a bundle clip, never a direct Destroy above.
            if (Found._ContainerPaths != null)
                foreach (string CachePath in Found._ContainerPaths)
                    ReleaseBundle(CachePath);
            return true;
        }
        if (Found._Kind == "Material")
        {
            foreach (LookState State in new List<LookState>(_Look.Values))
                for (int Index = 0; Index < State._Slots.Count; Index++)
                    if (State._Slots[Index]._MaterialName == Name)
                        ResetSlot(State, Index);
            if (Found._Material != null)
                UnityEngine.Object.Destroy(Found._Material);
            return true;
        }
        if (Found._Object != null)
        {
            StopMovesFor(Name);
            DropReadBindingsFor(Name);
            ForgetInteraction(Name);
            StopFadesFor(Name, -1, true);
            _Look.Remove(Name);
            StopMediaSourcedFrom(Name);
            _Objects.Remove(Name);
            UnityEngine.Object.Destroy(Found._Object);
        }
        // Section 17.7 slice 7a: the instance is destroyed first,
        // then the containers are released; a container another
        // loaded record still holds stays open (host count).
        if (Found._ContainerPaths != null)
            foreach (string CachePath in Found._ContainerPaths)
                ReleaseBundle(CachePath);
        return true;
    }

    /** @brief Stop every playback sourced from one object, no Finished. */
    void StopMediaSourcedFrom(string ObjectName)
    {
        foreach (Playback One in new List<Playback>(_Playbacks.Values))
            if (One._SourceName == ObjectName)
                EndPlayback(One, false);
    }

    /**
     * @brief Load one Tone Path as a generated sine clip (Layer 4c).
     * @param Name The Loadable Name.  @param Path Tone/<Hz>[/<Seconds>].
     * @return True loaded.  Throws LoadFailed in words for a Hz or
     *         Seconds outside its range or not a number at all.
     * @note 44100 Hz mono, amplitude 0.5, a raised-cosine envelope
     *       over the first and last tenth (at most 20 ms each) so
     *       the tone starts and ends without a click.  Hz may carry
     *       a leading A, A440 style, as the test writes it.
     */
    bool LoadTone(string Name, string Path)
    {
        string[] Parts = Path.Substring("Tone/".Length).Split('/');
        double Hz = 0.0;
        double Seconds = 1.0;
        string HzText = Parts.Length > 0 ? Parts[0] : "";
        if (HzText.Length > 1 && (HzText[0] == 'A' || HzText[0] == 'a')
            && char.IsDigit(HzText[1]))
            HzText = HzText.Substring(1);
        bool HzOk = Parts.Length >= 1 && Parts.Length <= 2
            && double.TryParse(HzText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out Hz);
        bool SecondsOk = Parts.Length < 2
            || double.TryParse(Parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out Seconds);
        if (!HzOk || !SecondsOk || Hz < 20.0 || Hz > 20000.0
            || Seconds < 0.05 || Seconds > 60.0)
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path
                + "\" is not Tone/<Hz>[/<Seconds>] with Hz 20 to 20000"
                + " and Seconds 0.05 to 60.");
        const int Rate = 44100;
        int Samples = Math.Max(1, (int)Math.Round(Seconds * Rate));
        float[] Data = new float[Samples];
        double Fade = Math.Min(0.02, Seconds * 0.1);
        for (int Index = 0; Index < Samples; Index++)
        {
            double At = (double)Index / Rate;
            double Envelope = 1.0;
            if (At < Fade)
                Envelope = 0.5 - 0.5 * Math.Cos(Math.PI * At / Fade);
            else if (Seconds - At < Fade)
                Envelope = 0.5 - 0.5 * Math.Cos(Math.PI * (Seconds - At) / Fade);
            Data[Index] = (float)(0.5 * Envelope
                * Math.Sin(2.0 * Math.PI * Hz * At));
        }
        AudioClip Clip = AudioClip.Create(Name, Samples, 1, Rate, false);
        Clip.SetData(Data, 0);
        LoadedResource Made = new LoadedResource();
        Made._Name = Name;
        Made._Path = Path;
        Made._Kind = "Tone";
        Made._Clip = Clip;
        Made._Duration = (double)Samples / Rate;
        _Loaded[Name] = Made;
        return true;
    }

    /**
     * @brief Load one Haptic Path as a controller buzz pattern.
     * @param Name The Loadable Name.
     * @param Path Haptic/<Seconds>[/<Amplitude>].
     * @return True loaded.  Throws LoadFailed in words for a
     *         Seconds or Amplitude outside its range or not a
     *         number at all, mirroring LoadTone's refusals.
     * @note Nothing is created at load: the pattern is its
     *       duration and amplitude, and Play sends the impulse to
     *       both XR controllers.  Amplitude 1 by default.
     */
    bool LoadHaptic(string Name, string Path)
    {
        string[] Parts = Path.Substring("Haptic/".Length).Split('/');
        double Seconds = 0.0;
        double Amplitude = 1.0;
        bool SecondsOk = Parts.Length >= 1 && Parts.Length <= 2
            && double.TryParse(Parts[0], NumberStyles.Float,
                CultureInfo.InvariantCulture, out Seconds);
        bool AmplitudeOk = Parts.Length < 2
            || double.TryParse(Parts[1], NumberStyles.Float,
                CultureInfo.InvariantCulture, out Amplitude);
        if (!SecondsOk || !AmplitudeOk || Seconds < 0.05
            || Seconds > 60.0 || Amplitude < 0.0 || Amplitude > 1.0)
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path
                + "\" is not Haptic/<Seconds>[/<Amplitude>] with"
                + " Seconds 0.05 to 60 and Amplitude 0 to 1.");
        LoadedResource Made = new LoadedResource();
        Made._Name = Name;
        Made._Path = Path;
        Made._Kind = "Haptic";
        Made._Duration = Seconds;
        Made._Amplitude = Amplitude;
        _Loaded[Name] = Made;
        return true;
    }

    /**
     * @brief Parse a haptic pattern written as text.
     * @param Text "<Seconds>[,<Amplitude>]", whitespace tolerated.
     * @param Seconds The pattern duration, 0.05 to 60.
     * @param Amplitude The pattern amplitude, 0 to 1, 1 when the
     *        text gives none.
     * @return True the whole text is one such pattern; false
     *         anything else, so a bundle TextAsset that is not a
     *         pattern stays a plain bundle record and is never
     *         half-read as one.
     */
    static bool TryParseHapticPattern(string Text, out double Seconds,
        out double Amplitude)
    {
        Seconds = 0.0;
        Amplitude = 1.0;
        if (Text == null)
            return false;
        string[] Parts = Text.Trim().Split(',');
        if (Parts.Length < 1 || Parts.Length > 2)
            return false;
        if (!double.TryParse(Parts[0].Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out Seconds))
            return false;
        if (Parts.Length == 2
            && !double.TryParse(Parts[1].Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out Amplitude))
            return false;
        return Seconds >= 0.05 && Seconds <= 60.0
            && Amplitude >= 0.0 && Amplitude <= 1.0;
    }

    /**
     * @brief Load one Video Path from StreamingAssets.
     * @param Name The Loadable Name.
     * @param Path Video/<relative StreamingAssets file>.
     * @return True loaded, preparing.  Throws LoadFailed in words
     *         when the file part is empty, climbs out with "..",
     *         or is not under StreamingAssets.
     * @note The load-time probe player prepares the file at once,
     *       so the record's duration -- and with it GetLength --
     *       becomes known when preparation completes; until then
     *       the duration is 0 and GetLength refuses NoValue in
     *       words rather than guessing.  This host has no display
     *       surface, so the probe and every playback run
     *       VideoRenderMode.APIOnly: the sound and the clock run,
     *       and no picture is shown anywhere.
     */
    bool LoadVideo(string Name, string Path)
    {
        string Relative = Path.Substring("Video/".Length);
        if (Relative.Length == 0 || Relative.IndexOf("..") >= 0)
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path
                + "\" is not Video/<relative StreamingAssets file>.");
        string FullPath = System.IO.Path.Combine(
            Application.streamingAssetsPath, Relative);
        if (!File.Exists(FullPath))
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path
                + "\" was not found under StreamingAssets.");
        LoadedResource Made = new LoadedResource();
        Made._Name = Name;
        Made._Path = Path;
        Made._Kind = "Video";
        Made._VideoUrl = FullPath;
        Made._ByteCount = new FileInfo(FullPath).Length;
        _Loaded[Name] = Made;
        PrepareVideoProbe(Made);
        return true;
    }

    /**
     * @brief Decide a bundle asset's media kind from the asset.
     * @param Made The bundle record being loaded; its kind and
     *        media fields are set here when the asset is media.
     * @param Asset The loaded non-GameObject asset.
     * @return A log-note fragment naming the playable kind, or ""
     *         when the asset is not media this host plays and the
     *         record stays a plain Bundle record.
     * @note An AudioClip is Audio with the clip held (the bundle
     *       owns it; Unload releases the containers and never
     *       destroys the clip directly), a VideoClip is Video
     *       likewise and is prepared at load so its length
     *       becomes known, and a TextAsset whose whole text is
     *       "<Seconds>[,<Amplitude>]" is a Haptic pattern.
     */
    string ClassifyBundleMedia(LoadedResource Made,
        UnityEngine.Object Asset)
    {
        AudioClip Audio = Asset as AudioClip;
        if (Audio != null)
        {
            Made._Kind = "Audio";
            Made._Clip = Audio;
            Made._Duration = Audio.length;
            return ", playable as Audio of " + Audio.length
                + " seconds";
        }
        VideoClip Video = Asset as VideoClip;
        if (Video != null)
        {
            Made._Kind = "Video";
            Made._VideoClip = Video;
            Made._Duration = Video.length;
            PrepareVideoProbe(Made);
            return ", playable as Video";
        }
        TextAsset Text = Asset as TextAsset;
        double Seconds;
        double Amplitude;
        if (Text != null
            && TryParseHapticPattern(Text.text, out Seconds,
                out Amplitude))
        {
            Made._Kind = "Haptic";
            Made._Duration = Seconds;
            Made._Amplitude = Amplitude;
            return ", playable as a Haptic pattern of " + Seconds
                + " seconds at amplitude " + Amplitude;
        }
        return "";
    }

    /**
     * @brief Prepare one Video record so its length becomes known.
     * @param Record The Video record, clip or StreamingAssets url.
     * @note The probe is a VideoPlayer on its own host object,
     *       APIOnly because this host has no display surface, its
     *       direct audio muted because preparing is not playing.
     *       When preparation completes the record's duration is
     *       the player's length (the clip's own length standing
     *       when the player reports none); a preparation error is
     *       logged in words and the duration stays unknown, so
     *       GetLength keeps refusing NoValue instead of inventing
     *       a length.  A probe that completes after a same-named
     *       record replaced its own writes nothing; one that
     *       completes synchronously inside Prepare, before a
     *       bundle record is stored, still lands its length.
     */
    void PrepareVideoProbe(LoadedResource Record)
    {
        if (_MediaRoot == null)
            _MediaRoot = new GameObject("RiverFlowMedia");
        GameObject ProbeObject =
            new GameObject("RiverFlowMediaLoad:" + Record._Name);
        ProbeObject.transform.SetParent(_MediaRoot.transform, false);
        VideoPlayer Probe = ProbeObject.AddComponent<VideoPlayer>();
        Probe.renderMode = VideoRenderMode.APIOnly;
        Probe.audioOutputMode = VideoAudioOutputMode.Direct;
        if (Record._VideoClip != null)
        {
            Probe.source = VideoSource.VideoClip;
            Probe.clip = Record._VideoClip;
        }
        else
        {
            Probe.source = VideoSource.Url;
            Probe.url = Record._VideoUrl;
        }
        Probe.SetDirectAudioMute(0, true);
        Record._VideoProbe = Probe;
        Record._VideoProbeObject = ProbeObject;
        LoadedResource Held = Record;
        Probe.prepareCompleted += delegate(VideoPlayer Player)
        {
            LoadedResource Current;
            if (_Loaded.TryGetValue(Held._Name, out Current)
                && Current != Held)
                return;
            if (Player.length > 0.0)
                Held._Duration = Player.length;
        };
        Probe.errorReceived += delegate(VideoPlayer Player,
            string Message)
        {
            Debug.LogError("[RiverFlow] Video Loadable \""
                + Held._Name + "\" (" + Held._Path
                + ") would not prepare: " + Message
                + " Its length stays unknown, so Flow.Media."
                + "GetLength refuses it until it can prepare.");
        };
        Probe.Prepare();
    }

    /**
     * @brief Load one Material Path as a plain material record (4b).
     * @param Name The Loadable Name.
     * @param Path Material/<ColorName> or Material/#RRGGBB.
     * @return True loaded.  Throws LoadFailed in words for a color
     *         this host does not know or no shader to build on.
     * @note Color names, case-insensitive: Black, Blue, Brown,
     *       Cyan, Gray, Green, Grey, Magenta, Orange, Pink, Purple,
     *       Red, White, Yellow.  The color is sRGB, written linear
     *       to _BaseColor and _Color alike, whichever the shader
     *       carries, so the record shows the same in URP and in
     *       the built-in pipeline.  Slots wear clones of it.
     */
    bool LoadMaterial(string Name, string Path)
    {
        string Wanted = Path.Substring("Material/".Length);
        Color Srgb;
        if (!TryNamedColor(Wanted, out Srgb))
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" Path \"" + Path
                + "\" is not Material/<ColorName> or Material/#RRGGBB"
                + " with a color this host knows.");
        Material Made = CreateHostMaterial();
        if (Made == null)
            throw new FlowLibraryException("LoadFailed",
                "Loadable \"" + Name + "\" (" + Path
                + ") found no shipped host material and no Lit, "
                + "Standard or Unlit shader to build on.");
        Made.name = Name;
        foreach (string Property in new string[] { "_BaseColor", "_Color" })
            if (Made.HasProperty(Property))
                Made.SetColor(Property, Srgb.linear);
        LoadedResource Record = new LoadedResource();
        Record._Name = Name;
        Record._Path = Path;
        Record._Kind = "Material";
        Record._Material = Made;
        _Loaded[Name] = Record;
        return true;
    }

    /** @brief One Material color word or #RRGGBB, as sRGB. */
    static bool TryNamedColor(string Wanted, out Color Srgb)
    {
        Srgb = Color.white;
        if (Wanted == null)
            return false;
        if (Wanted.StartsWith("#", StringComparison.Ordinal))
        {
            if (Wanted.Length != 7)
                return false;
            try
            {
                Srgb = new Color(
                    Convert.ToInt32(Wanted.Substring(1, 2), 16) / 255.0f,
                    Convert.ToInt32(Wanted.Substring(3, 2), 16) / 255.0f,
                    Convert.ToInt32(Wanted.Substring(5, 2), 16) / 255.0f, 1.0f);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
        switch (Wanted.ToLowerInvariant())
        {
            case "black": Srgb = new Color(0.0f, 0.0f, 0.0f, 1.0f); return true;
            case "blue": Srgb = new Color(0.0f, 0.0f, 1.0f, 1.0f); return true;
            case "brown": Srgb = new Color(0.6f, 0.3f, 0.1f, 1.0f); return true;
            case "cyan": Srgb = new Color(0.0f, 1.0f, 1.0f, 1.0f); return true;
            case "gray":
            case "grey": Srgb = new Color(0.5f, 0.5f, 0.5f, 1.0f); return true;
            case "green": Srgb = new Color(0.0f, 1.0f, 0.0f, 1.0f); return true;
            case "magenta": Srgb = new Color(1.0f, 0.0f, 1.0f, 1.0f); return true;
            case "orange": Srgb = new Color(1.0f, 0.5f, 0.0f, 1.0f); return true;
            case "pink": Srgb = new Color(1.0f, 0.75f, 0.8f, 1.0f); return true;
            case "purple": Srgb = new Color(0.5f, 0.0f, 0.5f, 1.0f); return true;
            case "red": Srgb = new Color(1.0f, 0.0f, 0.0f, 1.0f); return true;
            case "white": Srgb = new Color(1.0f, 1.0f, 1.0f, 1.0f); return true;
            case "yellow": Srgb = new Color(1.0f, 1.0f, 0.0f, 1.0f); return true;
            default: return false;
        }
    }

    /** @brief The primitive one "Primitive/..." Path names, if it names one. */
    static bool TryPrimitive(string Path, out PrimitiveType Primitive)
    {
        Primitive = PrimitiveType.Cube;
        if (Path == null || !Path.StartsWith("Primitive/", StringComparison.Ordinal))
            return false;
        switch (Path.Substring("Primitive/".Length))
        {
            case "Cube": Primitive = PrimitiveType.Cube; return true;
            case "Sphere": Primitive = PrimitiveType.Sphere; return true;
            case "Capsule": Primitive = PrimitiveType.Capsule; return true;
            case "Cylinder": Primitive = PrimitiveType.Cylinder; return true;
            case "Plane": Primitive = PrimitiveType.Plane; return true;
            case "Quad": Primitive = PrimitiveType.Quad; return true;
            default: return false;
        }
    }

    /**
     * @brief The marker an ObjectRef Param arrives as.
     * @note The DLL spells an ObjectRef given for an Object, Target
     *       or Source Param as this prefix and the host id Find or
     *       GetChildren handed out, in a String Param, so the seam
     *       needs no new Param shape: a name or path Flow wrote can
     *       never start with the control character, and this host
     *       resolves the marker by instance id alone, whatever the
     *       object is called or wherever it now stands.
     */
    const string ObjectRefMarkerPrefix = "\x01ObjectRef:";

    /**
     * @brief The object one library Param names, or its refusal.
     * @param ObjectName The Object, Target or Source Param as
     *        written: a registered name, a name or path matched as
     *        Flow.Place.Find matches, or an ObjectRef marker.
     * @param CallableName For the refusal's words.
     * @return The living object.  Throws FlowLibraryException
     *         Ambiguous when a name or path matches more than one
     *         object, NoValue when it matches none -- an empty or
     *         destroyed ObjectRef included, and a registered name
     *         whose object Unity destroyed, which unregisters
     *         itself on the way through FindObject.
     * @note This is the one resolution every library uses, so
     *       downloaded Flow that Finds its SitPoint and then names
     *       it by ObjectRef, by 'CaptainChair/SitPoint', or by the
     *       plain name when that is unique, reaches the same
     *       object in Place, Look, Media, Interaction and
     *       Character with no RegisterObject from C#.  A registered
     *       name is tried first and wins over a same-named scene
     *       object: the application naming an object is a stronger
     *       statement than the scene holding two of that name.
     */
    GameObject ResolveObject(string ObjectName, string CallableName)
    {
        GameObject Found;
        int MatchCount;
        if (TryResolveObject(ObjectName, out Found, out MatchCount))
            return Found;
        if (MatchCount > 1)
            throw new FlowLibraryException("Ambiguous",
                CallableName + " Object \"" + ObjectName + "\" matches "
                + MatchCount + " objects; a longer path names the "
                + "one wanted, and the Call does nothing.");
        if (IsObjectRefMarker(ObjectName))
            throw new FlowLibraryException("NoValue",
                CallableName + " was given an empty ObjectRef, or "
                + "one whose object has been destroyed.");
        throw new FlowLibraryException("NoValue",
            CallableName + " Object \"" + ObjectName
            + "\" is not registered and matches no object in the "
            + "scene.");
    }

    /**
     * @brief Resolve one Param without refusing: the shared half.
     * @param Given The Param as written; null and "" resolve to
     *        nothing, as an empty ObjectRef does.
     * @param Found The one object, when exactly one stands.
     * @param MatchCount How many objects the name or path matched:
     *        0 none, 1 the answer, more Ambiguous.  A marker
     *        answers 0 or 1, never more: an id is one object.
     * @return True exactly one object stands.
     */
    bool TryResolveObject(string Given, out GameObject Found,
        out int MatchCount)
    {
        Found = null;
        MatchCount = 0;
        if (string.IsNullOrEmpty(Given))
            return false;
        if (IsObjectRefMarker(Given))
        {
            Found = ObjectForMarker(Given);
            MatchCount = Found != null ? 1 : 0;
            return Found != null;
        }
        GameObject Registered = FindObject(Given);
        if (Registered != null)
        {
            Found = Registered;
            MatchCount = 1;
            return true;
        }
        List<GameObject> Matches = MatchPath(Given);
        MatchCount = Matches.Count;
        if (Matches.Count == 1)
        {
            Found = Matches[0];
            RememberObject(Found);
            return true;
        }
        return false;
    }

    /** @brief Whether one Param spelling is an ObjectRef marker. */
    static bool IsObjectRefMarker(string Given)
    {
        return Given != null && Given.StartsWith(
            ObjectRefMarkerPrefix, StringComparison.Ordinal);
    }

    /**
     * @brief The object one ObjectRef marker names, or null.
     * @note Known objects first, then the registry, then the scene
     *       search: an id this host handed out resolves even after
     *       the object left the loaded scenes' roots, and an id it
     *       never handed out still resolves when that object
     *       stands in the scene.  A destroyed object is null here,
     *       which is the empty ObjectRef the draft describes; an
     *       entity id Unity has since given a new object would
     *       name that new object, the stated edge of carrying
     *       identity as an id.  The marker text is the EntityId's
     *       raw 64-bit value in decimal (EntityId.ToULong), never
     *       read or interpreted, only handed back to FromULong.
     */
    GameObject ObjectForMarker(string Marker)
    {
        ulong RawId;
        if (!ulong.TryParse(Marker.Substring(
                ObjectRefMarkerPrefix.Length),
                NumberStyles.Integer, CultureInfo.InvariantCulture,
                out RawId))
            return null;
        EntityId Entity = EntityId.FromULong(RawId);
        GameObject Known;
        if (_KnownObjects.TryGetValue(Entity, out Known))
        {
            if (Known != null)
                return Known;
            _KnownObjects.Remove(Entity);
            return null;
        }
        foreach (GameObject One in SceneCandidates())
            if (One.GetEntityId() == Entity)
            {
                RememberObject(One);
                return One;
            }
        return null;
    }

    /**
     * @brief Remember one object an ObjectRef names, and its id.
     * @param Object The living object.
     * @return Its entity id as text, the ObjectRef's Id child:
     *         the raw 64-bit value in decimal, uninterpreted.
     */
    string RememberObject(GameObject Object)
    {
        EntityId Entity = Object.GetEntityId();
        _KnownObjects[Entity] = Object;
        return EntityId.ToULong(Entity).ToString(
            CultureInfo.InvariantCulture);
    }

    /**
     * @brief One living object as the ObjectRef Find hands back.
     * @param Object The living object.
     * @return Five children: Id (its entity id as text, also
     *         remembered so a later ObjectRef Param resolves by
     *         it), Exists true, Name (its scene name now), Path
     *         (its full path now, "/" first, a literal "/" in a
     *         name doubled, as Find spells it) and Transform (its
     *         current pose: world position, rotation Euler
     *         degrees, local scale, the PoseComponents numbers
     *         TransformOf answers).
     * @note A snapshot, taken now: Flow reads these members as
     *       they stand here until it Finds the object again, so
     *       a later move, rename or destroy does not change what
     *       an ObjectRef already handed out reads.  The empty
     *       ObjectRef is FlowValue.FromObjectRef("") -- Id "",
     *       Exists false, Name and Path "", Transform no value.
     */
    FlowValue ObjectRefOf(GameObject Object)
    {
        return FlowValue.FromObjectRef(RememberObject(Object),
            Object.name ?? "", FullPathOf(Object),
            PoseComponents(Object, true));
    }

    /**
     * @brief The key this host keeps one object's state under.
     * @param Object The resolved object.
     * @param Given How the Param spelled it.
     * @return The registered name when the object has one -- the
     *         spelling given, when that is the registered name --
     *         else its ObjectRef marker.  Moves, Look captures,
     *         Bindings and Interaction registrations keyed this
     *         way agree however Flow reached the object, and the
     *         Events that report an object report this key.
     */
    string CanonicalObjectKey(GameObject Object, string Given)
    {
        if (Given != null && FindObject(Given) == Object)
            return Given;
        string Best = null;
        foreach (string Name in new List<string>(_Objects.Keys))
            if (FindObject(Name) == Object
                && (Best == null
                    || string.CompareOrdinal(Name, Best) < 0))
                Best = Name;
        return Best ?? ObjectRefMarkerPrefix + RememberObject(Object);
    }

    /**
     * @brief Resolve one Param and answer its canonical key too.
     * @param Given The Param as written.
     * @param CallableName For the refusal's words.
     * @param Object The resolved object.
     * @return CanonicalObjectKey for it; refusals as ResolveObject.
     */
    string ResolveObjectKey(string Given, string CallableName,
        out GameObject Object)
    {
        Object = ResolveObject(Given, CallableName);
        return CanonicalObjectKey(Object, Given);
    }

    /**
     * @brief The canonical key for a spelling, refusing nothing.
     * @param Given A name, path or marker, or null.
     * @return The key when exactly one object stands, else the
     *         spelling itself: cleanup paths (Unbind, Unregister)
     *         drop by this key and by the literal spelling, and
     *         never error on what is not there.
     */
    string KeyForGiven(string Given)
    {
        GameObject Found;
        int MatchCount;
        return TryResolveObject(Given, out Found, out MatchCount)
            ? CanonicalObjectKey(Found, Given) : Given ?? "";
    }

    /**
     * @brief The object one canonical key stands for, or null.
     * @param Key A registered name or an ObjectRef marker, as
     *        CanonicalObjectKey spelled it.
     * @return The living object, or null when it is gone: a
     *         destroyed registered object unregisters itself, a
     *         destroyed known object prunes itself.
     */
    GameObject ObjectForKey(string Key)
    {
        if (Key == null)
            return null;
        GameObject Registered = FindObject(Key);
        if (Registered != null)
            return Registered;
        return IsObjectRefMarker(Key) ? ObjectForMarker(Key) : null;
    }

    /**
     * @brief Every object Find can match, each exactly once.
     * @return The loaded scenes' objects, roots recursively,
     *         inactive included, in scene order; then registered
     *         objects and known ObjectRef objects not already in
     *         that walk, so an object out of the roots -- a
     *         DontDestroyOnLoad object the application registered,
     *         a loaded primitive -- is still findable, and no
     *         object is counted twice for standing in two lists.
     * @note Deduplicated by entity id, which is also the
     *       ObjectRef identity: one id, one object, one match.
     */
    List<GameObject> SceneCandidates()
    {
        Dictionary<EntityId, GameObject> ById =
            new Dictionary<EntityId, GameObject>();
        List<GameObject> Ordered = new List<GameObject>();
        for (int SceneIndex = 0;
            SceneIndex < UnityEngine.SceneManagement.SceneManager
                .sceneCount;
            SceneIndex++)
        {
            UnityEngine.SceneManagement.Scene One =
                UnityEngine.SceneManagement.SceneManager
                    .GetSceneAt(SceneIndex);
            if (!One.IsValid() || !One.isLoaded)
                continue;
            foreach (GameObject Root in One.GetRootGameObjects())
                CollectSubtree(Root, ById, Ordered);
        }
        foreach (string Name in new List<string>(_Objects.Keys))
        {
            GameObject Registered = FindObject(Name);
            if (Registered != null)
                CollectOne(Registered, ById, Ordered);
        }
        foreach (EntityId Entity in
            new List<EntityId>(_KnownObjects.Keys))
        {
            GameObject Known = _KnownObjects[Entity];
            if (Known == null)
                _KnownObjects.Remove(Entity);
            else
                CollectOne(Known, ById, Ordered);
        }
        return Ordered;
    }

    /** @brief One object into the candidate lists, once by entity id. */
    static void CollectOne(GameObject Object,
        Dictionary<EntityId, GameObject> ById,
        List<GameObject> Ordered)
    {
        EntityId Entity = Object.GetEntityId();
        if (ById.ContainsKey(Entity))
            return;
        ById[Entity] = Object;
        Ordered.Add(Object);
    }

    /**
     * @brief One root and everything below it, preorder.
     * @note Iterative, so a deep hierarchy cannot overflow the
     *       stack, and children in scene order, inactive ones
     *       included: GetChild answers every child, active or not.
     */
    static void CollectSubtree(GameObject Root,
        Dictionary<EntityId, GameObject> ById,
        List<GameObject> Ordered)
    {
        if (Root == null)
            return;
        List<GameObject> Stack = new List<GameObject>();
        Stack.Add(Root);
        while (Stack.Count > 0)
        {
            GameObject One = Stack[Stack.Count - 1];
            Stack.RemoveAt(Stack.Count - 1);
            if (One == null)
                continue;
            CollectOne(One, ById, Ordered);
            Transform Walk = One.transform;
            for (int Index = Walk.childCount - 1; Index >= 0; Index--)
                Stack.Add(Walk.GetChild(Index).gameObject);
        }
    }

    /**
     * @brief Every object one Find path matches, scene order.
     * @param Path The path as Flow wrote it.
     * @return The matches: one name matches that name wherever it
     *         stands; a relative path matches at any depth, its
     *         last name the object and each name before it the
     *         parent of the next; a leading "/" anchors the first
     *         name at a scene root; "..." between names matches
     *         any number of levels, none included; "//" is a
     *         literal "/" inside one name.  Case-sensitive, as
     *         identifiers are.  An empty path matches nothing.
     * @note Matching is against the object's own scene names, its
     *       ancestors included -- never against registered names,
     *       which are the application's spellings, not the scene's.
     */
    List<GameObject> MatchPath(string Path)
    {
        List<GameObject> Matches = new List<GameObject>();
        if (string.IsNullOrEmpty(Path))
            return Matches;
        bool Anchored;
        List<string> Segments = ParsePath(Path, out Anchored);
        if (Segments.Count == 0)
            return Matches;
        foreach (GameObject One in SceneCandidates())
            if (PathMatches(Segments, Anchored, ChainNames(One)))
                Matches.Add(One);
        return Matches;
    }

    /**
     * @brief One path split into its names, "//" kept literal.
     * @param Path The path as written.
     * @param Anchored True a leading single "/" anchored it at a
     *        scene root; a leading "//" is a literal slash starting
     *        the first name, not an anchor.
     * @return The segments in order, "..." standing as itself.
     */
    static List<string> ParsePath(string Path, out bool Anchored)
    {
        Anchored = Path.Length > 1 && Path[0] == '/' && Path[1] != '/'
            || Path == "/";
        List<string> Segments = new List<string>();
        System.Text.StringBuilder Current =
            new System.Text.StringBuilder();
        int Index = Anchored ? 1 : 0;
        while (Index < Path.Length)
        {
            if (Path[Index] == '/')
            {
                if (Index + 1 < Path.Length && Path[Index + 1] == '/')
                {
                    Current.Append('/');
                    Index += 2;
                    continue;
                }
                Segments.Add(Current.ToString());
                Current.Length = 0;
                Index++;
                continue;
            }
            Current.Append(Path[Index]);
            Index++;
        }
        Segments.Add(Current.ToString());
        if (Anchored && Segments.Count == 1
            && Segments[0].Length == 0)
            Segments.Clear();
        return Segments;
    }

    /** @brief One object's names, scene root first, itself last. */
    static List<string> ChainNames(GameObject Object)
    {
        List<string> Names = new List<string>();
        for (Transform Walk = Object.transform; Walk != null;
            Walk = Walk.parent)
            Names.Add(Walk.gameObject.name ?? "");
        Names.Reverse();
        return Names;
    }

    /** @brief One object's full path, "/" first, slashes doubled. */
    static string FullPathOf(GameObject Object)
    {
        List<string> Names = ChainNames(Object);
        for (int Index = 0; Index < Names.Count; Index++)
            Names[Index] = Names[Index].Replace("/", "//");
        return "/" + string.Join("/", Names);
    }

    /**
     * @brief Whether one parsed path matches one name chain.
     * @param Segments The path's names, "..." among them.
     * @param Anchored True the first segment must be the root.
     * @param Chain The object's names, root first, itself last:
     *        the match must end at the object itself, so a
     *        relative path is a suffix of the chain and an
     *        anchored path is the whole of it, "..." eating any
     *        number of chain names, none included.
     */
    static bool PathMatches(List<string> Segments, bool Anchored,
        List<string> Chain)
    {
        int[,] Memo = new int[Segments.Count + 1, Chain.Count + 1];
        for (int Row = 0; Row <= Segments.Count; Row++)
            for (int Column = 0; Column <= Chain.Count; Column++)
                Memo[Row, Column] = -1;
        if (Anchored)
            return MatchAt(Segments, Chain, 0, 0, Memo);
        for (int Start = 0; Start <= Chain.Count; Start++)
            if (MatchAt(Segments, Chain, 0, Start, Memo))
                return true;
        return false;
    }

    /** @brief PathMatches from one segment and chain position. */
    static bool MatchAt(List<string> Segments, List<string> Chain,
        int SegmentAt, int ChainAt, int[,] Memo)
    {
        if (Memo[SegmentAt, ChainAt] >= 0)
            return Memo[SegmentAt, ChainAt] == 1;
        bool Matched;
        if (SegmentAt == Segments.Count)
            Matched = ChainAt == Chain.Count;
        else if (Segments[SegmentAt] == "...")
        {
            Matched = false;
            for (int Skip = ChainAt; Skip <= Chain.Count; Skip++)
                if (MatchAt(Segments, Chain, SegmentAt + 1, Skip,
                        Memo))
                {
                    Matched = true;
                    break;
                }
        }
        else
            Matched = ChainAt < Chain.Count
                && Segments[SegmentAt] == Chain[ChainAt]
                && MatchAt(Segments, Chain, SegmentAt + 1,
                    ChainAt + 1, Memo);
        Memo[SegmentAt, ChainAt] = Matched ? 1 : 0;
        return Matched;
    }

    /**
     * @brief Answer Flow.Place.Find with one ObjectRef.
     * @param Call The call: Path, a String.
     * @return True, always synchronous: exactly one match hands
     *         back its ObjectRef -- Id, Exists, Name, Path and
     *         its current Transform, the five children the C API
     *         carries -- no match hands back the empty ObjectRef
     *         (Id "", Exists false, Name and Path "", Transform
     *         no value) and no Error, so Flow tests Exists, as
     *         the draft says.  More than one match throws Ambiguous,
     *         which completes the Call false with that Kind and
     *         the matching full paths in words; the empty
     *         ObjectRef the draft gives then is the DLL's half of
     *         the seam, as assigning GetTransform's VarRef is.
     */
    bool PlaceFind(LibraryCall Call)
    {
        string Path = ParamString(Call, "Path", "");
        List<GameObject> Matches = MatchPath(Path);
        if (Matches.Count > 1)
        {
            List<string> Paths = new List<string>();
            foreach (GameObject One in Matches)
                Paths.Add(FullPathOf(One));
            throw new FlowLibraryException("Ambiguous",
                Call.Name + " Path \"" + Path + "\" matches "
                + Matches.Count + " objects: "
                + string.Join(", ", Paths)
                + ". A longer path names the one wanted.");
        }
        FlowValue Answer = Matches.Count == 1
            ? ObjectRefOf(Matches[0])
            : FlowValue.FromObjectRef("");
        if (!Call.SetResult(Answer))
            throw new FlowLibraryException("NoValue",
                Call.Name + " could not hand back the ObjectRef for \""
                + Path + "\": " + (_Flow == null
                    ? "no Flow instance is attached."
                    : _Flow.LastErrorText()));
        return true;
    }

    /**
     * @brief Answer Flow.Place.GetChildren with ObjectRefs.
     * @param Call The call: Object (a name, a path or an
     *        ObjectRef), VarRef, All (false).
     * @return True, always synchronous: the children, in scene
     *         order, inactive included, hand back as an array of
     *         ObjectRef through SetResult, each child the same
     *         five children Find hands back (Id, Exists, Name,
     *         Path, current Transform), and the DLL assigns it
     *         to the VarRef array -- its Size and MaxSize refusal,
     *         OutOfRange with the array unchanged, is the DLL's
     *         half, as GetTransform's assignment is.  With All
     *         true every object below Object stands in the array,
     *         each followed by its own children, preorder.  No
     *         children is an empty array, not an error.  An Object
     *         that is not there throws NoValue, an ambiguous one
     *         Ambiguous, and a result the DLL refuses -- a VarRef
     *         that is not an array of ObjectRef -- is NoValue in
     *         the DLL's own words.
     */
    bool PlaceGetChildren(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        GameObject Object = ResolveObject(ObjectName, Call.Name);
        string VarRef = ParamString(Call, "VarRef", "");
        if (VarRef.Length == 0)
            throw new FlowLibraryException("NoValue",
                Call.Name + " was given no VarRef array to set.");
        bool All = ParamBool(Call, "All", false);
        List<GameObject> Children = new List<GameObject>();
        CollectChildren(Object, All, Children);
        FlowValue[] Items = new FlowValue[Children.Count];
        for (int Index = 0; Index < Children.Count; Index++)
            Items[Index] = ObjectRefOf(Children[Index]);
        if (!Call.SetResult(FlowValue.FromArray(
                FlowType.ObjectRef, Items)))
            throw new FlowLibraryException("NoValue",
                Call.Name + " could not set " + VarRef + ": "
                + (_Flow == null
                    ? "no Flow instance is attached."
                    : _Flow.LastErrorText()));
        return true;
    }

    /**
     * @brief One object's children into a list, scene order.
     * @param Object Whose children.
     * @param All True every descendant, preorder -- each child
     *        followed by its own children; false direct children
     *        alone.  Inactive children stand in both readings.
     * @param Into Where they go, appended.
     */
    static void CollectChildren(GameObject Object, bool All,
        List<GameObject> Into)
    {
        Transform Walk = Object.transform;
        for (int Index = 0; Index < Walk.childCount; Index++)
        {
            GameObject Child = Walk.GetChild(Index).gameObject;
            if (Child == null)
                continue;
            Into.Add(Child);
            if (All)
                CollectChildren(Child, true, Into);
        }
    }

    /** @brief Put the carried parts of one pose on an object, exactly. */
    static void ApplyParts(GameObject Object, MovePart Parts,
        Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
        if ((Parts & MovePart.Position) != 0)
            Object.transform.position = Position;
        if ((Parts & MovePart.Rotation) != 0)
            Object.transform.rotation = Rotation;
        if ((Parts & MovePart.Scale) != 0)
            Object.transform.localScale = Scale;
    }

    /**
     * @brief One move at one eased fraction of its way.
     * @param Running The move; its start was captured when it began.
     * @param Fraction Eased, 0 to 1; 1 puts the exact target on, so
     *        endpoints are the numbers Flow asked for, and rotation
     *        Slerps the shortest turn between the two orientations.
     */
    static void ApplyMove(Move Running, double Fraction)
    {
        float At = (float)Fraction;
        ApplyParts(Running._Object, Running._Parts,
            Vector3.Lerp(Running._StartPosition, Running._TargetPosition, At),
            Quaternion.Slerp(Running._StartRotation, Running._TargetRotation, At),
            Vector3.Lerp(Running._StartScale, Running._TargetScale, At));
    }

    /** @brief Whether one Ease word is one of the four declared. */
    static bool IsEase(string Ease)
    {
        return Ease == "Linear" || Ease == "EaseIn"
            || Ease == "EaseOut" || Ease == "EaseInOut";
    }

    /**
     * @brief One Ease curve at one fraction of the Seconds.
     * @param Ease Linear, EaseIn, EaseOut or EaseInOut; the quadratic
     *        curves, exact at both ends: EaseIn is Fraction squared,
     *        EaseOut its mirror, EaseInOut the two joined at the
     *        midpoint, where it passes exactly halfway.
     * @param Fraction 0 to 1, clamped here so a long frame lands on
     *        the target and never past it.
     * @return The eased fraction.
     */
    static double EaseFraction(string Ease, double Fraction)
    {
        double At = Fraction < 0.0 ? 0.0 : Fraction > 1.0 ? 1.0 : Fraction;
        switch (Ease)
        {
            case "EaseIn":
                return At * At;
            case "EaseOut":
                return 1.0 - (1.0 - At) * (1.0 - At);
            case "EaseInOut":
                return At < 0.5 ? 2.0 * At * At
                    : 1.0 - Math.Pow(-2.0 * At + 2.0, 2.0) / 2.0;
            default:
                return At;
        }
    }

    /** @brief The Moved Part word for the parts one move carried. */
    static string PartName(MovePart Parts)
    {
        if (Parts == MovePart.Position)
            return "Position";
        if (Parts == MovePart.Rotation)
            return "Rotation";
        if (Parts == MovePart.Scale)
            return "Scale";
        return "Transform";
    }

    /**
     * @brief Fire Flow.Place.Moved for one arrival, instant ones included.
     * @param ObjectName The object that arrived.
     * @param Part "Position", "Rotation", "Scale" or "Transform".
     * @note Fired before the pending Wait call completes, and for a
     *       Wait=false move and a Seconds=0 Set alike: Moved says the
     *       object is there, however it got there.  A stopped move
     *       never reaches here.  A refusal from the DLL is logged, not
     *       thrown: the object has arrived either way.
     */
    void FireMoved(string ObjectName, string Part)
    {
        if (_Flow == null || _Flow.IsDisposed)
            return;
        bool Fired = _Flow.FireLibraryEvent("Flow.Place.Moved",
            new FlowNamedValue("Object", FlowValue.FromString(ObjectName)),
            new FlowNamedValue("Part", FlowValue.FromString(Part)));
        if (!Fired)
            Debug.LogError("[RiverFlow] Flow.Place.Moved(" + ObjectName + ", " + Part
                + ") was refused: " + _Flow.LastErrorText());
    }

    /** @brief Answer one move's pending Wait call Ok, once, if it has one. */
    static void CompletePending(Move One)
    {
        if (One._PendingCall != null)
        {
            One._PendingCall.Complete(true, "", "");
            One._PendingCall = null;
        }
    }

    /**
     * @brief Stop the carried parts of one object's running moves.
     * @param ObjectName The object a new Set is placing.
     * @param Parts The parts the new Set carries; a running move
     *        loses those parts and keeps the rest moving, and a move
     *        left with no parts stops whole, its pending Wait call
     *        completing Ok and no Moved firing for it.  A move that
     *        keeps parts keeps its pending call too: it completes
     *        when what is left of it arrives.
     */
    void StopOverlappingMoves(string ObjectName, MovePart Parts)
    {
        foreach (Move One in new List<Move>(_Moves))
        {
            if (One._ObjectName != ObjectName || (One._Parts & Parts) == 0)
                continue;
            One._Parts &= ~Parts;
            if (One._Parts == MovePart.None)
            {
                _Moves.Remove(One);
                CompletePending(One);
            }
        }
    }

    /** @brief Stop every move of one object, pending calls completing Ok. */
    void StopMovesFor(string ObjectName)
    {
        foreach (Move One in new List<Move>(_Moves))
        {
            if (One._ObjectName != ObjectName)
                continue;
            _Moves.Remove(One);
            CompletePending(One);
        }
    }

    /** @brief Drop one Read binding, if it is there. */
    void DropReadBinding(string ObjectName, string VarRef)
    {
        _ReadBindings.RemoveAll(Binding =>
            Binding._ObjectName == ObjectName && Binding._VarRef == VarRef);
    }

    /** @brief Drop every Read binding of one object. */
    void DropReadBindingsFor(string ObjectName)
    {
        _ReadBindings.RemoveAll(Binding => Binding._ObjectName == ObjectName);
    }

    /**
     * @brief Push every Read binding whose pose changed and whose time came.
     * @note Every is the minimum seconds between pushes of one
     *       binding; 0 pushes on any change, this frame.  A change
     *       inside the window sets the trailing flag and the push
     *       happens when the window ends, latest pose, even if the
     *       object stopped inside the window -- the trailing update
     *       is guaranteed as long as Update keeps being called.  A
     *       pose that returns to the last pushed value clears the
     *       flag: nothing is owed.  A push the DLL refuses (the
     *       variable is gone) drops the binding with a Console line
     *       rather than refusing every frame forever.
     */
    void PushReadBindings()
    {
        if (_Flow == null)
            return;
        foreach (ReadBinding Binding in new List<ReadBinding>(_ReadBindings))
        {
            GameObject Object = ObjectForKey(Binding._ObjectName);
            if (Object == null)
            {
                _ReadBindings.Remove(Binding);
                continue;
            }
            double[] Now = PoseComponents(Object, Binding._IsTransform);
            if (SameComponents(Now, Binding._LastComponents))
            {
                Binding._TrailingPending = false;
                continue;
            }
            if (Binding._Every > 0.0 && _Time - Binding._LastPushTime < Binding._Every)
            {
                Binding._TrailingPending = true;
                continue;
            }
            if (!PushBinding(Binding, Object, false))
            {
                Debug.LogError("[RiverFlow] Bind Read push of " + Binding._VarRef
                    + " for \"" + Binding._ObjectName + "\" was refused and the binding "
                    + "dropped: " + _Flow.LastErrorText());
                _ReadBindings.Remove(Binding);
            }
        }
    }

    /**
     * @brief Set one binding's variable to the object's pose now.
     * @param Binding The binding; its last-pushed pose and time are
     *        updated only when the set takes.
     * @param Object The bound object, living.
     * @param Force Push even when the pose equals the last push: the
     *        immediate sync on Bind, which Flow is owed whether or
     *        not the variable already held those numbers.
     * @return True the variable holds the pose now.
     */
    bool PushBinding(ReadBinding Binding, GameObject Object, bool Force)
    {
        double[] Now = PoseComponents(Object, Binding._IsTransform);
        if (!Force && SameComponents(Now, Binding._LastComponents))
        {
            Binding._TrailingPending = false;
            return true;
        }
        FlowValue Pose = Binding._IsTransform
            ? FlowValue.FromTransform32(Now)
            : FlowValue.FromVector3D32(Now[0], Now[1], Now[2]);
        if (!_Flow.SetVariable(Binding._VarRef, Pose))
            return false;
        Binding._LastComponents = Now;
        Binding._LastPushTime = _Time;
        Binding._TrailingPending = false;
        return true;
    }

    /**
     * @brief One object's pose as flat numbers, Transform or position.
     * @param Object The object.
     * @param IsTransform True all nine: position, rotation Euler
     *        degrees as Unity reads them back, scale.  False the
     *        position three.
     * @return The components, in Flow's declared order.
     */
    static double[] PoseComponents(GameObject Object, bool IsTransform)
    {
        Vector3 At = Object.transform.position;
        if (!IsTransform)
            return new double[] { At.x, At.y, At.z };
        Vector3 Turn = Object.transform.eulerAngles;
        Vector3 Size = Object.transform.localScale;
        return new double[]
        {
            At.x, At.y, At.z, Turn.x, Turn.y, Turn.z, Size.x, Size.y, Size.z
        };
    }

    /** @brief Whether two poses are the same numbers, exactly. */
    static bool SameComponents(double[] Left, double[] Right)
    {
        if (Left == null || Right == null || Left.Length != Right.Length)
            return false;
        for (int Index = 0; Index < Left.Length; Index++)
            if (Left[Index] != Right[Index])
                return false;
        return true;
    }

    /**
     * @brief Forget one name whose object Unity has destroyed.
     * @param Name The registered name.
     * @note Moves and fades stop without Moved or Faded, pending
     *       Wait calls complete Ok, Read bindings and the
     *       Interaction registration drop with no Untouched, media
     *       sourced from it stops, and a loaded record of the name drops
     *       with it so a later Load creates the object again.  The
     *       name itself is free: a recreated object registered under
     *       it is a new object, inheriting nothing.
     */
    void ForgetDestroyed(string Name)
    {
        StopMovesFor(Name);
        DropReadBindingsFor(Name);
        ForgetInteraction(Name);
        StopFadesFor(Name, -1, true);
        _Look.Remove(Name);
        ForgetCharacter(Name);
        StopMediaSourcedFrom(Name);
        _Objects.Remove(Name);
        _Loaded.Remove(Name);
    }

    /** @brief Unregister every name whose object has been destroyed. */
    void PruneDestroyed()
    {
        foreach (string Name in new List<string>(_Objects.Keys))
        {
            GameObject Found;
            if (_Objects.TryGetValue(Name, out Found) && Found == null)
                ForgetDestroyed(Name);
        }
    }

    /**
     * @brief One Flow.Interaction Call: Register or Unregister (4b).
     * @param Call The call: Object, dispatched by the DLL only on
     *        the 0-to-1 and 1-to-0 owner crossings, so this host
     *        never counts owners.  Registering a name with no
     *        registered GameObject is taken anyway: the name is
     *        Flow-registered, it simply touches and clicks nothing
     *        until an object of that name stands in the registry.
     *        A name or path that does match one object, and an
     *        ObjectRef, register under that object's canonical
     *        key, so touch and Clicked report the one object
     *        however Flow reached it; an ambiguous path refuses
     *        Ambiguous and registers nothing, and an empty or
     *        destroyed ObjectRef refuses NoValue.
     * @return True, always synchronous.
     */
    bool OnInteractionCall(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        switch (Call.Name)
        {
            case "Flow.Interaction.Register":
            {
                string ObjectKey = InteractionKey(ObjectName,
                    Call.Name);
                if (!_InteractionOrder.Contains(ObjectKey))
                    _InteractionOrder.Add(ObjectKey);
                return true;
            }
            case "Flow.Interaction.Unregister":
            {
                string ObjectKey = KeyForGiven(ObjectName);
                ForgetInteraction(ObjectKey);
                if (ObjectKey != ObjectName)
                    ForgetInteraction(ObjectName);
                return true;
            }
            default:
                throw new FlowLibraryException("NoImplementation",
                    "This host does not implement " + Call.Name + ".");
        }
    }

    /**
     * @brief The Interaction key one Register Param stands under.
     * @param Given The Object Param as written.
     * @param CallableName For the refusal's words.
     * @return The canonical key when one object matches, the
     *         spelling itself when none does -- forward
     *         registration, taken anyway as before.  Ambiguous
     *         and empty-or-destroyed ObjectRef refuse, as every
     *         other library's Object Param does.
     */
    string InteractionKey(string Given, string CallableName)
    {
        GameObject Found;
        int MatchCount;
        if (TryResolveObject(Given, out Found, out MatchCount))
            return CanonicalObjectKey(Found, Given);
        if (MatchCount > 1 || IsObjectRefMarker(Given))
            ResolveObject(Given, CallableName);
        return Given;
    }

    /** @brief Whether Flow has this name Interaction-registered. */
    public bool IsInteractionRegistered(string Name)
    {
        return Name != null && _InteractionOrder.Contains(Name);
    }

    /**
     * @brief Drop one Interaction registration, silently (4b).
     * @param Name The name; its contacts are forgotten with no
     *        Untouched, the spec's exception for unregistering or
     *        removing an object while it touches.
     */
    void ForgetInteraction(string Name)
    {
        _InteractionOrder.Remove(Name);
        List<string> Gone = new List<string>();
        foreach (string Key in _Contacts.Keys)
            if (PairHas(Key, Name))
                Gone.Add(Key);
        foreach (string Key in Gone)
            _Contacts.Remove(Key);
        Gone.Clear();
        foreach (string Key in _BoundsPairs)
            if (PairHas(Key, Name))
                Gone.Add(Key);
        foreach (string Key in Gone)
            _BoundsPairs.Remove(Key);
        if (_MouseDownObject == Name)
            _MouseDownObject = null;
    }

    /** @brief The unordered contact key of two names. */
    static string PairKey(string A, string B)
    {
        return string.CompareOrdinal(A, B) <= 0
            ? A + "\0" + B : B + "\0" + A;
    }

    /** @brief Whether one contact key names this object. */
    static bool PairHas(string Key, string Name)
    {
        int At = Key.IndexOf('\0');
        return At > 0 && (Key.Substring(0, At) == Name
            || Key.Substring(At + 1) == Name);
    }

    /**
     * @brief Count one contact in; Touched on the 0-to-1 crossing.
     * @param A First name, as the Event reports it.
     * @param B Second name.
     */
    void AddContact(string A, string B)
    {
        string Key = PairKey(A, B);
        int Count;
        _Contacts.TryGetValue(Key, out Count);
        _Contacts[Key] = Count + 1;
        if (Count == 0)
            FireInteraction("Flow.Interaction.Touched", A, B, null);
    }

    /**
     * @brief Count one contact out; Untouched on the 1-to-0 crossing.
     * @param A First name, as the Event reports it.
     * @param B Second name.
     * @return True a contact was counted out; false there was none.
     */
    bool RemoveContact(string A, string B)
    {
        string Key = PairKey(A, B);
        int Count;
        if (!_Contacts.TryGetValue(Key, out Count) || Count <= 0)
            return false;
        if (Count == 1)
        {
            _Contacts.Remove(Key);
            FireInteraction("Flow.Interaction.Untouched", A, B, null);
        }
        else
            _Contacts[Key] = Count - 1;
        return true;
    }

    /**
     * @brief Fire one Interaction pair Event, Impulse when given.
     * @param Name Touched, Untouched or Hit, qualified.
     * @param A First name.  @param B Second name.
     * @param Impulse The Hit impulse, or null to omit the Param.
     * @note A refusal from the DLL (a name no longer registered) is
     *       logged, not thrown: the contact happened either way.
     */
    void FireInteraction(string Name, string A, string B, double? Impulse)
    {
        if (_Flow == null || _Flow.IsDisposed)
            return;
        bool Fired = Impulse.HasValue
            ? _Flow.FireLibraryEvent(Name,
                new FlowNamedValue("A", FlowValue.FromString(A)),
                new FlowNamedValue("B", FlowValue.FromString(B)),
                new FlowNamedValue("Impulse", FlowValue.FromFloat64(Impulse.Value)))
            : _Flow.FireLibraryEvent(Name,
                new FlowNamedValue("A", FlowValue.FromString(A)),
                new FlowNamedValue("B", FlowValue.FromString(B)));
        if (!Fired)
            Debug.LogError("[RiverFlow] " + Name + "(" + A + ", " + B
                + ") was refused: " + _Flow.LastErrorText());
    }

    /**
     * @brief Fire Flow.Interaction.Clicked for one object (4b).
     * @param ObjectName The clicked, Flow-registered object.
     * @param Source "Mouse", or whatever an injection names.
     * @return True queued; false refused, with LastError in words.
     */
    bool FireClicked(string ObjectName, string Source)
    {
        if (_Flow == null || _Flow.IsDisposed)
        {
            LastError = "Clicked(\"" + ObjectName + "\") has no Flow instance to fire into.";
            return false;
        }
        if (!IsInteractionRegistered(ObjectName))
        {
            string ObjectKey = KeyForGiven(ObjectName);
            if (IsInteractionRegistered(ObjectKey))
                ObjectName = ObjectKey;
            else
            {
                LastError = "Clicked(\"" + ObjectName + "\") refused: \""
                    + ObjectName + "\" is not Interaction-registered.";
                return false;
            }
        }
        if (!_Flow.FireLibraryEvent("Flow.Interaction.Clicked",
                new FlowNamedValue("Object", FlowValue.FromString(ObjectName)),
                new FlowNamedValue("Source", FlowValue.FromString(Source))))
        {
            LastError = "Clicked(\"" + ObjectName + "\") was refused: "
                + _Flow.LastErrorText();
            return false;
        }
        LastError = "";
        AutoPressClicked(ObjectName);
        return true;
    }

    /**
     * @brief Inject one click, through the mouse click's own path.
     * @param ObjectName The object clicked; Source reads "Mouse".
     * @return True fired.  False refused, LastError saying why (the
     *         object is not Interaction-registered, or no Flow).
     * @note The deterministic seam a test drives: same registration
     *       check and same Event as a real mouse click, no raycast.
     */
    public bool SimulateClick(string ObjectName)
    {
        return FireClicked(ObjectName ?? "", "Mouse");
    }

    /**
     * @brief Inject one touch contact between two registered names.
     * @param A First name, reported as given.  @param B Second.
     * @return True counted (Touched fired on the 0-to-1 crossing
     *         only).  False refused, LastError saying why.
     */
    public bool SimulateTouch(string A, string B)
    {
        if (!CheckPair(A, B, "SimulateTouch"))
            return false;
        AddContact(A, B);
        LastError = "";
        return true;
    }

    /**
     * @brief Inject the end of one touch contact.
     * @param A First name, reported as given.  @param B Second.
     * @return True counted out (Untouched on the 1-to-0 crossing).
     *         False refused: unregistered, or not touching.
     */
    public bool SimulateUntouch(string A, string B)
    {
        if (!CheckPair(A, B, "SimulateUntouch"))
            return false;
        if (!RemoveContact(A, B))
        {
            LastError = "SimulateUntouch(\"" + A + "\", \"" + B
                + "\") refused: they are not touching.";
            return false;
        }
        LastError = "";
        return true;
    }

    /**
     * @brief Inject one Hit between two registered names.
     * @param A First name, reported as given.  @param B Second.
     * @param Impulse The hit's impulse, Float64 as declared.
     * @return True fired.  False refused, LastError saying why.
     */
    public bool SimulateHit(string A, string B, double Impulse)
    {
        if (!CheckPair(A, B, "SimulateHit"))
            return false;
        FireInteraction("Flow.Interaction.Hit", A, B, Impulse);
        LastError = "";
        return true;
    }

    /** @brief Whether an injected pair may report, in words if not. */
    bool CheckPair(string A, string B, string What)
    {
        if (_Flow == null || _Flow.IsDisposed)
        {
            LastError = What + " has no Flow instance to fire into.";
            return false;
        }
        if (string.IsNullOrEmpty(A) || string.IsNullOrEmpty(B) || A == B)
        {
            LastError = What + " needs two different object names.";
            return false;
        }
        if (!IsInteractionRegistered(A) || !IsInteractionRegistered(B))
        {
            LastError = What + "(\"" + A + "\", \"" + B + "\") refused: "
                + (!IsInteractionRegistered(A) ? "\"" + A + "\"" : "\"" + B + "\"")
                + " is not Interaction-registered.";
            return false;
        }
        return true;
    }

    /**
     * @brief Bounds-overlap touch among Flow-registered objects (4b).
     * @note The stated deviation from scope decision 8 (see the file
     *       note): no trigger colliders are added.  Each Update the
     *       overlapping pairs are recomputed and diffed against last
     *       frame's, so a pair entering overlap counts one contact
     *       in and a pair leaving counts one out, in registration
     *       order.  An object with no living GameObject in the
     *       registry neither touches nor is touched.
     */
    void PollBoundsTouch()
    {
        if (_Flow == null || _InteractionOrder.Count < 2)
            return;
        HashSet<string> Now = new HashSet<string>();
        List<string[]> Entered = new List<string[]>();
        for (int First = 0; First < _InteractionOrder.Count; First++)
        {
            GameObject One = ObjectForKey(_InteractionOrder[First]);
            if (One == null)
                continue;
            for (int Second = First + 1; Second < _InteractionOrder.Count; Second++)
            {
                GameObject Other = ObjectForKey(_InteractionOrder[Second]);
                if (Other == null)
                    continue;
                if (!ObjectBounds(One).Intersects(ObjectBounds(Other)))
                    continue;
                string Key = PairKey(_InteractionOrder[First],
                    _InteractionOrder[Second]);
                Now.Add(Key);
                if (!_BoundsPairs.Contains(Key))
                    Entered.Add(new string[]
                        { _InteractionOrder[First], _InteractionOrder[Second] });
            }
        }
        List<string[]> Left = new List<string[]>();
        foreach (string Key in _BoundsPairs)
        {
            if (Now.Contains(Key))
                continue;
            int At = Key.IndexOf('\0');
            string A = Key.Substring(0, At);
            string B = Key.Substring(At + 1);
            // Report in registration order, as the entry did.
            if (_InteractionOrder.IndexOf(A) > _InteractionOrder.IndexOf(B))
            {
                string Swap = A;
                A = B;
                B = Swap;
            }
            Left.Add(new string[] { A, B });
        }
        _BoundsPairs.Clear();
        foreach (string Key in Now)
            _BoundsPairs.Add(Key);
        foreach (string[] Pair in Entered)
            AddContact(Pair[0], Pair[1]);
        foreach (string[] Pair in Left)
            RemoveContact(Pair[0], Pair[1]);
    }

    /**
     * @brief One object's touch bounds (4b).
     * @param Object The living object.
     * @return Its renderers' encapsulated bounds; else its
     *         colliders'; else a unit cube at its position.
     */
    static Bounds ObjectBounds(GameObject Object)
    {
        Renderer[] Renderers = Object.GetComponentsInChildren<Renderer>(true);
        if (Renderers.Length > 0)
        {
            Bounds Whole = Renderers[0].bounds;
            for (int Index = 1; Index < Renderers.Length; Index++)
                Whole.Encapsulate(Renderers[Index].bounds);
            return Whole;
        }
        Collider[] Colliders = Object.GetComponentsInChildren<Collider>(true);
        if (Colliders.Length > 0)
        {
            Bounds Whole = Colliders[0].bounds;
            for (int Index = 1; Index < Colliders.Length; Index++)
                Whole.Encapsulate(Colliders[Index].bounds);
            return Whole;
        }
        return new Bounds(Object.transform.position, Vector3.one);
    }

    /**
     * @brief The mouse half of Clicked, when EnableMouseClicks (4b).
     * @note Press records the registered object under the pointer;
     *       release on that same object fires Clicked(Object,
     *       "Mouse").  Press and release on different objects, or
     *       off every registered object, is no click.
     */
    void PollMouseClick()
    {
        if (!EnableMouseClicks || _Flow == null)
            return;
        bool Down;
        bool Up;
        Vector3 At;
        if (!MouseButtonEdges(out Down, out Up, out At))
            return;
        if (Down)
        {
            string Describe;
            _MouseDownObject = PickRegistered(At, out Describe);
            if (ClickDiagnostics)
                Debug.Log("[RiverFlow] Click press at screen " + At
                    + ": " + Describe + "; picked "
                    + (_MouseDownObject ?? "nothing registered") + ".");
        }
        if (Up)
        {
            string Describe;
            Vector3 ClickPoint;
            string UpObject = PickRegistered(At, out Describe,
                out ClickPoint);
            _MouseClickPoint = ClickPoint;
            _HasMouseClickPoint = UpObject != null;
            if (ClickDiagnostics)
                Debug.Log("[RiverFlow] Click release at screen " + At
                    + ": " + Describe + "; picked "
                    + (UpObject ?? "nothing registered")
                    + (UpObject != null && UpObject == _MouseDownObject
                        ? "; Clicked fires." : "; no Clicked (press was on "
                        + (_MouseDownObject ?? "nothing") + ")."));
            if (UpObject != null && UpObject == _MouseDownObject)
                FireClicked(UpObject, "Mouse");
            _HasMouseClickPoint = false;
            _MouseDownObject = null;
        }
    }

    /**
     * @brief This frame's left mouse button edges and position.
     * @param Down True the button went down this frame.
     * @param Up True the button came up this frame.
     * @param At Pointer position, screen pixels, bottom-left origin.
     * @return False when the project has no mouse input path this
     *         host can read: neither input system compiled in, or
     *         the Input System package has no mouse right now.
     * @note The Input System package is read first when compiled in
     *       (ENABLE_INPUT_SYSTEM), because a project set to that
     *       package alone throws on the legacy UnityEngine.Input
     *       class -- Doug's project, 2026-12-12.  A project with
     *       both enabled therefore clicks through the package; the
     *       legacy class is the fallback, and with neither the
     *       mouse half of Clicked is simply off (SimulateClick
     *       still works).  No project-settings change is asked of
     *       anyone.
     */
    static bool MouseButtonEdges(out bool Down, out bool Up, out Vector3 At)
    {
        Down = false;
        Up = false;
        At = Vector3.zero;
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Mouse Pointer =
            UnityEngine.InputSystem.Mouse.current;
        if (Pointer == null)
            return false;
        Down = Pointer.leftButton.wasPressedThisFrame;
        Up = Pointer.leftButton.wasReleasedThisFrame;
        UnityEngine.Vector2 Point = Pointer.position.ReadValue();
        At = new Vector3(Point.x, Point.y, 0.0f);
        return true;
#elif ENABLE_LEGACY_INPUT_MANAGER
        Down = Input.GetMouseButtonDown(0);
        Up = Input.GetMouseButtonUp(0);
        At = Input.mousePosition;
        return true;
#else
        return false;
#endif
    }

    /**
     * @brief The Flow-registered object under the mouse, or null.
     * @return Its name: the raycast hit's object or nearest
     *         registered ancestor of it, Interaction-registered
     *         names only, so a click through an unregistered child
     *         still lands on its registered parent.
     */
    string PickRegistered(Vector3 At, out string Describe)
    {
        Vector3 Point;
        return PickRegistered(At, out Describe, out Point);
    }

    /**
     * @brief The registered object under the mouse, and the point.
     * @param Point Where the ray met the registered object, the
     *        point an auto-press presses; zero on a miss.
     */
    string PickRegistered(Vector3 At, out string Describe,
        out Vector3 Point)
    {
        Point = Vector3.zero;
        Camera Eye = Camera.main;
        if (Eye == null)
        {
            Describe = "no Camera.main";
            return null;
        }
        // Every hit along the ray, nearest first, and the first
        // REGISTERED one wins.  A single closest-hit raycast let
        // any unregistered collider in front -- another act's
        // cube still standing in the scene, a ground plane, a
        // rig volume -- silently eat a click aimed at the
        // registered cube behind it (Doug, 2026-12-12: the one
        // visible cube did not change colour).
        RaycastHit[] Hits = Physics.RaycastAll(Eye.ScreenPointToRay(At));
        if (Hits == null || Hits.Length == 0)
        {
            Describe = "ray hit nothing";
            return null;
        }
        Array.Sort(Hits, delegate (RaycastHit One, RaycastHit Other)
        { return One.distance.CompareTo(Other.distance); });
        Describe = "closest hit \"" + Hits[0].transform.gameObject.name
            + "\" at " + Hits[0].point + ", distance "
            + Hits[0].distance.ToString("0.00") + ", " + Hits.Length
            + " hit(s) along the ray";
        foreach (RaycastHit Hit in Hits)
        {
            Transform Walk = Hit.transform;
            while (Walk != null)
            {
                foreach (string Name in _InteractionOrder)
                    if (ObjectForKey(Name) == Walk.gameObject)
                    {
                        Point = Hit.point;
                        return Name;
                    }
                Walk = Walk.parent;
            }
        }
        return null;
    }

    /**
     * @brief One Flow.Look Call (Layer 4b, Section 24).
     * @param Call The call, Params canonical with defaults applied.
     * @return True done synchronously (a Seconds=0 fade included:
     *         applied at once, Faded fired); false a Wait="true"
     *         fade is running and completes when it lands.
     * @note Unknown Object, Slot or parameter throws NoValue, a
     *       Material that is not a loaded material record throws
     *       LoadFailed, and a stopped fade's pending Wait completes
     *       Ok with no Faded -- the Place stopped-move reading.
     */
    bool OnLookCall(LibraryCall Call)
    {
        switch (Call.Name)
        {
            case "Flow.Look.SetMaterial":
                return LookSetMaterial(Call);
            case "Flow.Look.ResetMaterial":
                return LookResetMaterial(Call);
            case "Flow.Look.SetScalar":
                return LookSetScalar(Call, false);
            case "Flow.Look.FadeScalar":
                return LookSetScalar(Call, true);
            case "Flow.Look.SetColor":
                return LookSetColor(Call, false);
            case "Flow.Look.FadeColor":
                return LookSetColor(Call, true);
            case "Flow.Look.SetVisible":
                return LookSetVisible(Call);
            case "Flow.Look.FadeOpacity":
                return LookFadeOpacity(Call);
            default:
                throw new FlowLibraryException("NoImplementation",
                    "This host does not implement " + Call.Name + ".");
        }
    }

    /**
     * @brief One object's Look state, captured at its first Look call.
     * @param ObjectName The Object Param.  @param CallableName Words.
     * @return The state: every (renderer, material index) slot of
     *         GetComponentsInChildren<Renderer>(true) in order, each
     *         holding the sharedMaterial it wore at capture.  Throws
     *         NoValue for an object that is not there, Ambiguous
     *         for a path matching more than one.  A recreated object
     *         under the same name captures afresh: no inherited
     *         originals from the object that stood there before.
     */
    LookState CaptureLook(string ObjectName, string CallableName)
    {
        GameObject Object;
        string ObjectKey = ResolveObjectKey(ObjectName, CallableName,
            out Object);
        LookState State;
        if (_Look.TryGetValue(ObjectKey, out State) && State._Object == Object)
            return State;
        State = new LookState();
        State._ObjectName = ObjectKey;
        State._Object = Object;
        foreach (Renderer One in Object.GetComponentsInChildren<Renderer>(true))
        {
            Material[] Shared = One.sharedMaterials;
            for (int Index = 0; Index < Shared.Length; Index++)
            {
                LookSlot Slot = new LookSlot();
                Slot._Renderer = One;
                Slot._MaterialIndex = Index;
                Slot._Original = Shared[Index];
                Slot._MaterialName = "";
                State._Slots.Add(Slot);
            }
        }
        _Look[State._ObjectName] = State;
        return State;
    }

    /**
     * @brief One numbered slot of one object, or its refusal.
     * @param State The captured state.  @param Slot The Slot Param.
     * @param CallableName For the refusal's words.
     * @return The slot.  Throws NoValue when the object has no such
     *         slot, an object with no Renderer included.
     */
    static LookSlot ResolveSlot(LookState State, int Slot, string CallableName)
    {
        if (Slot < 0 || Slot >= State._Slots.Count)
            throw new FlowLibraryException("NoValue",
                CallableName + " Object \"" + State._ObjectName + "\" Slot " + Slot
                + " does not exist; the object has " + State._Slots.Count + " slot(s).");
        return State._Slots[Slot];
    }

    /**
     * @brief The material instance one slot wears, made if needed.
     * @param Slot The slot; its instance is a clone of what it wore
     *        (the captured original, or the SetMaterial clone), so a
     *        sharedMaterial is never mutated.
     * @return The instance, assigned on the renderer.
     */
    static Material EnsureInstance(LookSlot Slot)
    {
        if (Slot._Instance != null)
            return Slot._Instance;
        if (Slot._Original != null && Slot._Original.shader != null
            && !Slot._Original.shader.name.Contains("InternalErrorShader"))
            Slot._Instance = new Material(Slot._Original);
        else
        {
            // The slot wore no material, or wore one whose shader
            // the build stripped (pink).  Clone the shipped host
            // material, carrying the main color across, or refuse
            // in words (callers dereference the instance, so null
            // is never an answer).
            Slot._Instance = CreateHostMaterial();
            if (Slot._Instance == null)
                throw new FlowLibraryException("LoadFailed",
                    "Look slot " + Slot._MaterialIndex
                    + " wore no usable material and no shipped host "
                    + "material or Lit, Standard or Unlit shader was "
                    + "found to build one on.");
            if (Slot._Original != null)
                CopyMainColor(Slot._Original, Slot._Instance);
        }
        AssignSlot(Slot, Slot._Instance);
        return Slot._Instance;
    }

    /**
     * @brief A built-in shader to build a material on, or null.
     * @note URP Lit first, then the built-in pipeline's Standard,
     *       then Unlit/Color.  Shader.Find returns null for a
     *       shader not in the build, so every caller checks.
     */
    static Shader FindBuiltInShader()
    {
        Shader Built = Shader.Find("Universal Render Pipeline/Lit");
        if (Built == null)
            Built = Shader.Find("Standard");
        if (Built == null)
            Built = Shader.Find("Unlit/Color");
        return Built;
    }

    /**
     * @brief Put one material on one slot of its renderer.
     * @note Through sharedMaterials, never the materials getter:
     *       reading renderer.materials makes Unity instantiate
     *       every slot, including ones Look never touched.
     */
    static void AssignSlot(LookSlot Slot, Material Worn)
    {
        Material[] Current = Slot._Renderer.sharedMaterials;
        if (Slot._MaterialIndex >= Current.Length)
            return;
        Current[Slot._MaterialIndex] = Worn;
        Slot._Renderer.sharedMaterials = Current;
    }

    /**
     * @brief SetMaterial: a loaded material record onto one slot.
     * @param Call Object, Material, Slot.  The DLL implicit-loaded
     *        the Material before dispatch; the slot wears a clone
     *        of the record's material, so a later SetColor on the
     *        slot never mutates the resource other slots share.
     * @return True, synchronous.
     */
    bool LookSetMaterial(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        string MaterialName = ParamString(Call, "Material", "");
        int SlotIndex = ParamInt(Call, "Slot", 0);
        LookState State = CaptureLook(ObjectName, Call.Name);
        LookSlot Slot = ResolveSlot(State, SlotIndex, Call.Name);
        LoadedResource Record;
        string MaterialKey;
        if (!TryLoadedRecord(MaterialName, out Record, out MaterialKey)
            || Record._Kind != "Material" || Record._Material == null)
            throw new FlowLibraryException("LoadFailed",
                Call.Name + " Material \"" + MaterialName
                + "\" is not a loaded material (Material/<ColorName> or Material/#RRGGBB).");
        StopFadesFor(State._ObjectName, SlotIndex, false);
        if (Slot._Instance != null)
            UnityEngine.Object.Destroy(Slot._Instance);
        Slot._Instance = new Material(Record._Material);
        Slot._MaterialName = MaterialKey;
        AssignSlot(Slot, Slot._Instance);
        return true;
    }

    /**
     * @brief ResetMaterial: captured originals back on, instances gone.
     * @param Call Object, Slot (-1 every slot, the declared default).
     * @return True, synchronous.  Fades on the reset slots stop,
     *         their pending Waits completing Ok with no Faded.
     */
    bool LookResetMaterial(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        int SlotIndex = ParamInt(Call, "Slot", -1);
        LookState State = CaptureLook(ObjectName, Call.Name);
        if (SlotIndex == -1)
        {
            for (int Index = 0; Index < State._Slots.Count; Index++)
                ResetSlot(State, Index);
            return true;
        }
        ResolveSlot(State, SlotIndex, Call.Name);
        ResetSlot(State, SlotIndex);
        return true;
    }

    /** @brief One slot back to its captured original. */
    void ResetSlot(LookState State, int SlotIndex)
    {
        StopFadesFor(State._ObjectName, SlotIndex, false);
        LookSlot Slot = State._Slots[SlotIndex];
        if (Slot._Instance != null)
        {
            UnityEngine.Object.Destroy(Slot._Instance);
            Slot._Instance = null;
        }
        Slot._MaterialName = "";
        Material[] Shared = Slot._Renderer.sharedMaterials;
        if (Slot._MaterialIndex < Shared.Length)
        {
            Shared[Slot._MaterialIndex] = Slot._Original;
            Slot._Renderer.sharedMaterials = Shared;
        }
    }

    /**
     * @brief The shader property one Look Name means, kind checked.
     * @param Worn The material the slot wears or will wear.
     * @param Name The Name Param: "_Name" is tried, then "Name".
     * @param WantColor True a Color property, false Float or Range.
     * @param CallableName For the refusal's words.
     * @return The property name.  Throws NoValue when neither
     *         spelling exists or the one that exists is the wrong
     *         kind: SetScalar on a color and SetColor on a scalar
     *         are refusals, never silent conversions.
     */
    static string ResolveProperty(Material Worn, string Name, bool WantColor,
        string CallableName)
    {
        foreach (string Candidate in new string[] { "_" + Name, Name })
        {
            if (Worn == null || !Worn.HasProperty(Candidate))
                continue;
            int At = Worn.shader.FindPropertyIndex(Candidate);
            ShaderPropertyType Kind = Worn.shader.GetPropertyType(At);
            bool IsColor = Kind == ShaderPropertyType.Color;
            bool IsScalar = Kind == ShaderPropertyType.Float
                || Kind == ShaderPropertyType.Range;
            if (WantColor ? IsColor : IsScalar)
                return Candidate;
            throw new FlowLibraryException("NoValue",
                CallableName + " parameter \"" + Name + "\" is a " + Kind
                + " shader property, not a " + (WantColor ? "Color" : "scalar") + ".");
        }
        throw new FlowLibraryException("NoValue",
            CallableName + " parameter \"" + Name
            + "\" is not a shader property of this material.");
    }

    /** @brief What one slot wears now, for property checks. */
    static Material WornMaterial(LookSlot Slot)
    {
        return Slot._Instance != null ? Slot._Instance : Slot._Original;
    }

    /**
     * @brief SetScalar and FadeScalar on one slot.
     * @param Call Object, Name, Value, and on Fade Seconds, Wait, Slot.
     * @param Fade True the Fade form.
     * @return True applied (Set, or a Seconds=0 fade: Faded fired);
     *         false a Wait fade is running.  A new Set or Fade of
     *         the same (Object, Name, Slot) stops the running fade,
     *         its pending Wait completing Ok with no Faded.
     */
    bool LookSetScalar(LibraryCall Call, bool Fade)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        string Name = ParamString(Call, "Name", "");
        double Value = ParamFloat(Call, "Value", 0.0);
        int SlotIndex = ParamInt(Call, "Slot", 0);
        LookState State = CaptureLook(ObjectName, Call.Name);
        LookSlot Slot = ResolveSlot(State, SlotIndex, Call.Name);
        string Property = ResolveProperty(WornMaterial(Slot), Name, false, Call.Name);
        StopFade(State._ObjectName, Name, SlotIndex);
        Material Instance = EnsureInstance(Slot);
        if (!Fade)
        {
            Instance.SetFloat(Property, (float)Value);
            return true;
        }
        double Seconds = ParamFloat(Call, "Seconds", 0.0);
        bool Wait = ParamBool(Call, "Wait", false);
        if (Seconds <= 0.0)
        {
            Instance.SetFloat(Property, (float)Value);
            FireFaded(State._ObjectName, Name);
            return true;
        }
        LookFade Running = new LookFade();
        Running._ObjectName = State._ObjectName;
        Running._Name = Name;
        Running._Slot = SlotIndex;
        Running._Kind = FadeKind.Scalar;
        Running._Property = Property;
        Running._StartScalar = Instance.GetFloat(Property);
        Running._TargetScalar = Value;
        Running._Seconds = Seconds;
        Running._PendingCall = Wait ? Call : null;
        _Fades.Add(Running);
        return !Wait;
    }

    /**
     * @brief SetColor and FadeColor on one slot.
     * @param Call Object, Name, Color (Color32, sRGB), and on Fade
     *        Seconds, Wait, Slot.
     * @param Fade True the Fade form.
     * @return As LookSetScalar.  The material is handed the linear
     *         conversion; a fade interpolates in sRGB space and
     *         converts each frame, so its midpoint is the sRGB
     *         midpoint a person would pick.
     */
    bool LookSetColor(LibraryCall Call, bool Fade)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        string Name = ParamString(Call, "Name", "");
        double[] Components = ParamComponents(Call, "Color", 4);
        int SlotIndex = ParamInt(Call, "Slot", 0);
        LookState State = CaptureLook(ObjectName, Call.Name);
        LookSlot Slot = ResolveSlot(State, SlotIndex, Call.Name);
        string Property = ResolveProperty(WornMaterial(Slot), Name, true, Call.Name);
        StopFade(State._ObjectName, Name, SlotIndex);
        Material Instance = EnsureInstance(Slot);
        Color Target = new Color((float)Components[0], (float)Components[1],
            (float)Components[2], (float)Components[3]);
        if (!Fade)
        {
            Instance.SetColor(Property, Target.linear);
            return true;
        }
        double Seconds = ParamFloat(Call, "Seconds", 0.0);
        bool Wait = ParamBool(Call, "Wait", false);
        if (Seconds <= 0.0)
        {
            Instance.SetColor(Property, Target.linear);
            FireFaded(State._ObjectName, Name);
            return true;
        }
        LookFade Running = new LookFade();
        Running._ObjectName = State._ObjectName;
        Running._Name = Name;
        Running._Slot = SlotIndex;
        Running._Kind = FadeKind.Color;
        Running._Property = Property;
        Running._StartColor = Instance.GetColor(Property).gamma;
        Running._TargetColor = Target;
        Running._Seconds = Seconds;
        Running._PendingCall = Wait ? Call : null;
        _Fades.Add(Running);
        return !Wait;
    }

    /**
     * @brief SetVisible: Renderer.enabled on every child renderer.
     * @param Call Object, Visible.
     * @return True, synchronous.  Colliders and scripts keep
     *         running and Interaction still reports the object:
     *         invisible is a Look state, not a removal.  An object
     *         with no Renderer refuses NoValue.
     */
    bool LookSetVisible(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        bool Visible = ParamBool(Call, "Visible", true);
        GameObject Object = ResolveObject(ObjectName, Call.Name);
        Renderer[] Renderers = Object.GetComponentsInChildren<Renderer>(true);
        if (Renderers.Length == 0)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Object \"" + ObjectName + "\" has no Renderer to show or hide.");
        foreach (Renderer One in Renderers)
            One.enabled = Visible;
        return true;
    }

    /**
     * @brief FadeOpacity: material alpha on every slot of an object.
     * @param Call Object, Alpha, Seconds, Wait.
     * @return True applied (Seconds=0: Faded "Opacity" fired);
     *         false a Wait fade is running.  Best-effort transparent
     *         mode is set on each instance (Standard _Mode and blend
     *         state, URP _Surface, renderQueue 3000) so the alpha
     *         can actually show; a shader with neither is left as
     *         it is and the alpha is still written.
     */
    bool LookFadeOpacity(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        double Alpha = ParamFloat(Call, "Alpha", 1.0);
        double Seconds = ParamFloat(Call, "Seconds", 0.0);
        bool Wait = ParamBool(Call, "Wait", false);
        LookState State = CaptureLook(ObjectName, Call.Name);
        if (State._Slots.Count == 0)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Object \"" + ObjectName + "\" has no material slot to fade.");
        StopFade(State._ObjectName, "Opacity", -2);
        float[] Starts = new float[State._Slots.Count];
        for (int Index = 0; Index < State._Slots.Count; Index++)
        {
            Material Instance = EnsureInstance(State._Slots[Index]);
            MakeTransparent(Instance);
            Starts[Index] = SlotAlpha(Instance);
        }
        if (Seconds <= 0.0)
        {
            ApplyOpacity(State, Starts, Alpha, 1.0);
            FireFaded(State._ObjectName, "Opacity");
            return true;
        }
        LookFade Running = new LookFade();
        Running._ObjectName = State._ObjectName;
        Running._Name = "Opacity";
        Running._Slot = -2;
        Running._Kind = FadeKind.Opacity;
        Running._StartAlphas = Starts;
        Running._TargetAlpha = Alpha;
        Running._Seconds = Seconds;
        Running._PendingCall = Wait ? Call : null;
        _Fades.Add(Running);
        return !Wait;
    }

    /** @brief One material's main alpha, _BaseColor then _Color. */
    static float SlotAlpha(Material Instance)
    {
        if (Instance.HasProperty("_BaseColor"))
            return Instance.GetColor("_BaseColor").a;
        if (Instance.HasProperty("_Color"))
            return Instance.GetColor("_Color").a;
        return Instance.color.a;
    }

    /** @brief Write one alpha on every main color property present. */
    static void WriteAlpha(Material Instance, float Alpha)
    {
        bool Wrote = false;
        foreach (string Property in new string[] { "_BaseColor", "_Color" })
        {
            if (!Instance.HasProperty(Property))
                continue;
            Color Now = Instance.GetColor(Property);
            Now.a = Alpha;
            Instance.SetColor(Property, Now);
            Wrote = true;
        }
        if (!Wrote)
        {
            Color Now = Instance.color;
            Now.a = Alpha;
            Instance.color = Now;
        }
    }

    /** @brief Best-effort transparent mode on one instance. */
    static void MakeTransparent(Material Instance)
    {
        if (Instance.HasProperty("_Mode"))
        {
            Instance.SetFloat("_Mode", 3.0f);
            Instance.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            Instance.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            Instance.SetInt("_ZWrite", 0);
            Instance.DisableKeyword("_ALPHATEST_ON");
            Instance.EnableKeyword("_ALPHABLEND_ON");
            Instance.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }
        if (Instance.HasProperty("_Surface"))
        {
            Instance.SetFloat("_Surface", 1.0f);
            Instance.SetFloat("_Blend", 0.0f);
            Instance.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        Instance.SetOverrideTag("RenderType", "Transparent");
        Instance.renderQueue = 3000;
    }

    /** @brief Opacity at one fraction, every slot from its own start. */
    static void ApplyOpacity(LookState State, float[] Starts,
        double TargetAlpha, double Fraction)
    {
        for (int Index = 0; Index < State._Slots.Count && Index < Starts.Length; Index++)
        {
            LookSlot Slot = State._Slots[Index];
            if (Slot._Instance == null)
                continue;
            double Alpha = Starts[Index]
                + (TargetAlpha - Starts[Index]) * Fraction;
            WriteAlpha(Slot._Instance, (float)Alpha);
        }
    }

    /**
     * @brief Advance every Look fade on the host clock.
     * @param Delta This frame's seconds.  A fade that lands applies
     *        its exact target, fires Flow.Look.Faded, and only then
     *        completes its pending Wait, so Flow hears Faded before
     *        the waiting Task resumes.
     */
    void AdvanceFades(double Delta)
    {
        List<LookFade> Landed = new List<LookFade>();
        foreach (LookFade One in new List<LookFade>(_Fades))
        {
            One._Elapsed += Delta;
            double Fraction = One._Seconds > 0.0
                ? One._Elapsed / One._Seconds : 1.0;
            if (Fraction >= 1.0)
            {
                ApplyFade(One, 1.0);
                _Fades.Remove(One);
                Landed.Add(One);
            }
            else
                ApplyFade(One, Fraction);
        }
        foreach (LookFade One in Landed)
        {
            FireFaded(One._ObjectName, One._Name);
            CompleteFade(One);
        }
    }

    /** @brief One fade at one fraction of its Seconds. */
    void ApplyFade(LookFade One, double Fraction)
    {
        LookState State;
        if (!_Look.TryGetValue(One._ObjectName, out State))
            return;
        if (One._Kind == FadeKind.Opacity)
        {
            ApplyOpacity(State, One._StartAlphas, One._TargetAlpha, Fraction);
            return;
        }
        if (One._Slot < 0 || One._Slot >= State._Slots.Count)
            return;
        Material Instance = State._Slots[One._Slot]._Instance;
        if (Instance == null)
            return;
        if (One._Kind == FadeKind.Scalar)
        {
            double Value = One._StartScalar
                + (One._TargetScalar - One._StartScalar) * Fraction;
            Instance.SetFloat(One._Property, (float)Value);
            return;
        }
        Color At = new Color(
            (float)(One._StartColor.r
                + (One._TargetColor.r - One._StartColor.r) * Fraction),
            (float)(One._StartColor.g
                + (One._TargetColor.g - One._StartColor.g) * Fraction),
            (float)(One._StartColor.b
                + (One._TargetColor.b - One._StartColor.b) * Fraction),
            (float)(One._StartColor.a
                + (One._TargetColor.a - One._StartColor.a) * Fraction));
        Instance.SetColor(One._Property, At.linear);
    }

    /** @brief Fire Flow.Look.Faded; a refusal is logged, not thrown. */
    void FireFaded(string ObjectName, string Name)
    {
        if (_Flow == null || _Flow.IsDisposed)
            return;
        if (!_Flow.FireLibraryEvent("Flow.Look.Faded",
                new FlowNamedValue("Object", FlowValue.FromString(ObjectName)),
                new FlowNamedValue("Name", FlowValue.FromString(Name))))
            Debug.LogError("[RiverFlow] Flow.Look.Faded(" + ObjectName + ", " + Name
                + ") was refused: " + _Flow.LastErrorText());
    }

    /** @brief Answer one fade's pending Wait Ok, once, if it has one. */
    static void CompleteFade(LookFade One)
    {
        if (One._PendingCall != null)
        {
            One._PendingCall.Complete(true, "", "");
            One._PendingCall = null;
        }
    }

    /** @brief Stop one (Object, Name, Slot) fade, Wait completing Ok. */
    void StopFade(string ObjectName, string Name, int Slot)
    {
        foreach (LookFade One in new List<LookFade>(_Fades))
        {
            if (One._ObjectName != ObjectName || One._Name != Name
                || One._Slot != Slot)
                continue;
            _Fades.Remove(One);
            CompleteFade(One);
        }
    }

    /**
     * @brief Stop an object's fades, one slot's or all of them.
     * @param ObjectName The object.  @param Slot The slot, or -1.
     * @param All True every fade of the object, opacity included;
     *        false only that slot's scalar and color fades.
     */
    void StopFadesFor(string ObjectName, int Slot, bool All)
    {
        foreach (LookFade One in new List<LookFade>(_Fades))
        {
            if (One._ObjectName != ObjectName)
                continue;
            if (!All && One._Slot != Slot)
                continue;
            _Fades.Remove(One);
            CompleteFade(One);
        }
    }

    /**
     * @brief Read one slot's color back, raw as the shader holds it.
     * @param ObjectName The object.  @param Name The parameter name,
     *        "_Name" then "Name" as SetColor resolves it.
     * @param Slot The slot index.
     * @param Value The color, linear in Unity's terms: a SetColor
     *        of sRGB 0.5 reads back about 0.214.
     * @return True read; false no such object, slot or parameter.
     */
    public bool TryGetColor(string ObjectName, string Name, int Slot,
        out Color Value)
    {
        Value = Color.white;
        LookState State;
        if (ObjectName == null || !_Look.TryGetValue(KeyForGiven(ObjectName), out State)
            || Slot < 0 || Slot >= State._Slots.Count)
            return false;
        Material Worn = WornMaterial(State._Slots[Slot]);
        if (Worn == null)
            return false;
        foreach (string Candidate in new string[] { "_" + Name, Name })
        {
            if (!Worn.HasProperty(Candidate))
                continue;
            Value = Worn.GetColor(Candidate);
            return true;
        }
        return false;
    }

    /**
     * @brief Read one slot's scalar back.
     * @param ObjectName The object.  @param Name The parameter name.
     * @param Slot The slot index.  @param Value The scalar.
     * @return True read; false no such object, slot or parameter.
     */
    public bool TryGetScalar(string ObjectName, string Name, int Slot,
        out float Value)
    {
        Value = 0.0f;
        LookState State;
        if (ObjectName == null || !_Look.TryGetValue(KeyForGiven(ObjectName), out State)
            || Slot < 0 || Slot >= State._Slots.Count)
            return false;
        Material Worn = WornMaterial(State._Slots[Slot]);
        if (Worn == null)
            return false;
        foreach (string Candidate in new string[] { "_" + Name, Name })
        {
            if (!Worn.HasProperty(Candidate))
                continue;
            Value = Worn.GetFloat(Candidate);
            return true;
        }
        return false;
    }

    /**
     * @brief Describe one Look slot in words, for diagnostics.
     * @param ObjectName The object.  @param Slot The slot index.
     * @return Worn, captured-original and instance materials with
     *         shader names and the _BaseColor, _Color and _Metallic
     *         values each carries (or "absent"), plus what the
     *         renderer itself wears.  Added 2026-12-12 to diagnose
     *         a ResetMaterial check failing in a URP project while
     *         passing headless: the failure line alone could not
     *         say whether the color, the alpha or the Metallic
     *         differed, or which material was worn.
     */
    public string DescribeLookSlot(string ObjectName, int Slot)
    {
        LookState State;
        if (ObjectName == null || !_Look.TryGetValue(KeyForGiven(ObjectName), out State))
            return "no Look state for \"" + ObjectName + "\"";
        if (Slot < 0 || Slot >= State._Slots.Count)
            return "slot " + Slot + " of " + State._Slots.Count;
        LookSlot One = State._Slots[Slot];
        Material RendererWorn = null;
        if (One._Renderer != null)
        {
            Material[] Shared = One._Renderer.sharedMaterials;
            if (One._MaterialIndex < Shared.Length)
                RendererWorn = Shared[One._MaterialIndex];
        }
        return "worn " + DescribeMaterial(WornMaterial(One))
            + "; original " + DescribeMaterial(One._Original)
            + "; instance " + DescribeMaterial(One._Instance)
            + "; renderer " + DescribeMaterial(RendererWorn)
            + "; materialName \"" + One._MaterialName + "\"";
    }

    /** @brief One material in words: name, shader, main values. */
    static string DescribeMaterial(Material One)
    {
        if (One == null)
            return "null";
        string Text = "\"" + One.name + "\" shader \""
            + (One.shader == null ? "null" : One.shader.name) + "\"";
        foreach (string Property in new string[] { "_BaseColor", "_Color" })
            Text += " " + Property + "="
                + (One.HasProperty(Property)
                    ? DescribeColor(One.GetColor(Property)) : "absent");
        Text += " _Metallic="
            + (One.HasProperty("_Metallic")
                ? One.GetFloat("_Metallic").ToString("F3",
                    System.Globalization.CultureInfo.InvariantCulture)
                : "absent");
        return Text;
    }

    /** @brief One color in words, invariant decimals. */
    static string DescribeColor(Color Value)
    {
        System.Globalization.CultureInfo Invariant =
            System.Globalization.CultureInfo.InvariantCulture;
        return "(" + Value.r.ToString("F3", Invariant) + ","
            + Value.g.ToString("F3", Invariant) + ","
            + Value.b.ToString("F3", Invariant) + ","
            + Value.a.ToString("F3", Invariant) + ")";
    }

    /**
     * @brief Whether any of an object's renderers is enabled.
     * @param ObjectName A registered name, a path or an ObjectRef
     *        marker, as ResolveObject reads them.
     * @return True at least one child renderer enabled; false none
     *         is, or no one object stands there.
     */
    public bool IsVisible(string ObjectName)
    {
        GameObject Object;
        int MatchCount;
        TryResolveObject(ObjectName, out Object, out MatchCount);
        if (Object == null)
            return false;
        foreach (Renderer One in Object.GetComponentsInChildren<Renderer>(true))
            if (One.enabled)
                return true;
        return false;
    }

    /**
     * @brief One Flow.Media Call (Layer 4c, Section 20).
     * @param Call The call, Params canonical with defaults applied.
     * @return True done synchronously; false a Wait="true" Play or
     *         FadeVolume is pending and completes when the playback
     *         or fade ends.  FadeAlpha is the exception: a no-op
     *         in this host -- audio and haptic have no alpha, and
     *         video has no display surface here to fade on -- its
     *         Wait completes at once.  GetLength answers
     *         synchronously through LibraryCall.SetResult.
     * @note The DLL validates Volume, Alpha, Seconds and the Media
     *       Loadable before dispatch and implicit-loads the media
     *       before Play and GetLength; an unknown Source reaches
     *       here and throws NoValue before anything starts or
     *       queues.  Which kind a Loadable is -- Tone, Audio,
     *       Video or Haptic -- is this host's decision from the
     *       resource, as Section 20 leaves it to the application.
     */
    bool OnMediaCall(LibraryCall Call)
    {
        switch (Call.Name)
        {
            case "Flow.Media.Play":
                return MediaPlay(Call);
            case "Flow.Media.Stop":
                return MediaStop(ParamString(Call, "Media", ""));
            case "Flow.Media.Pause":
                return MediaPause(ParamString(Call, "Media", ""), true);
            case "Flow.Media.Resume":
                return MediaPause(ParamString(Call, "Media", ""), false);
            case "Flow.Media.SetVolume":
                return MediaSetVolume(Call);
            case "Flow.Media.FadeVolume":
                return MediaFadeVolume(Call);
            case "Flow.Media.GetLength":
                return MediaGetLength(Call);
            case "Flow.Media.SetAlpha":
            case "Flow.Media.FadeAlpha":
                return true;
            default:
                throw new FlowLibraryException("NoImplementation",
                    "This host does not implement " + Call.Name + ".");
        }
    }

    /**
     * @brief Play one media record, foreground queued or background.
     * @param Call Media, Volume, Loop, Background, Wait, Source.
     * @return True started or queued with Wait=false, or already
     *         playing with its Volume updated; false Wait="true"
     *         and the playback (queued ones included) has not ended.
     * @note One playback per Loadable: Play of what is already
     *       playing, paused or queued updates Volume only -- Loop,
     *       Background and Source of the running playback stand, it
     *       does not restart, and a volume fade stops, its Wait
     *       completing Ok.  Foreground plays one at a time in
     *       request order, a paused or looping foreground blocking
     *       the queue; Background plays at once alongside, several
     *       at a time.  Volume resets to this Play's Volume: the
     *       AudioSource volume for Tone and Audio, the direct
     *       audio volume for Video, and the impulse amplitude
     *       scale for Haptic.  A record that is not playable media
     *       -- a Primitive, Material, File or non-media Bundle --
     *       refuses LoadFailed in words naming its kind.  A Video
     *       whose length is not known yet still plays; its
     *       playback clock takes the duration when preparation
     *       lands, and GetLength is the call that refuses until
     *       then.
     */
    bool MediaPlay(LibraryCall Call)
    {
        string Media = ParamString(Call, "Media", "");
        double Volume = ParamFloat(Call, "Volume", 1.0);
        bool Loop = ParamBool(Call, "Loop", false);
        bool Background = ParamBool(Call, "Background", false);
        bool Wait = ParamBool(Call, "Wait", false);
        string Source = ParamObjectString(Call, "Source", "");
        if (Source.Length > 0)
        {
            GameObject SourceObject;
            Source = ResolveObjectKey(Source, Call.Name,
                out SourceObject);
        }
        LoadedResource Record;
        string MediaKey;
        if (!TryLoadedRecord(Media, out Record, out MediaKey)
            || !IsPlayableKind(Record._Kind))
            throw new FlowLibraryException("LoadFailed",
                Call.Name + " Media \"" + Media + "\" is "
                + (Record == null ? "not loaded in this host"
                    : "a loaded " + Record._Kind + " record")
                + ", not playable media (Tone, Audio, Video or"
                + " Haptic), so there is nothing to play.");
        Playback Existing;
        if (_Playbacks.TryGetValue(MediaKey, out Existing))
        {
            StopVolumeFade(Existing);
            Existing._Volume = Volume;
            ApplyVolume(Existing);
            if (!Wait)
                return true;
            Existing._Waiters.Add(Call);
            return false;
        }
        Playback Made = new Playback();
        Made._Media = MediaKey;
        Made._Kind = Record._Kind;
        Made._SourceName = Source;
        Made._Background = Background;
        Made._Loop = Loop;
        Made._Volume = Volume;
        Made._Amplitude = Record._Amplitude;
        Made._Duration = RecordLengthSeconds(Record);
        if (Wait)
            Made._Waiters.Add(Call);
        _Playbacks[MediaKey] = Made;
        if (Background)
            StartPlayback(Made);
        else if (_ForegroundCurrent == null)
        {
            _ForegroundCurrent = Made;
            StartPlayback(Made);
        }
        else
        {
            Made._Queued = true;
            _ForegroundQueue.Add(Made);
        }
        return !Wait;
    }

    /** @brief Whether one loaded record's kind is playable media. */
    static bool IsPlayableKind(string Kind)
    {
        return Kind == "Tone" || Kind == "Audio" || Kind == "Video"
            || Kind == "Haptic";
    }

    /**
     * @brief One media record's one-pass length in seconds.
     * @param Record The loaded media record.
     * @return AudioClip.length for Tone and Audio (the record's
     *         stored duration when a clip reports none), the
     *         prepared length for Video -- 0 while its length is
     *         not known yet -- and the pattern seconds for Haptic.
     */
    static double RecordLengthSeconds(LoadedResource Record)
    {
        if ((Record._Kind == "Tone" || Record._Kind == "Audio")
            && Record._Clip != null && Record._Clip.length > 0.0f)
            return Record._Clip.length;
        if (Record._Kind == "Video" && Record._VideoClip != null
            && Record._Duration <= 0.0 && Record._VideoClip.length > 0.0f)
            return Record._VideoClip.length;
        return Record._Duration;
    }

    /**
     * @brief Answer Flow.Media.GetLength with the one-pass length.
     * @param Call Media, a String naming the Loadable.
     * @return True, the length in seconds handed back through
     *         LibraryCall.SetResult as a Float64 before returning.
     * @note The DLL already refuses an empty, unknown or unloaded
     *       Media before dispatch; the refusals left here are the
     *       host's, all NoValue in words: a loaded record that is
     *       not playable media (Primitive, Material, File or a
     *       non-media Bundle) has no length to give, a Video whose
     *       preparation has not landed does not know its length
     *       yet, and a playback currently looping has no end, so
     *       no length is fabricated for it -- stop it, or ask
     *       before playing it with Loop.  A paused looping
     *       playback is still a looping playback and refuses the
     *       same way; a queued one has not started looping, so
     *       its one-pass length answers.
     */
    bool MediaGetLength(LibraryCall Call)
    {
        string Media = ParamString(Call, "Media", "");
        LoadedResource Record;
        string MediaKey;
        if (!TryLoadedRecord(Media, out Record, out MediaKey))
            throw new FlowLibraryException("NoValue",
                Call.Name + " Media \"" + Media
                + "\" is not loaded in this host, so it has no"
                + " length to give.");
        if (!IsPlayableKind(Record._Kind))
            throw new FlowLibraryException("NoValue",
                Call.Name + " Media \"" + Media + "\" is a loaded "
                + Record._Kind + " record, not playable media"
                + " (Tone, Audio, Video or Haptic), so it has no"
                + " length to give.");
        Playback One;
        if (TryPlayback(Media, out One)
            && One._Loop && One._Playing)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Media \"" + Media
                + "\" is playing in a loop, so this playback has"
                + " no end to measure; stop it, or ask for its"
                + " length before playing it with Loop.");
        double Seconds = RecordLengthSeconds(Record);
        if (Seconds <= 0.0)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Media \"" + Media
                + "\" does not know its length yet"
                + (Record._Kind == "Video"
                    ? ": the video is still preparing, so ask again"
                        + " once it has prepared."
                    : "."));
        if (!Call.SetResult(FlowValue.FromFloat64(Seconds)))
            throw new FlowLibraryException("NoValue",
                Call.Name + " could not hand back the length of \""
                + Media + "\": "
                + (_Flow == null ? "no Flow instance is attached."
                    : _Flow.LastErrorText()));
        return true;
    }

    /**
     * @brief Push one playback's Volume onto whatever plays it.
     * @param One The playback, its _Volume already updated.
     * @note Tone and Audio set the AudioSource volume, Video sets
     *       the player's direct audio volume, and Haptic re-sends
     *       the impulse at the new amplitude for the time left --
     *       a buzz already sent keeps its old amplitude until it
     *       is replaced, so SetVolume and every FadeVolume step
     *       replace it.  A paused or queued haptic sends nothing
     *       here; Resume and Start send at the current volume.
     */
    void ApplyVolume(Playback One)
    {
        if (One._Source != null)
            One._Source.volume = (float)One._Volume;
        if (One._Video != null)
            One._Video.SetDirectAudioVolume(0, (float)One._Volume);
        if (One._Kind == "Haptic" && One._Playing && !One._Paused)
            SendHapticImpulse(One, RemainingSeconds(One));
    }

    /**
     * @brief Seconds left in one playback's current pass.
     * @param One The playback.
     * @return Duration minus elapsed (elapsed taken modulo the
     *         duration for a loop), never below 0; 0 when the
     *         duration is not known.
     */
    static double RemainingSeconds(Playback One)
    {
        if (One._Duration <= 0.0)
            return 0.0;
        double Elapsed = One._Loop
            ? One._Elapsed % One._Duration : One._Elapsed;
        return Math.Max(0.0, One._Duration - Elapsed);
    }

    /**
     * @brief Buzz both XR controllers for one haptic playback.
     * @param One The haptic playback.
     * @param Seconds How long the impulse runs: the time left in
     *        the pattern, so Pause, Resume, a volume change and
     *        each loop wrap all send exactly the remainder.
     * @note The amplitude sent is the pattern amplitude scaled by
     *       the playback Volume.  When no controller answers --
     *       flat mode, no headset, controllers asleep -- the
     *       timed playback still runs and Finished still fires;
     *       the missing buzz is logged once per playback in
     *       words, never faked and never a Play failure.
     */
    void SendHapticImpulse(Playback One, double Seconds)
    {
        if (Seconds <= 0.0)
            return;
        double Amplitude = Math.Max(0.0,
            Math.Min(1.0, One._Amplitude * One._Volume));
        int Answered = SendImpulseToControllers(
            (float)Amplitude, (float)Seconds);
        if (Answered == 0 && Amplitude > 0.0
            && !One._HapticNoDeviceLogged)
        {
            One._HapticNoDeviceLogged = true;
            Debug.LogWarning("[RiverFlow] Haptic Media \""
                + One._Media + "\" is playing, but no XR controller"
                + " answered with haptic support, so nothing is"
                + " buzzing; the playback still runs its "
                + One._Duration + " seconds and Finished still"
                + " fires.");
        }
    }

    /**
     * @brief Cut one haptic playback's buzz at once.
     * @param One The haptic playback being paused or stopped.
     * @note An impulse already sent cannot be recalled; an
     *       amplitude-0 impulse over the time left replaces it
     *       with silence.  No device answering is not logged
     *       here: cutting a buzz nobody felt is not news.
     */
    void CutHapticImpulse(Playback One)
    {
        SendImpulseToControllers(0.0f,
            (float)Math.Max(0.01, RemainingSeconds(One)));
    }

    /**
     * @brief Send one impulse to every controller that takes one.
     * @param Amplitude 0 to 1; 0 cuts a running buzz.
     * @param Seconds How long the impulse runs.
     * @return How many controllers accepted it, both hands alike:
     *         every device with the Controller characteristic
     *         whose haptic capabilities support an impulse.
     */
    static int SendImpulseToControllers(float Amplitude, float Seconds)
    {
        List<InputDevice> Devices = new List<InputDevice>();
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Controller, Devices);
        int Answered = 0;
        foreach (InputDevice Device in Devices)
        {
            HapticCapabilities Capabilities;
            if (!Device.isValid
                || !Device.TryGetHapticCapabilities(out Capabilities)
                || !Capabilities.supportsImpulse)
                continue;
            if (Device.SendHapticImpulse(0, Amplitude, Seconds))
                Answered++;
        }
        return Answered;
    }

    /**
     * @brief Start one playback from its beginning.
     * @param One The playback; its source object is made on first
     *        use under a lazily created host object, or parented
     *        under the Source object.  Tone and Audio play on an
     *        AudioSource there, spatialBlend 1 under a Source for
     *        positional audio and 0 placeless; Video plays on a
     *        VideoPlayer there, APIOnly because this host has no
     *        display surface, its direct audio carrying the
     *        volume; Haptic sends its impulse to both XR
     *        controllers, Volume scaling the pattern amplitude.
     *        The host clock in AdvanceMedia ends every kind alike,
     *        so Stop, Pause, Resume, Wait, Finished and the
     *        foreground queue mean the same for all of them.
     */
    void StartPlayback(Playback One)
    {
        LoadedResource Record;
        if (!_Loaded.TryGetValue(One._Media, out Record)
            || !IsPlayableKind(Record._Kind))
            return;
        if (One._SourceObject == null)
            One._SourceObject = new GameObject("RiverFlowMedia:" + One._Media);
        if (One._SourceName.Length > 0)
        {
            GameObject Place = ObjectForKey(One._SourceName);
            if (Place != null)
                One._SourceObject.transform.SetParent(Place.transform, false);
        }
        else
        {
            if (_MediaRoot == null)
                _MediaRoot = new GameObject("RiverFlowMedia");
            One._SourceObject.transform.SetParent(_MediaRoot.transform, false);
        }
        One._Elapsed = 0.0;
        One._Queued = false;
        One._Playing = true;
        One._Paused = false;
        if (Record._Duration > 0.0)
            One._Duration = RecordLengthSeconds(Record);
        if (One._Kind == "Video")
        {
            if (One._Video == null)
                One._Video = One._SourceObject.AddComponent<VideoPlayer>();
            // No display surface in this host: APIOnly runs the
            // sound and the clock and shows no picture anywhere.
            One._Video.renderMode = VideoRenderMode.APIOnly;
            One._Video.audioOutputMode = VideoAudioOutputMode.Direct;
            if (Record._VideoClip != null)
            {
                One._Video.source = VideoSource.VideoClip;
                One._Video.clip = Record._VideoClip;
            }
            else
            {
                One._Video.source = VideoSource.Url;
                One._Video.url = Record._VideoUrl;
            }
            One._Video.isLooping = One._Loop;
            One._Video.SetDirectAudioMute(0, false);
            ApplyVolume(One);
            One._Video.Play();
            return;
        }
        if (One._Kind == "Haptic")
        {
            SendHapticImpulse(One, RemainingSeconds(One));
            return;
        }
        if (One._Source == null)
            One._Source = One._SourceObject.AddComponent<AudioSource>();
        One._Source.spatialBlend = One._SourceName.Length > 0 ? 1.0f : 0.0f;
        One._Source.clip = Record._Clip;
        One._Source.volume = (float)One._Volume;
        One._Source.loop = One._Loop;
        One._Source.Play();
    }

    /**
     * @brief Stop one playback or queued Play, no Finished.
     * @param Media The Loadable name.
     * @return True, always: stopping what is not playing is a no-op.
     *         A stopped Wait completes Ok, and a stopped foreground
     *         lets the queue advance.
     */
    bool MediaStop(string Media)
    {
        Playback One;
        if (Media == null || !TryPlayback(Media, out One))
            return true;
        EndPlayback(One, false);
        return true;
    }

    /**
     * @brief Pause or Resume one playback, keeping its place.
     * @param Media The Loadable name.  @param Pause True Pause.
     * @return True, always: pausing what is not playing and
     *         resuming what is not paused are no-ops.  A paused
     *         foreground blocks the queue until resumed or stopped;
     *         a queued Play paused before its turn reaches the
     *         front paused and blocks there the same way.
     */
    bool MediaPause(string Media, bool Pause)
    {
        Playback One;
        if (Media == null || !TryPlayback(Media, out One))
            return true;
        if (Pause)
        {
            if (!One._Paused)
            {
                One._Paused = true;
                if (One._Playing && One._Source != null)
                    One._Source.Pause();
                if (One._Playing && One._Video != null)
                    One._Video.Pause();
                // A buzz already sent cannot be recalled, only
                // cut: an amplitude-0 impulse stops it, and the
                // frozen elapsed clock holds the place.
                if (One._Playing && One._Kind == "Haptic")
                    CutHapticImpulse(One);
            }
            return true;
        }
        if (!One._Paused)
            return true;
        One._Paused = false;
        if (One._Queued)
            return true;
        if (!One._Playing && _ForegroundCurrent == One)
        {
            StartPlayback(One);
            return true;
        }
        if (One._Source != null)
            One._Source.UnPause();
        if (One._Video != null)
            One._Video.Play();
        if (One._Kind == "Haptic" && One._Playing)
            SendHapticImpulse(One, RemainingSeconds(One));
        return true;
    }

    /** @brief SetVolume: now, on the source if one stands. */
    bool MediaSetVolume(LibraryCall Call)
    {
        string Media = ParamString(Call, "Media", "");
        double Volume = ParamFloat(Call, "Volume", 1.0);
        Playback One;
        if (!TryPlayback(Media, out One))
            return true;
        StopVolumeFade(One);
        One._Volume = Volume;
        ApplyVolume(One);
        return true;
    }

    /**
     * @brief FadeVolume over Seconds on the host clock.
     * @param Call Media, Volume, Seconds, Wait.
     * @return True applied (Seconds=0, or nothing playing: there is
     *         no volume to fade and the next Play resets it anyway);
     *         false a Wait fade is running.  A new SetVolume,
     *         FadeVolume or Play of the same Media stops the fade,
     *         its pending Wait completing Ok.  A volume fade runs
     *         while its playback is paused; stopping or ending the
     *         playback completes its Wait Ok.
     */
    bool MediaFadeVolume(LibraryCall Call)
    {
        string Media = ParamString(Call, "Media", "");
        double Volume = ParamFloat(Call, "Volume", 1.0);
        double Seconds = ParamFloat(Call, "Seconds", 0.0);
        bool Wait = ParamBool(Call, "Wait", false);
        Playback One;
        if (!TryPlayback(Media, out One))
            return true;
        StopVolumeFade(One);
        if (Seconds <= 0.0)
        {
            One._Volume = Volume;
            ApplyVolume(One);
            return true;
        }
        One._FadeStartVolume = One._Volume;
        One._FadeTargetVolume = Volume;
        One._FadeSeconds = Seconds;
        One._FadeElapsed = 0.0;
        One._FadePendingCall = Wait ? Call : null;
        return !Wait;
    }

    /** @brief Stop one volume fade, its Wait completing Ok. */
    static void StopVolumeFade(Playback One)
    {
        One._FadeSeconds = 0.0;
        if (One._FadePendingCall != null)
        {
            One._FadePendingCall.Complete(true, "", "");
            One._FadePendingCall = null;
        }
    }

    /**
     * @brief Advance playback and volume fades on the host clock.
     * @param Delta This frame's seconds.  Elapsed advances only for
     *        playing, unpaused playback; a loop wraps; a natural
     *        end fires Flow.Media.Finished before its Wait calls
     *        complete, then the foreground queue advances.
     */
    void AdvanceMedia(double Delta)
    {
        foreach (Playback One in new List<Playback>(_Playbacks.Values))
        {
            if (One._FadeSeconds > 0.0)
            {
                One._FadeElapsed += Delta;
                double Fraction = One._FadeElapsed / One._FadeSeconds;
                if (Fraction >= 1.0)
                {
                    One._Volume = One._FadeTargetVolume;
                    ApplyVolume(One);
                    StopVolumeFade(One);
                }
                else
                {
                    One._Volume = One._FadeStartVolume
                        + (One._FadeTargetVolume - One._FadeStartVolume) * Fraction;
                    ApplyVolume(One);
                }
            }
            if (!One._Playing || One._Paused)
                continue;
            // A Video played before its preparation landed takes
            // its duration here, the frame it becomes known.
            if (One._Duration <= 0.0 && One._Kind == "Video")
            {
                LoadedResource Record;
                if (_Loaded.TryGetValue(One._Media, out Record)
                    && Record._Duration > 0.0)
                    One._Duration = Record._Duration;
                else if (One._Video != null && One._Video.isPrepared
                    && One._Video.length > 0.0)
                    One._Duration = One._Video.length;
            }
            One._Elapsed += Delta;
            if (One._Duration <= 0.0)
                continue;
            if (One._Loop)
            {
                if (One._Elapsed >= One._Duration)
                {
                    One._Elapsed %= One._Duration;
                    // Audio and Video loop on their own players;
                    // a haptic pattern is one impulse, so each
                    // wrap sends the next one.
                    if (One._Kind == "Haptic")
                        SendHapticImpulse(One, RemainingSeconds(One));
                }
                continue;
            }
            if (One._Elapsed >= One._Duration)
                EndPlayback(One, true);
        }
    }

    /**
     * @brief End one playback: natural, stopped, queued or unloaded.
     * @param One The playback.  @param Natural True it played to
     *        its end: Finished fires before its Wait calls complete.
     * @note Host state is made consistent -- out of the table, out
     *       of the queue, source stopped -- before Finished fires,
     *       because firing it can dispatch Resources.Unload for the
     *       released implicit hold synchronously, back into this
     *       host, and that Unload must find nothing half-ended.
     *       The foreground queue advances after, so an Unload of
     *       the finished tone cannot disturb the next playback.
     */
    void EndPlayback(Playback One, bool Natural)
    {
        bool WasCurrent = _ForegroundCurrent == One;
        _Playbacks.Remove(One._Media);
        _ForegroundQueue.Remove(One);
        if (WasCurrent)
            _ForegroundCurrent = null;
        bool WasPlaying = One._Playing;
        One._Playing = false;
        One._Queued = false;
        if (One._Source != null)
            One._Source.Stop();
        if (One._Video != null)
            One._Video.Stop();
        // A natural end needs no cut -- the impulse is spent --
        // but a stopped, unloaded or replaced buzz is cut at
        // once with an amplitude-0 impulse.
        if (WasPlaying && !Natural && One._Kind == "Haptic")
            CutHapticImpulse(One);
        StopVolumeFade(One);
        List<LibraryCall> Waiters = new List<LibraryCall>(One._Waiters);
        One._Waiters.Clear();
        if (Natural)
            FireFinished(One._Media);
        foreach (LibraryCall Waiter in Waiters)
            Waiter.Complete(true, "", "");
        if (WasCurrent)
            AdvanceForegroundQueue();
    }

    /** @brief Start the next queued foreground Play, if any. */
    void AdvanceForegroundQueue()
    {
        if (_ForegroundCurrent != null || _ForegroundQueue.Count == 0)
            return;
        Playback Next = _ForegroundQueue[0];
        _ForegroundQueue.RemoveAt(0);
        _ForegroundCurrent = Next;
        if (Next._Paused)
        {
            Next._Queued = false;
            return;
        }
        StartPlayback(Next);
    }

    /** @brief Fire Flow.Media.Finished; a refusal is logged. */
    void FireFinished(string Media)
    {
        if (_Flow == null || _Flow.IsDisposed)
            return;
        if (!_Flow.FireLibraryEvent("Flow.Media.Finished",
                new FlowNamedValue("Media", FlowValue.FromString(Media))))
            Debug.LogError("[RiverFlow] Flow.Media.Finished(" + Media
                + ") was refused: " + _Flow.LastErrorText());
    }

    /**
     * @brief Stop every playback, Waits completing Ok, no Finished.
     * @note Detach's half of Media: source objects are destroyed
     *       (their AudioSources and VideoPlayers with them), a
     *       running haptic buzz is cut, loaded media records
     *       stand, and a later Attach and Play makes fresh
     *       sources.
     */
    void StopAllPlayback()
    {
        foreach (Playback One in new List<Playback>(_Playbacks.Values))
        {
            _Playbacks.Remove(One._Media);
            bool WasPlaying = One._Playing;
            One._Playing = false;
            One._Queued = false;
            if (One._Source != null)
                One._Source.Stop();
            if (One._Video != null)
                One._Video.Stop();
            if (WasPlaying && One._Kind == "Haptic")
                CutHapticImpulse(One);
            StopVolumeFade(One);
            foreach (LibraryCall Waiter in One._Waiters)
                Waiter.Complete(true, "", "");
            One._Waiters.Clear();
            if (One._SourceObject != null)
                UnityEngine.Object.Destroy(One._SourceObject);
        }
        _ForegroundQueue.Clear();
        _ForegroundCurrent = null;
    }

    /** @brief Whether one Media is playing now, not paused or queued. */
    public bool IsPlaying(string Media)
    {
        Playback One;
        return Media != null && TryPlayback(Media, out One)
            && One._Playing && !One._Paused;
    }

    /** @brief Whether one Media is paused mid-playback or in queue. */
    public bool IsPaused(string Media)
    {
        Playback One;
        return Media != null && TryPlayback(Media, out One)
            && One._Paused;
    }

    /** @brief Whether one foreground Media waits its turn. */
    public bool IsQueued(string Media)
    {
        Playback One;
        return Media != null && TryPlayback(Media, out One)
            && One._Queued;
    }

    /**
     * @brief One Media's current volume.
     * @param Media The Loadable name.
     * @return 0 to 1 while playing, paused or queued; -1 when it
     *         has no playback, so "silent" and "not playing" are
     *         never confused.
     */
    public double CurrentVolume(string Media)
    {
        Playback One;
        return Media != null && TryPlayback(Media, out One)
            ? One._Volume : -1.0;
    }

    /**
     * @brief Where one Media's AudioSource stands (Tone and Audio;
     *        Video and Haptic stand on no AudioSource and answer
     *        false).
     * @param Media The Loadable name.
     * @param ParentName The Source object it is parented under, or
     *        "RiverFlowMedia" for a placeless play, or "".
     * @param SpatialBlend 1 positional, 0 placeless.
     * @return True a source stands; false none was ever started.
     */
    public bool TryGetMediaSource(string Media, out string ParentName,
        out float SpatialBlend)
    {
        ParentName = "";
        SpatialBlend = 0.0f;
        Playback One;
        if (Media == null || !_Playbacks.TryGetValue(Media, out One)
            || One._SourceObject == null || One._Source == null)
            return false;
        Transform Parent = One._SourceObject.transform.parent;
        ParentName = Parent != null ? Parent.gameObject.name : "";
        SpatialBlend = One._Source.spatialBlend;
        return true;
    }

    /**
     * @brief One Flow.Character Call: locomotion, stance, holding,
     *        action, handedness, pressing, packs and Bind.
     * @param Call The call, Params copied by the shim.
     * @return True done synchronously; false a Wait=true MoveTo,
     *         Jump, Play, Press, SitOn, StandUp or AddAnimations
     *         is running and
     *         this call completes when it ends.  A stopped or
     *         replaced Wait completes Ok with no Event, the Place
     *         stopped-move reading throughout.
     * @note The draft's errors, host-side: an Object that is not
     *       registered, or registered but not a character, and an
     *       unknown Gait, Stance, Item, Action or Target throw
     *       NoValue and the Call does nothing; a negative Speed,
     *       Height, Near, Reach, Out, Back or Linger and a bad
     *       Direction, Hand or Handedness throw OutOfRange; an
     *       unloadable or absent pack throws LoadFailed.  While a
     *       character is Write-bound, Move, MoveTo, Stop, Jump,
     *       SetStance, SetHolding, SetHandedness, Play and Press
     *       are validated and then do nothing, as the draft says:
     *       the bound variable is driving it.  SitOn and StandUp
     *       are the same while Write-bound.  Param spellings
     *       this host also accepts, so a declaration choice does
     *       not strand a Flow file: Item or Holding on SetHolding,
     *       Handedness or Hand on SetHandedness, Seat for Target
     *       on SetStance, and a Target object on MoveTo in place
     *       of a Position.
     */
    bool OnCharacterCall(LibraryCall Call)
    {
        switch (Call.Name)
        {
            case "Flow.Character.Move":
                return CharacterMove(Call);
            case "Flow.Character.MoveTo":
                return CharacterMoveTo(Call);
            case "Flow.Character.Stop":
                return CharacterStop(Call);
            case "Flow.Character.Jump":
                return CharacterJump(Call);
            case "Flow.Character.SetStance":
                return CharacterSetStance(Call);
            case "Flow.Character.SetHolding":
                return CharacterSetHolding(Call);
            case "Flow.Character.Play":
                return CharacterPlay(Call);
            case "Flow.Character.Speak":
                return CharacterSpeak(Call);
            case "Flow.Character.SitOn":
                return CharacterSitOn(Call);
            case "Flow.Character.StandUp":
                return CharacterStandUp(Call);
            case "Flow.Character.SetHandedness":
                return CharacterSetHandedness(Call);
            case "Flow.Character.SetAutoPress":
                return CharacterSetAutoPress(Call);
            case "Flow.Character.Press":
                return CharacterPress(Call);
            case "Flow.Character.SetPressStyle":
                return CharacterSetPressStyle(Call);
            case "Flow.Character.SetPressPrivate":
                return CharacterSetPressPrivate(Call);
            case "Flow.Character.AddAnimations":
                return CharacterAddAnimations(Call);
            case "Flow.Character.RemoveAnimations":
                return CharacterRemoveAnimations(Call);
            case "Flow.Character.Bind":
                return CharacterBind(Call);
            case "Flow.Character.Unbind":
                return CharacterUnbind(Call);
            default:
                throw new FlowLibraryException("NoImplementation",
                    "This host does not implement " + Call.Name + ".");
        }
    }

    /**
     * @brief Move: a gait in a direction, until Stop or a new order.
     * @param Call Object; Direction (Forward by default, the eight
     *        compass names relative to facing); Angle, degrees
     *        clockwise from above added to the direction, the
     *        thumbstick reading; Gait (Walk); Speed (0, this
     *        host's own speed for the gait); InPlace (false:
     *        animation only, something else moves the character).
     * @return True, always synchronous: Move starts and goes on.
     * @note The character does not turn to a Move direction -- a
     *       Left move strafes, a Back move backpedals, and turning
     *       is Place.SetRotation, as the draft says.  Gait Idle
     *       stands still.  A Move replaces a MoveTo, whose pending
     *       Wait completes Ok with no Arrived.
     */
    bool CharacterMove(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Direction = ParamString(Call, "Direction", "Forward");
        double DirectionAngle;
        if (!TryDirectionAngle(Direction, out DirectionAngle))
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Direction \"" + Direction
                + "\" is not one of the eight compass directions.");
        double Angle = ParamFloat(Call, "Angle", 0.0);
        string Gait = ParamString(Call, "Gait", "Walk");
        double Speed = ParamFloat(Call, "Speed", 0.0);
        bool InPlace = ParamBool(Call, "InPlace", false);
        RequireKnownName(One, "Gait", Gait, Call.Name);
        RequireNonNegative(Call.Name, "Speed", Speed);
        RequireFinite(Call.Name, "Angle", Angle);
        if (IsWriteBound(One))
            return true;
        if (One._SeatPhase.Length > 0)
        {
            // A Move order stands a seated character off its
            // seat in place first: locomotion never drags a
            // child of the seat point around inside the chair.
            CancelSeating(One, true);
            if (One._Stance == "Sit")
                One._Stance = "Stand";
            One._SeatTarget = "";
        }
        StopLocomotion(One);
        One._Direction = Direction;
        One._Angle = NormalizeAngle(DirectionAngle + Angle);
        One._Gait = Gait;
        One._RequestedSpeed = Speed;
        One._InPlace = InPlace;
        One._Moving = Gait != "Idle";
        One._MoveTo = false;
        One._Speed = One._Moving
            ? ComputeSpeed(One, Gait, Speed) : 0.0;
        AfterCharacterCall(One);
        return true;
    }

    /**
     * @brief MoveTo: walk to a position, turning to face travel.
     * @param Call Object; Position, a Vector3D in world
     *        coordinates (or Target, a registered object whose
     *        position is the destination); Gait (Walk); Speed (0,
     *        this host's own); Near (0: as close as this host can
     *        place it, the exact point); Wait (false: return on
     *        arrival or stop).
     * @return True started, or already there; false Wait=true and
     *         the walk is running.  Arrival fires Arrived with Ok
     *         true before the Wait completes; a walk this host
     *         cannot finish -- a CharacterController held off the
     *         point with no progress -- fires Arrived Ok false,
     *         which is not an Error, and the Wait completes Ok.
     * @note The walk is a straight line in the ground plane at the
     *       character's own height; no NavMesh is consulted, so a
     *       scene that needs pathfinding around furniture is a
     *       later slice, and the blocked reading above is what an
     *       unreachable point hears meanwhile.  Gait Idle reads
     *       as Walk here: a MoveTo is an order to go somewhere.
     */
    bool CharacterMoveTo(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Gait = ParamString(Call, "Gait", "Walk");
        double Speed = ParamFloat(Call, "Speed", 0.0);
        double Near = ParamFloat(Call, "Near", 0.0);
        bool Wait = ParamBool(Call, "Wait", false);
        RequireKnownName(One, "Gait", Gait, Call.Name);
        RequireNonNegative(Call.Name, "Speed", Speed);
        RequireNonNegative(Call.Name, "Near", Near);
        Vector3 Destination;
        string TargetName = ParamObjectAny(Call,
            new string[] { "Target", "Seat" });
        if (HasParam(Call, "Position"))
        {
            double[] Parts = ParamComponents(Call, "Position", 3);
            Destination = new Vector3((float)Parts[0],
                (float)Parts[1], (float)Parts[2]);
        }
        else if (TargetName.Length > 0)
        {
            GameObject Target = ResolveObject(TargetName, Call.Name);
            Destination = Target.transform.position;
        }
        else
            throw new FlowLibraryException("NoValue",
                Call.Name + " was given no Position to move to.");
        if (IsWriteBound(One))
            return true;
        if (One._SeatPhase.Length > 0)
        {
            CancelSeating(One, true);
            if (One._Stance == "Sit")
                One._Stance = "Stand";
            One._SeatTarget = "";
        }
        StopLocomotion(One);
        if (Gait == "Idle")
            Gait = "Walk";
        One._Direction = "Forward";
        One._Angle = 0.0;
        One._Gait = Gait;
        One._RequestedSpeed = Speed;
        One._InPlace = false;
        One._TargetPosition = Destination;
        One._Near = Near;
        One._BlockedSeconds = 0.0;
        One._LastMoveToDistance = -1.0;
        double Distance = GroundDistance(
            One._Object.transform.position, Destination);
        if (Distance <= Math.Max(Near, 0.001))
        {
            One._Moving = false;
            One._MoveTo = false;
            One._Gait = "Idle";
            One._Speed = 0.0;
            FireCharacterEvent("Flow.Character.Arrived",
                new FlowNamedValue("Object",
                    FlowValue.FromString(One._Name)),
                new FlowNamedValue("Ok", FlowValue.FromBool(true)));
            AfterCharacterCall(One);
            return true;
        }
        One._Moving = true;
        One._MoveTo = true;
        One._TurnToTravel = true;
        One._HasLastYaw = false;
        One._Speed = ComputeSpeed(One, Gait, Speed);
        One._PendingMoveTo = Wait ? Call : null;
        AfterCharacterCall(One);
        return !Wait;
    }

    /**
     * @brief Stop: end Move, MoveTo and Play; the character idles.
     * @param Call Object.
     * @return True, always synchronous.  No Arrived, no Finished:
     *       a stopped walk and a stopped action report nothing,
     *       and their pending Waits complete Ok.  A jump and a
     *       press are not Stop's to end and run on.
     */
    bool CharacterStop(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        if (IsWriteBound(One))
            return true;
        if (One._SeatPhase == "Going" || One._SeatPhase == "Turning"
                || One._SeatPhase == "Standing")
        {
            // Stop ends the walk to the seat, or the step-off,
            // where the character stands; a seated character
            // stays seated -- Stop is not StandUp.
            CancelSeating(One, false);
            if (One._Stance == "Sit")
                One._Stance = "Stand";
        }
        StopLocomotion(One);
        StopAction(One);
        One._Gait = "Idle";
        One._Direction = "Forward";
        One._Angle = 0.0;
        One._Speed = 0.0;
        AfterCharacterCall(One);
        return true;
    }

    /**
     * @brief Jump: leave the ground, keep moving in the air, land.
     * @param Call Object; Height (0, this host's own jump height);
     *        InPlace (false: animation and Events only, the
     *        object does not rise -- a headset or a bound
     *        variable owns its height); Wait (false: return on
     *        landing).
     * @return True started, or nothing to jump from; false
     *         Wait=true and the jump is running.  Jumped and then
     *         InAir fire as it leaves the ground, Landed as it
     *         comes back, before the Wait completes.
     * @note A character already in the air, sitting, or prone
     *       cannot jump: that is a no-op, not an error, and a
     *       Wait on it returns at once.  Locomotion is untouched:
     *       a moving character keeps its gait and speed through
     *       the jump, as the draft says.
     */
    bool CharacterJump(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        double Height = ParamFloat(Call, "Height", 0.0);
        bool InPlace = ParamBool(Call, "InPlace", false);
        bool Wait = ParamBool(Call, "Wait", false);
        RequireNonNegative(Call.Name, "Height", Height);
        if (IsWriteBound(One))
            return true;
        if (One._InAir || One._Stance == "Sit"
                || One._Stance == "Prone")
            return true;
        double Rise = Height > 0.0 ? Height : CharacterJumpHeight;
        double Gravity = CharacterGravity > 0.0f
            ? CharacterGravity : 9.81;
        One._GroundY = One._Object.transform.position.y;
        One._VerticalVelocity = Math.Sqrt(2.0 * Gravity * Rise);
        One._InAir = true;
        One._JumpInPlace = InPlace;
        One._JumpRise = 0.0;
        One._PendingJump = Wait ? Call : null;
        FireCharacterEvent("Flow.Character.Jumped",
            new FlowNamedValue("Object",
                FlowValue.FromString(One._Name)));
        FireCharacterEvent("Flow.Character.InAir",
            new FlowNamedValue("Object",
                FlowValue.FromString(One._Name)));
        ApplyAnimator(One, "Jump");
        MarkCharacterChanged(One);
        PushCharacterBinding(One, false);
        return !Wait;
    }

    /**
     * @brief SetStance: Stand, Crouch, Prone, Sit or Swim, and
     *        where to sit.
     * @param Call Object; Stance; and the two optional Params
     *        Doug asked for beyond the draft's stance alone:
     *        Target, a String naming any registered object to
     *        sit on or at -- a chair, a bench, a rock -- whose
     *        SeatPoint or Seat child, when it has one, is the
     *        seat point and whose facing the character takes;
     *        Position, a Vector3D32 world seat point, with
     *        HasPosition saying it was really given (an all-zero
     *        Position without HasPosition reads as not given, so
     *        a Position defaulting to (0,0,0) never teleports a
     *        character who was only told to sit).  Target and
     *        Position together sit at the Position facing the
     *        Target's way.  Neither sits where the character
     *        stands.  The placement is for any stance, so
     *        SetStance Stand with a Target stands the character
     *        at that object, clear of the chair it was in.
     * @return True, always synchronous.  An unknown Stance or
     *       Target throws NoValue and nothing changes, the
     *       stance included.  Sitting ends locomotion -- a
     *       seated character is not walking -- with no Arrived
     *       and a pending MoveTo Wait completing Ok; the other
     *       stances keep a walk going at their own pace.
     * @note The character's origin is put on the seat point, so
     *       the application registers the seat point itself: the
     *       chair object when its origin is the seat, or a
     *       SeatPoint child placed where the sitter's origin
     *       belongs.  Standing up again does not move the
     *       character; Flow says where to stand, as it said
     *       where to sit.
     */
    bool CharacterSetStance(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Stance = ParamStringAny(Call, "Stand",
            new string[] { "Stance", "Value" });
        RequireKnownName(One, "Stance", Stance, Call.Name);
        string TargetName = ParamObjectAny(Call,
            new string[] { "Target", "Seat" });
        GameObject Target = null;
        if (TargetName.Length > 0)
            TargetName = ResolveObjectKey(TargetName, Call.Name,
                out Target);
        Vector3 SeatPosition;
        bool HasSeatPosition = OptionalPosition(Call,
            out SeatPosition);
        if (IsWriteBound(One))
            return true;
        if (One._SeatPhase.Length > 0
                && !(Stance == "Sit" && Target == null
                    && !HasSeatPosition))
        {
            // SetStance is the older seating path and stays
            // working beside SitOn: standing, or sitting
            // somewhere else by teleport, first unparents a
            // SitOn sitter where it sits, so no standing
            // character stays a child of the seat point.  A
            // plain SetStance Sit with nowhere named reaffirms
            // the seat it is already in.
            CancelSeating(One, true);
        }
        One._Stance = Stance;
        if (Stance == "Sit")
        {
            StopLocomotion(One);
            One._Gait = "Idle";
            One._Speed = 0.0;
            One._Angle = 0.0;
        }
        if (Target != null || HasSeatPosition)
        {
            Transform Seat = Target != null
                ? SeatTransformOf(Target) : null;
            Vector3 Point = HasSeatPosition ? SeatPosition
                : Seat.position;
            double Yaw = Seat != null
                ? SeatFacingYaw(Seat.rotation)
                : One._Object.transform.eulerAngles.y;
            TeleportCharacter(One, Point, Yaw);
            One._SeatTarget = TargetName;
            One._GroundY = Point.y;
        }
        else
            One._SeatTarget = Stance == "Sit" ? One._SeatTarget : "";
        if (One._Moving)
            One._Speed = ComputeSpeed(One, One._Gait,
                One._RequestedSpeed);
        AfterCharacterCall(One);
        return true;
    }

    /**
     * @brief SitOn: go to a seat, turn, and sit on it.
     * @param Call Object; Target (""), the seat object -- its
     *        SitPoint child when it has one, else SeatPoint,
     *        Seat, or the object itself, is the seat point;
     *        Position (0,0,0), the seat offset from that point,
     *        or the world seat point when Target is "";
     *        Rotation (0,0,0), Euler degrees the same way;
     *        Gait (Walk) for the walk to the seat; Instant
     *        (false: walk and turn; true: seated at once);
     *        Wait (false: return when seated).
     * @return True started, or already seated there, or seated
     *         at once; false Wait=true and the walk, turn or
     *         seating is running.  A walk this host cannot
     *         finish completes the Wait with Error NoValue in
     *         words, the character standing where it stopped.
     * @note The draft's Sitting pair as written (Doug,
     *       2026-12-22).  The character walks to in front of
     *       the seat, turns to the seat's facing, and sits as
     *       a child of the seat point at local Position --
     *       0,0,0 by default, Doug's rule -- and local
     *       Rotation, stance Sit.  Its CharacterController
     *       stays enabled while seated: disabling it made
     *       the application's own per-frame Move an error
     *       ("Move called on inactive controller", Doug
     *       2026-12-22), and the seated pin, re-asserted
     *       late in the frame, is what holds the pose.
     *       The chair then moves in Flow, not C#, and carries
     *       the sitter until StandUp.  Where it sat down from
     *       (the spot in front of the seat) is kept in
     *       seat-local coordinates for StandUp.  Sitting on a
     *       second seat stands it off the first in place
     *       first; a new SitOn replaces a running one, its
     *       Wait completing Ok.  An unknown Target or Gait
     *       throws NoValue and nothing changes.
     */
    bool CharacterSitOn(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string TargetName = ParamObjectAny(Call,
            new string[] { "Target", "Seat" });
        double[] PositionParts = ParamComponents(Call, "Position", 3);
        double[] RotationParts = ParamComponents(Call, "Rotation", 3);
        string Gait = ParamString(Call, "Gait", "Walk");
        bool Instant = ParamBool(Call, "Instant", false);
        bool Wait = ParamBool(Call, "Wait", false);
        RequireKnownName(One, "Gait", Gait, Call.Name);
        foreach (double Part in PositionParts)
            RequireFinite(Call.Name, "Position", Part);
        foreach (double Part in RotationParts)
            RequireFinite(Call.Name, "Rotation", Part);
        GameObject Target = null;
        string TargetKey = "";
        if (TargetName.Length > 0)
            TargetKey = ResolveObjectKey(TargetName, Call.Name,
                out Target);
        if (IsWriteBound(One))
            return true;
        Transform SeatPoint = Target != null
            ? SeatTransformOf(Target) : null;
        Vector3 Offset = new Vector3((float)PositionParts[0],
            (float)PositionParts[1], (float)PositionParts[2]);
        Vector3 Rotation = new Vector3((float)RotationParts[0],
            (float)RotationParts[1], (float)RotationParts[2]);
        if (One._SeatPhase == "Seated"
                && One._SeatPoint == SeatPoint
                && One._SeatHasTarget == (Target != null)
                && One._SeatOffset == Offset
                && One._SeatRotation == Rotation)
        {
            One._Stance = "Sit";
            if (!One._SeatPoseBegun)
                BeginSeatedPose(One);
            AfterCharacterCall(One);
            return true;
        }
        bool WasSeated = One._SeatPhase == "Seated";
        CancelSeating(One, true);
        StopLocomotion(One);
        if (One._InAir)
        {
            One._InAir = false;
            One._JumpRise = 0.0;
            CompleteCall(One._PendingJump);
            One._PendingJump = null;
        }
        if (!WasSeated)
        {
            One._SeatOriginalParent = One._Object.transform.parent;
            One._SeatOriginalLocalScale =
                One._Object.transform.localScale;
            One._SeatOriginalWorldScale =
                One._Object.transform.lossyScale;
            One._SeatControllerWasEnabled = One._Controller != null
                && One._Controller.enabled;
        }
        // The name Flow gave, for logs and the snapshot: the
        // canonical key of a chair found by path is an
        // ObjectRef marker, which reads as noise in words.
        One._SeatTarget = TargetName;
        One._SeatPoint = SeatPoint;
        One._SeatHasTarget = Target != null;
        One._SeatOffset = Offset;
        One._SeatRotation = Rotation;
        One._SeatWorldPosition = Offset;
        ResetSeatWalk(One, One._Object.transform.position,
            TargetName, true);
        Vector3 Approach = SeatApproachPosition(One);
        One._SeatReturnLocal = One._SeatHasTarget
            ? SeatPoint.InverseTransformPoint(Approach)
            : Approach;
        One._Stance = "Stand";
        if (Gait == "Idle")
            Gait = "Walk";
        One._Gait = Gait;
        One._Direction = "Forward";
        One._Angle = 0.0;
        One._RequestedSpeed = 0.0;
        One._InPlace = false;
        One._Speed = ComputeSpeed(One, Gait, 0.0);
        One._PendingSeat = Wait ? Call : null;
        if (Instant)
        {
            SeatNow(One);
            return true;
        }
        double Distance = GroundDistance(
            One._Object.transform.position, Approach);
        if (Distance > 0.05)
        {
            One._SeatPhase = "Going";
            One._Moving = true;
        }
        else if (Math.Abs(NormalizeAngle(SeatYaw(One)
                - One._Object.transform.eulerAngles.y)) > 1.0)
        {
            One._SeatPhase = "Turning";
            One._SeatTurnYaw =
                One._Object.transform.eulerAngles.y;
            One._SeatTurnYawKnown = true;
            One._Moving = false;
            One._Speed = 0.0;
        }
        else
        {
            SeatNow(One);
            return true;
        }
        Debug.Log("[RiverFlow] Character \"" + One._Name
            + "\" going to seat"
            + (One._SeatTarget.Length > 0
                ? " on \"" + One._SeatTarget + "\"" : "")
            + ": seat point " + DescribePoint(SeatWorldPosition(One))
            + ", approach spot in front of the seat "
            + DescribePoint(Approach) + ", "
            + Distance.ToString("0.00")
            + " metres from where it stands "
            + DescribePoint(One._Object.transform.position) + ".");
        AfterCharacterCall(One);
        return !Wait;
    }

    /**
     * @brief StandUp: stand, and step off where it sat down from.
     * @param Call Object; Wait (false: return when stood and
     *        stepped off).
     * @return True started, or nothing to stand from; false
     *         Wait=true and the step-off is running.
     * @note The draft's Sitting pair as written (Doug,
     *       2026-12-22): stance becomes Stand at once, the
     *       character unparents to the parent it had before
     *       SitOn, its CharacterController is restored, and it
     *       walks to where it sat down from -- kept seat-local,
     *       so a chair Flow spun or slid steps it off beside
     *       where the chair now stands, facing the seat's way.
     *       Standing when not seated is a no-op, not an error,
     *       and a SitOn still walking or turning is cancelled
     *       where it stands, its Wait completing Ok.  A
     *       character seated by SetStance alone steps off to
     *       in front of where it sits.
     */
    bool CharacterStandUp(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        bool Wait = ParamBool(Call, "Wait", false);
        if (IsWriteBound(One))
            return true;
        if (One._SeatPhase == "Going" || One._SeatPhase == "Turning")
        {
            CancelSeating(One, false);
            One._Stance = "Stand";
            One._Gait = "Idle";
            One._Speed = 0.0;
            One._Moving = false;
            AfterCharacterCall(One);
            return true;
        }
        if (One._SeatPhase != "Seated" && One._Stance != "Sit")
        {
            One._Stance = "Stand";
            AfterCharacterCall(One);
            return true;
        }
        Vector3 StepOff;
        double Yaw;
        if (One._SeatPhase == "Seated" && One._SeatHasTarget
                && One._SeatPoint != null)
        {
            StepOff = One._SeatPoint.TransformPoint(
                One._SeatReturnLocal);
            Yaw = SeatYaw(One);
        }
        else if (One._SeatPhase == "Seated")
        {
            StepOff = One._SeatReturnLocal;
            Yaw = SeatYaw(One);
        }
        else
        {
            Vector3 At = One._Object.transform.position;
            Vector3 Forward = One._Object.transform.forward;
            Forward.y = 0.0f;
            if (Forward.sqrMagnitude < 0.001f)
                Forward = Vector3.forward;
            StepOff = At + Forward.normalized * 0.6f;
            Yaw = One._Object.transform.eulerAngles.y;
            One._SeatOriginalParent = One._Object.transform.parent;
            One._SeatOriginalLocalScale =
                One._Object.transform.localScale;
            One._SeatControllerWasEnabled = One._Controller != null
                && One._Controller.enabled;
        }
        Vector3 SeatAt = One._Object.transform.position;
        ResetSeatWalk(One, SeatAt, One._SeatTarget,
            One._SeatPhase == "Seated");
        RestoreSeatedPose(One);
        DetachFromSeat(One);
        One._SeatStepOffPosition = StepOff;
        One._Stance = "Stand";
        One._SeatTarget = "";
        if (One._Controller != null
                && One._SeatControllerWasEnabled
                && !One._Controller.enabled)
            One._Controller.enabled = true;
        TeleportCharacter(One, SeatAt, Yaw);
        One._Gait = "Walk";
        One._Direction = "Forward";
        One._Angle = 0.0;
        One._RequestedSpeed = 0.0;
        One._Speed = ComputeSpeed(One, "Walk", 0.0);
        One._PendingSeat = Wait ? Call : null;
        if (GroundDistance(SeatAt, StepOff) <= 0.05)
        {
            FinishStandUp(One);
            return true;
        }
        One._SeatPhase = "Standing";
        One._Moving = true;
        AfterCharacterCall(One);
        return !Wait;
    }

    /** @brief The seat's world position, offset included. */
    static Vector3 SeatWorldPosition(CharacterState One)
    {
        return One._SeatHasTarget && One._SeatPoint != null
            ? One._SeatPoint.TransformPoint(One._SeatOffset)
            : One._SeatWorldPosition;
    }

    /** @brief The seat's world rotation, offset included. */
    static Quaternion SeatWorldRotation(CharacterState One)
    {
        Quaternion Local = Quaternion.Euler(One._SeatRotation);
        return One._SeatHasTarget && One._SeatPoint != null
            ? One._SeatPoint.rotation * Local
            : Local;
    }

    /**
     * @brief The facing yaw of one seat rotation, degrees.
     * @note A seat marker is authored two ways in the wild:
     *       forward horizontal, the sitter's facing (the
     *       usual convention), or a Z-up chair model's
     *       marker, forward vertical and the seat facing
     *       the marker's DOWN axis -- minus its up axis
     *       projected on the ground (Doug's CaptainChair
     *       SitPoint, 2026-12-22: the chair log reads seat
     *       facing (-1, 0, 0) while the marker's up axis
     *       points (+1, 0, 0), and the application's own
     *       manual sit has always read it that way).  The
     *       sign is the whole rule: plus up put the SitOn
     *       approach spot behind the chair, 180 degrees
     *       from the front, and Captain stopped 3.43
     *       metres short of it (Doug's run, 2026-12-22).
     *       Either authoring seats the character facing
     *       the way the seat faces, and nobody has to
     *       re-author a marker for Flow.
     */
    static double SeatFacingYaw(Quaternion Rotation)
    {
        Vector3 Facing = Rotation * Vector3.forward;
        Facing.y = 0.0f;
        if (Facing.sqrMagnitude < 0.25f)
        {
            Facing = Rotation * Vector3.up;
            Facing = Facing * -1.0f;
            Facing.y = 0.0f;
        }
        if (Facing.sqrMagnitude < 0.001f)
            Facing = Vector3.forward;
        return Math.Atan2(Facing.x, Facing.z) * 180.0 / Math.PI;
    }

    /** @brief The seat's facing yaw, degrees. */
    static double SeatYaw(CharacterState One)
    {
        return SeatFacingYaw(SeatWorldRotation(One));
    }

    /**
     * @brief The seated character's world rotation.
     * @note Upright against gravity at the seat's facing
     *       yaw, plus the Rotation offset Flow gave.  Never
     *       the seat marker's own rotation: inheriting it
     *       laid Captain horizontal with his feet at the
     *       SitPoint (Doug's screenshot, 2026-12-22),
     *       because that marker's forward is vertical.  A
     *       sitter is upright in any chair; the chair's
     *       Flow motion carries the seat point, and the
     *       pin recomputes this each frame, so a chair
     *       that spins turns its sitter with it.
     */
    static Quaternion SeatedWorldRotation(CharacterState One)
    {
        Quaternion Base = One._SeatHasTarget
                && One._SeatPoint != null
            ? One._SeatPoint.rotation : Quaternion.identity;
        return Quaternion.Euler(0.0f,
                (float)SeatFacingYaw(Base), 0.0f)
            * Quaternion.Euler(One._SeatRotation);
    }

    /**
     * @brief Pin a seated character to its seat pose.
     * @note Child of the seat point at the local Position
     *       offset (0,0,0 by default, Doug's rule), local
     *       rotation compensating the marker's rotation so
     *       the world pose is the upright seated one --
     *       the same compensation the application's own
     *       manual sit makes.  With no Target, the world
     *       seat point and the same upright rotation.
     */
    static void PinSeatedPose(CharacterState One)
    {
        if (One._SeatHasTarget && One._SeatPoint != null)
        {
            One._Object.transform.localPosition = One._SeatOffset;
            One._Object.transform.localRotation =
                Quaternion.Inverse(One._SeatPoint.rotation)
                * SeatedWorldRotation(One);
        }
        else if (!One._SeatHasTarget)
        {
            One._Object.transform.position =
                One._SeatWorldPosition;
            One._Object.transform.rotation =
                SeatedWorldRotation(One);
        }
    }

    /** @brief One point in words, invariant decimals, for logs. */
    static string DescribePoint(Vector3 Point)
    {
        System.Globalization.CultureInfo Invariant =
            System.Globalization.CultureInfo.InvariantCulture;
        return "(" + Point.x.ToString("F2", Invariant) + ", "
            + Point.y.ToString("F2", Invariant) + ", "
            + Point.z.ToString("F2", Invariant) + ")";
    }

    /**
     * @brief Where the character stands to sit: in front of the seat.
     * @note One metre in front of the seat point,
     *       at the character's own height, so the walk is the
     *       ground-plane walk MoveTo makes.  This spot is also
     *       where StandUp steps off to.
     */
    static Vector3 SeatApproachPosition(CharacterState One)
    {
        Vector3 Seat = SeatWorldPosition(One);
        double Yaw = SeatYaw(One) * Math.PI / 180.0;
        Vector3 Forward = new Vector3((float)Math.Sin(Yaw), 0.0f,
            (float)Math.Cos(Yaw));
        // One metre, not six tenths: a captain chair's own
        // arms and console hold the capsule well off a spot
        // 0.6 metres in front of the seat point (Doug's run,
        // 2026-12-22, stopped 1.14 metres from that spot).
        Vector3 Approach = Seat + Forward * 1.0f;
        Approach.y = One._Object.transform.position.y;
        return Approach;
    }

    /**
     * @brief Seat the character now: parent, stance, Wait.
     * @note A child of the seat point at local Position (0,0,0
     *       by default) and local Rotation, world scale kept.
     *       The CharacterController is disabled only for the
     *       placement itself, so a seat inside the chair's
     *       own collider does not push the sitter out, and
     *       restored at once: left disabled, the
     *       application's own Move calls error every frame
     *       and its seated pose never shows (Doug,
     *       2026-12-22).  With no Target it is placed at the
     *       world seat point and parents to nothing new.
     */
    void SeatNow(CharacterState One)
    {
        StopLocomotion(One);
        bool ControllerWasEnabled = One._Controller != null
            && One._Controller.enabled;
        if (ControllerWasEnabled)
            One._Controller.enabled = false;
        if (One._SeatHasTarget && One._SeatPoint != null)
        {
            One._Object.transform.SetParent(One._SeatPoint, false);
            PinSeatedPose(One);
            Vector3 SeatScale = One._SeatPoint.lossyScale;
            One._Object.transform.localScale = new Vector3(
                SeatScale.x != 0.0f
                    ? One._SeatOriginalWorldScale.x / SeatScale.x
                    : One._SeatOriginalLocalScale.x,
                SeatScale.y != 0.0f
                    ? One._SeatOriginalWorldScale.y / SeatScale.y
                    : One._SeatOriginalLocalScale.y,
                SeatScale.z != 0.0f
                    ? One._SeatOriginalWorldScale.z / SeatScale.z
                    : One._SeatOriginalLocalScale.z);
        }
        else
            PinSeatedPose(One);
        if (ControllerWasEnabled)
            One._Controller.enabled = true;
        One._SeatPhase = "Seated";
        One._SeatDetourSide = 0;
        One._SeatStallSeconds = 0.0;
        One._Stance = "Sit";
        One._Gait = "Idle";
        One._Speed = 0.0;
        One._Angle = 0.0;
        One._Moving = false;
        One._GroundY = One._Object.transform.position.y;
        LibraryCall Pending = One._PendingSeat;
        One._PendingSeat = null;
        Debug.Log("[RiverFlow] Character \"" + One._Name
            + "\" seated"
            + (One._SeatTarget.Length > 0
                ? " on \"" + One._SeatTarget + "\" at local "
                    + One._SeatOffset
                : " at " + One._SeatWorldPosition) + ".");
        BeginSeatedPose(One);
        CompleteCall(Pending);
        AfterCharacterCall(One);
    }

    /** @brief Finish a StandUp: idle, standing, Wait answered. */
    void FinishStandUp(CharacterState One)
    {
        One._SeatPhase = "";
        One._SeatDetourSide = 0;
        One._SeatStallSeconds = 0.0;
        One._SeatPoint = null;
        One._SeatHasTarget = false;
        One._Stance = "Stand";
        One._Gait = "Idle";
        One._Speed = 0.0;
        One._Angle = 0.0;
        One._Moving = false;
        One._GroundY = One._Object.transform.position.y;
        LibraryCall Pending = One._PendingSeat;
        One._PendingSeat = null;
        Debug.Log("[RiverFlow] Character \"" + One._Name
            + "\" stood up and stepped off.");
        CompleteCall(Pending);
        AfterCharacterCall(One);
    }

    /**
     * @brief Unparent a seated character, keeping its world pose.
     * @note Back to the parent it had before SitOn, at its
     *       original local scale.  Stance and phase are the
     *       caller's to set; this is only the parenting.
     */
    static void DetachFromSeat(CharacterState One)
    {
        if (One._SeatPhase != "Seated")
            return;
        Vector3 At = One._Object.transform.position;
        Quaternion Facing = One._Object.transform.rotation;
        One._Object.transform.SetParent(
            One._SeatOriginalParent, false);
        One._Object.transform.localScale =
            One._SeatOriginalLocalScale;
        One._Object.transform.position = At;
        One._Object.transform.rotation = Facing;
    }

    /**
     * @brief End any seating, its Wait completing Ok.
     * @param KeepWorldPose True unparent a seated character
     *        where it sits (a new SitOn, a SetStance, a Move);
     *        false leave the parenting as it stands (a SitOn
     *        still walking never parented).
     */
    void CancelSeating(CharacterState One, bool KeepWorldPose)
    {
        RestoreSeatedPose(One);
        if (KeepWorldPose)
            DetachFromSeat(One);
        if (One._Controller != null
                && One._SeatPhase == "Seated"
                && One._SeatControllerWasEnabled
                && !One._Controller.enabled)
            One._Controller.enabled = true;
        One._SeatPhase = "";
        One._SeatPoint = null;
        One._SeatHasTarget = false;
        One._SeatDetourSide = 0;
        One._SeatStallSeconds = 0.0;
        CompleteCall(One._PendingSeat);
        One._PendingSeat = null;
    }

    /**
     * @brief The character's Animator, re-found when it is gone.
     * @return True an Animator in the character's hierarchy is
     *         held now; false none is there yet.
     * @note Registration caches the first Animator in the
     *       children, but an application that spawns its body
     *       at runtime -- AdventureHUB's LocalAvatar
     *       instantiates its Avatar body in Awake -- can
     *       register the character before that body exists, or
     *       swap the body under a seated character, and the
     *       cached Animator was then null, destroyed, or on a
     *       body no longer in the hierarchy for good: every
     *       parameter feed silently did nothing while the walk
     *       and the seat pin, which need no Animator, worked
     *       (Doug, 2026-12-22).  So the cache is checked, not
     *       trusted: null, destroyed, or no longer under the
     *       character's object re-finds the first Animator in
     *       the children, inactive included, exactly as
     *       registration found it.  The CharacterController is
     *       re-found the same way when it is missing, for the
     *       seated body drop's height.  Generic host behavior,
     *       the same on PC and Oculus/Android; no scene code.
     */
    static bool EnsureAnimator(CharacterState One)
    {
        if (One == null || One._Object == null)
            return false;
        if (One._Controller == null)
            One._Controller =
                One._Object.GetComponent<CharacterController>();
        Animator Held = One._Animator;
        if (Held != null && Held.gameObject != null
                && Held.transform != null
                && IsUnder(Held.transform, One._Object.transform))
            return true;
        Animator Found =
            One._Object.GetComponentInChildren<Animator>(true);
        if (Found != Held)
        {
            One._Animator = Found;
            One._AnimatorParams = null;
            One._AnimatorParamsFor = null;
        }
        return One._Animator != null;
    }

    /** @brief Whether one transform is another or under it. */
    static bool IsUnder(Transform Child, Transform Root)
    {
        for (Transform At = Child; At != null; At = At.parent)
            if (At == Root)
                return true;
        return false;
    }

    /**
     * @brief How far the seated body drops, in metres.
     * @note The application's own manual sit drops its body
     *       0.45 metres under a 1.7-metre capsule, so the drop
     *       is that share of the character's capsule height --
     *       0.45 at 1.7, scaling with the character -- and the
     *       plain 0.45 when there is no capsule to measure.
     *       A character whose seat point already accounts for
     *       the drop says so with SitOn's Position offset, the
     *       same offset that places it on the seat.
     */
    static float SeatBodyDropAmount(CharacterState One)
    {
        float Height = One._Controller != null
            ? One._Controller.height : 0.0f;
        if (Height <= 0.0f)
            return 0.45f;
        return 0.45f / 1.7f * Height;
    }

    /**
     * @brief The body object to drop for a seated character.
     * @return The Animator's ancestor directly under the
     *         character root, or null when the Animator is on
     *         the root itself or not under it at all.
     * @note The application's manual sit drops its
     *       instantiated body object -- AdventureHUB's
     *       "Avatar", a child of the character root -- while
     *       the Animator sits somewhere inside that body.
     *       Dropping the Animator's own transform instead
     *       leaves the body object where the application
     *       placed it, and the application's own placement of
     *       that body can overwrite the drop; dropping the
     *       ancestor directly under the root is the manual
     *       sit's own move, whatever the body is named and
     *       however deep the Animator is nested inside it.
     *       An Animator on the root itself has no body under
     *       the root to drop: the seat pin owns the root.
     */
    static Transform SeatBodyAncestor(CharacterState One,
        Animator Animator)
    {
        Transform Root = One._Object.transform;
        Transform Body = Animator.transform;
        if (Body == null || Body == Root)
            return null;
        while (Body.parent != null && Body.parent != Root)
            Body = Body.parent;
        return Body.parent == Root ? Body : null;
    }

    /**
     * @brief Whether a controller has one named state.
     * @param Animator The character's Animator.
     * @param State The state's short name, Seated or Idle.
     * @param Target The name to cross-fade to: the short
     *        name, or its Base Layer path when only that is
     *        found.
     * @return True the controller has the state on layer 0.
     * @note A state is looked up by its short name and by
     *       its "Base Layer." path, because controllers in
     *       the wild answer to one spelling or the other and
     *       the seated pose must not depend on which.  The
     *       guard that holds the state compares
     *       shortNameHash, which is the short name's hash
     *       under either spelling.
     */
    static bool SeatStateTarget(Animator Animator, string State,
        out string Target)
    {
        if (Animator.HasState(0, Animator.StringToHash(State)))
        {
            Target = State;
            return true;
        }
        string Path = "Base Layer." + State;
        if (Animator.HasState(0, Animator.StringToHash(Path)))
        {
            Target = Path;
            return true;
        }
        Target = "";
        return false;
    }

    /**
     * @brief Put the visible seated pose on the body, in words.
     * @note SeatNow pins the character's root to the seat
     *       point and the stance feeds Seated true, but that
     *       alone never showed a seated body in Doug's runs
     *       (2026-12-22): the application's manual sit is a
     *       body dropped 0.45 metres, legs bent after the
     *       Animator regardless of any Bool, and only then a
     *       Seated Bool -- and none of that runs when Flow
     *       seats the character, because the application does
     *       not know.  The run after the pose was first added
     *       proved the Bool is not enough on its own: the
     *       Animator on "Avatar" declared Seated, Flow set it
     *       true and re-set it every frame, the body dropped,
     *       and Captain still stood at the chair and then
     *       backed up, because a declared Bool may have no
     *       usable transition behind it and the standing clip
     *       simply continues.  The next run cross-faded the
     *       Seated state on top of the drop and the leg bend,
     *       and Captain seated inside the chair, hands on the
     *       armrests and torso and legs inside the seat and
     *       backrest (Doug's screenshot, 2026-12-22): a seated
     *       clip's hips are already authored down and back
     *       from the standing root, so the clip's own hip
     *       offset plus the manual sit's 0.45-metre drop puts
     *       the hips below the seat surface and the back
     *       inside the backrest.  The pin and the drop already
     *       match the manual sit exactly -- root a child of
     *       the seat point at the local Position offset, body
     *       dropped 0.45 metres at a 1.7-metre capsule -- and
     *       the manual sit never enters that state, which is
     *       why it does not clip.  So the pose is one of two
     *       whole shapes, never both stacked: a controller
     *       that declares the Seated Bool gets the manual sit
     *       itself -- Bool fed true here, by ApplyAnimator,
     *       and re-fed every late frame, body dropped, thighs
     *       bent forward and shins down at the manual sit's
     *       own angles from rest rotations captured before
     *       any bend so standing restores them exactly, and
     *       no state cross-faded by Flow, so no clip hip
     *       offset is added to the drop; a controller with no
     *       Seated Bool but a Seated, Sit or Sitting state is
     *       cross-faded to that state once here and guarded
     *       late in the frame, and then the clip poses the
     *       body whole -- no body drop and no leg bend on top
     *       of it, for the same reason.  The body dropped is
     *       the Animator's
     *       ancestor directly under the character root -- the
     *       instantiated body object the manual sit drops --
     *       not the Animator's own transform nested inside
     *       it, whose drop the application's own body
     *       placement can overwrite; it drops relative to the
     *       local position it had, stored before dropping, so
     *       an application offset is kept and standing
     *       restores it to the metre, and an Animator on the
     *       character's root itself drops nothing, the seat
     *       pin owns the root.  One plain sentence logs the
     *       Animator, the body object dropped, the legs bent
     *       and the state cross-faded, and about a second
     *       later the late re-assert logs the Animator's
     *       current state shortNameHash and the Seated Bool
     *       read back, so a run proves itself in the Console.
     *       No body yet is not an error: the late re-assert
     *       keeps looking and begins the pose when the body
     *       spawns.  Generic host behavior, the same on PC
     *       and Oculus/Android; no scene code.
     */
    void BeginSeatedPose(CharacterState One)
    {
        // Flow seating takes the pose over whole; a manual
        // arm pose already on the arms is kept, not stacked.
        One._ManualSeatPose = false;
        One._ManualSeatPoseAnimator = null;
        if (!EnsureAnimator(One))
        {
            One._SeatPoseBegun = false;
            if (!One._SeatPoseNoBodyLogged)
            {
                One._SeatPoseNoBodyLogged = true;
                Debug.Log("[RiverFlow] Character \"" + One._Name
                    + "\" seated pose: no Animator was found in "
                    + "its hierarchy yet, so there is no body to "
                    + "pose; Flow keeps looking every frame and "
                    + "will pose the body when it appears.");
            }
            return;
        }
        One._SeatPoseNoBodyLogged = false;
        Animator Animator = One._Animator;
        Transform Body = SeatBodyAncestor(One, Animator);
        // A body swapped under the sitter: the old body and
        // its legs go back exactly as they were before the
        // new one is posed, so nothing is left dropped or
        // bent behind.
        if (One._SeatBodyDropped
                && One._SeatBodyTransform != null
                && One._SeatBodyTransform != Body)
        {
            One._SeatBodyTransform.localPosition =
                One._SeatBodyOriginalLocalPosition;
            One._SeatBodyDropped = false;
            One._SeatBodyTransform = null;
        }
        if (One._SeatArmsLowered
                && One._SeatLeftUpperArm != null
                && !IsUnder(One._SeatLeftUpperArm,
                    Animator.transform))
        {
            RestoreSeatArms(One);
            One._SeatArmsLowered = false;
        }
        if (One._SeatLegsBent
                && One._SeatLeftUpperLeg != null
                && !IsUnder(One._SeatLeftUpperLeg,
                    Animator.transform))
        {
            One._SeatLeftUpperLeg.localRotation =
                One._SeatLeftUpperLegRest;
            if (One._SeatLeftLowerLeg != null)
                One._SeatLeftLowerLeg.localRotation =
                    One._SeatLeftLowerLegRest;
            if (One._SeatRightUpperLeg != null)
                One._SeatRightUpperLeg.localRotation =
                    One._SeatRightUpperLegRest;
            if (One._SeatRightLowerLeg != null)
                One._SeatRightLowerLeg.localRotation =
                    One._SeatRightLowerLegRest;
            One._SeatLegsBent = false;
        }
        RefreshAnimatorParams(One);
        bool HasSeatedBool = HasAnimatorParam(One, "Seated",
            AnimatorControllerParameterType.Bool);
        if (HasSeatedBool)
            Animator.SetBool("Seated", true);
        // Capture the legs before any cross-fade, and keep an
        // earlier capture when this same body is begun again
        // already bent, so the rest restored on standing is
        // the standing rest, never the bent shape.
        bool ArmsCaptured = One._SeatArmsLowered
                && One._SeatLeftUpperArm != null
                && IsUnder(One._SeatLeftUpperArm,
                    Animator.transform)
            || CaptureSeatArms(One, Animator);
        bool LegsCaptured = One._SeatLegsBent
                && One._SeatLeftUpperLeg != null
                && IsUnder(One._SeatLeftUpperLeg,
                    Animator.transform)
            || CaptureSeatLegs(One, Animator);
        One._SeatPoseState = "";
        One._SeatPoseStateName = "";
        // No cross-fade when the Seated Bool is declared:
        // that is the manual sit's own path, and entering a
        // seated state on top of the drop below is what
        // seated Captain inside the chair.  The state is the
        // fallback for a controller with no Bool to feed.
        if (!HasSeatedBool)
        {
            foreach (string State in new string[]
                    { "Seated", "Sit", "Sitting" })
            {
                string Target;
                if (SeatStateTarget(Animator, State, out Target))
                {
                    One._SeatPoseState = Target;
                    One._SeatPoseStateName = State;
                    Animator.CrossFade(Target, 0.15f);
                    break;
                }
            }
        }
        bool ClipPosesBody = One._SeatPoseStateName.Length > 0;
        string DropWords;
        if (ClipPosesBody)
        {
            // The seated clip already carries its hips down
            // and back from the standing root; dropping the
            // body as well would sink the hips below the seat
            // surface.  The body transform is still held, so
            // the late re-assert can tell this same body from
            // a swapped one without beginning the pose again.
            One._SeatBodyDropped = false;
            One._SeatBodyTransform = Body;
            One._SeatBodyDrop = 0.0f;
            DropWords = "the body was not dropped, because "
                + "that state's clip already poses the hips "
                + "at seat height and a drop on top of it "
                + "would seat the character inside the chair";
        }
        else if (Body == null)
        {
            One._SeatBodyDropped = false;
            One._SeatBodyTransform = null;
            One._SeatBodyDrop = 0.0f;
            DropWords = "its Animator is on the character's root "
                + "itself, which the seat pin owns, so no "
                + "separate body was dropped";
        }
        else
        {
            if (!One._SeatBodyDropped
                    || One._SeatBodyTransform != Body)
            {
                One._SeatBodyTransform = Body;
                One._SeatBodyOriginalLocalPosition =
                    Body.localPosition;
                One._SeatBodyDrop = SeatBodyDropAmount(One);
                One._SeatBodyDropped = true;
            }
            Body.localPosition =
                One._SeatBodyOriginalLocalPosition
                + new Vector3(0.0f, -One._SeatBodyDrop, 0.0f);
            DropWords = "the body object \"" + Body.name
                + "\" was dropped "
                + One._SeatBodyDrop.ToString("0.00",
                    System.Globalization.CultureInfo
                        .InvariantCulture)
                + " metres from where it stood";
        }
        string LegWords;
        if (ClipPosesBody)
        {
            One._SeatLegsBent = false;
            LegWords = ", and its legs were left to that "
                + "state's clip, not bent on top of it";
        }
        else if (LegsCaptured)
        {
            BendSeatLegs(One);
            One._SeatLegsBent = true;
            LegWords = ", and its legs were bent "
                + "thighs forward and shins down, as a "
                + "manual sit bends them, Bool or no Bool";
        }
        else
        {
            One._SeatLegsBent = false;
            LegWords = ", and it has no leg bones Flow "
                + "can bend";
        }
        string ArmWords;
        if (ArmsCaptured)
        {
            if (!One._SeatArmsLowered)
                One._SeatArmsLoweredAt = Time.time;
            LowerSeatArms(One);
            One._SeatArmsLowered = true;
            ArmWords = ", and its arms were lowered late in "
                + "the frame, upper arms down and forearms "
                + "forward, so its hands rest near the "
                + "armrests or thighs instead of reaching "
                + "high at the consoles as the seated clip "
                + "poses them, and its wrists were oriented "
                + "palms down with fingers forward along "
                + "the forearms"
                + (One._SeatFingerBonesFound
                    ? ", read from its finger bones' "
                        + "positions"
                    : ", no finger bones being found, so "
                        + "from the forearm direction")
                + ", instead of keeping the clip's twisted "
                + "wrist pose";
        }
        else
        {
            One._SeatArmsLowered = false;
            ArmWords = ", and it has no arm bones Flow can "
                + "lower, so its arms keep the seated "
                + "clip's own pose";
        }
        One._SeatPoseBegun = true;
        One._SeatPoseAnimator = Animator;
        One._SeatPoseReadbackPending = true;
        One._SeatPoseReadbackAt = Time.time + 1.0f;
        Debug.Log("[RiverFlow] Character \"" + One._Name
            + "\" seated pose: the Animator on \""
            + Animator.gameObject.name + "\" "
            + (HasSeatedBool
                ? "declares the Seated Bool, so Flow set it true "
                    + "and re-sets it every frame while seated, "
                    + "and Flow cross-faded no state on top of "
                    + "the manual pose, because a seated clip's "
                    + "own hip offset added to the body drop "
                    + "seats the character inside the chair"
                : "declares no Seated Bool")
            + (One._SeatPoseStateName.Length > 0
                ? ", and Flow cross-faded to its \""
                    + One._SeatPoseStateName + "\" state"
                : HasSeatedBool
                    ? ""
                    : ", and it has no Seated, Sit or Sitting "
                        + "state to cross-fade to")
            + "; " + DropWords + LegWords + ArmWords
            + ".  Seated offset: the character root is pinned "
            + (One._SeatHasTarget && One._SeatPoint != null
                ? "as a child of the seat point at local "
                    + DescribePoint(One._SeatOffset)
                    + ", world "
                    + DescribePoint(SeatWorldPosition(One))
                : "at the world seat point "
                    + DescribePoint(One._SeatWorldPosition))
            + ", with no forward offset added beyond the "
            + "Position Flow gave, and the body drop is "
            + One._SeatBodyDrop.ToString("0.00",
                System.Globalization.CultureInfo
                    .InvariantCulture)
            + " metres, so the hips sit on the seat surface "
            + "the seat point marks, back against the "
            + "backrest, not inside it"
            + "; Flow will log the Animator state and the "
            + "Seated readback about a second from now.");
    }

    /**
     * @brief Capture the leg bones and their rest rotations.
     * @return True all four leg bones were found.
     * @note A humanoid Animator answers GetBoneTransform for
     *       its leg bones.  A generic rig does not, and the
     *       application's manual sit bends such a body by
     *       bone name -- Left_UpperLeg and its kin -- so Flow
     *       looks for those names under the Animator when the
     *       humanoid bones are not there.  Either way the
     *       same four transforms are bent and restored, and a
     *       body with neither is left to the drop and the
     *       state, in words in the seated pose sentence.
     */
    static bool CaptureSeatLegs(CharacterState One,
        Animator Animator)
    {
        One._SeatLeftUpperLeg = null;
        One._SeatLeftLowerLeg = null;
        One._SeatRightUpperLeg = null;
        One._SeatRightLowerLeg = null;
        if (Animator.isHuman)
        {
            One._SeatLeftUpperLeg = Animator.GetBoneTransform(
                HumanBodyBones.LeftUpperLeg);
            One._SeatLeftLowerLeg = Animator.GetBoneTransform(
                HumanBodyBones.LeftLowerLeg);
            One._SeatRightUpperLeg = Animator.GetBoneTransform(
                HumanBodyBones.RightUpperLeg);
            One._SeatRightLowerLeg = Animator.GetBoneTransform(
                HumanBodyBones.RightLowerLeg);
        }
        if (One._SeatLeftUpperLeg == null
                || One._SeatLeftLowerLeg == null
                || One._SeatRightUpperLeg == null
                || One._SeatRightLowerLeg == null)
        {
            Transform SearchAt = SeatBodyAncestor(One, Animator);
            if (SearchAt == null)
                SearchAt = Animator.transform;
            foreach (Transform Bone in SearchAt.gameObject
                    .GetComponentsInChildren<Transform>(true))
            {
                if (One._SeatLeftUpperLeg == null
                        && (Bone.name == "Left_UpperLeg"
                            || Bone.name == "LeftUpperLeg"
                            || Bone.name == "Left_UpLeg"
                            || Bone.name == "LeftUpLeg"))
                    One._SeatLeftUpperLeg = Bone;
                else if (One._SeatLeftLowerLeg == null
                        && (Bone.name == "Left_LowerLeg"
                            || Bone.name == "LeftLowerLeg"
                            || Bone.name == "Left_Leg"
                            || Bone.name == "LeftLeg"))
                    One._SeatLeftLowerLeg = Bone;
                else if (One._SeatRightUpperLeg == null
                        && (Bone.name == "Right_UpperLeg"
                            || Bone.name == "RightUpperLeg"
                            || Bone.name == "Right_UpLeg"
                            || Bone.name == "RightUpLeg"))
                    One._SeatRightUpperLeg = Bone;
                else if (One._SeatRightLowerLeg == null
                        && (Bone.name == "Right_LowerLeg"
                            || Bone.name == "RightLowerLeg"
                            || Bone.name == "Right_Leg"
                            || Bone.name == "RightLeg"))
                    One._SeatRightLowerLeg = Bone;
            }
        }
        if (One._SeatLeftUpperLeg == null
                || One._SeatLeftLowerLeg == null
                || One._SeatRightUpperLeg == null
                || One._SeatRightLowerLeg == null)
            return false;
        One._SeatLeftUpperLegRest =
            One._SeatLeftUpperLeg.localRotation;
        One._SeatLeftLowerLegRest =
            One._SeatLeftLowerLeg.localRotation;
        One._SeatRightUpperLegRest =
            One._SeatRightUpperLeg.localRotation;
        One._SeatRightLowerLegRest =
            One._SeatRightLowerLeg.localRotation;
        return true;
    }

    /**
     * @brief Capture the arm bones and their rest rotations.
     * @return True both arms were found whole.
     * @note Humanoid bones first, then the bone names a
     *       generic rig carries, the same fallback the legs
     *       use.  A body with neither keeps the seated
     *       clip's arm pose, in words in the seated pose
     *       sentence.
     */
    static bool CaptureSeatArms(CharacterState One,
        Animator Animator)
    {
        One._SeatLeftUpperArm = null;
        One._SeatLeftLowerArm = null;
        One._SeatLeftHand = null;
        One._SeatLeftMiddle = null;
        One._SeatLeftIndex = null;
        One._SeatLeftLittle = null;
        One._SeatLeftThumb = null;
        One._SeatRightUpperArm = null;
        One._SeatRightLowerArm = null;
        One._SeatRightHand = null;
        One._SeatRightMiddle = null;
        One._SeatRightIndex = null;
        One._SeatRightLittle = null;
        One._SeatRightThumb = null;
        One._SeatFingerBonesFound = false;
        if (Animator.isHuman)
        {
            One._SeatLeftUpperArm = Animator.GetBoneTransform(
                HumanBodyBones.LeftUpperArm);
            One._SeatLeftLowerArm = Animator.GetBoneTransform(
                HumanBodyBones.LeftLowerArm);
            One._SeatLeftHand = Animator.GetBoneTransform(
                HumanBodyBones.LeftHand);
            One._SeatRightUpperArm = Animator.GetBoneTransform(
                HumanBodyBones.RightUpperArm);
            One._SeatRightLowerArm = Animator.GetBoneTransform(
                HumanBodyBones.RightLowerArm);
            One._SeatRightHand = Animator.GetBoneTransform(
                HumanBodyBones.RightHand);
            // The finger proximal bones the wrist orientation
            // reads its hand frame from.  Optional: a rig
            // without them mapped still gets its wrists
            // oriented from the hand's children or the
            // forearm direction, so they never fail capture.
            One._SeatLeftMiddle = Animator.GetBoneTransform(
                HumanBodyBones.LeftMiddleProximal);
            One._SeatLeftIndex = Animator.GetBoneTransform(
                HumanBodyBones.LeftIndexProximal);
            One._SeatLeftLittle = Animator.GetBoneTransform(
                HumanBodyBones.LeftLittleProximal);
            One._SeatLeftThumb = Animator.GetBoneTransform(
                HumanBodyBones.LeftThumbProximal);
            One._SeatRightMiddle = Animator.GetBoneTransform(
                HumanBodyBones.RightMiddleProximal);
            One._SeatRightIndex = Animator.GetBoneTransform(
                HumanBodyBones.RightIndexProximal);
            One._SeatRightLittle = Animator.GetBoneTransform(
                HumanBodyBones.RightLittleProximal);
            One._SeatRightThumb = Animator.GetBoneTransform(
                HumanBodyBones.RightThumbProximal);
        }
        if (One._SeatLeftUpperArm == null
                || One._SeatLeftLowerArm == null
                || One._SeatLeftHand == null
                || One._SeatRightUpperArm == null
                || One._SeatRightLowerArm == null
                || One._SeatRightHand == null
                || One._SeatLeftMiddle == null
                || One._SeatLeftIndex == null
                || One._SeatLeftLittle == null
                || One._SeatRightMiddle == null
                || One._SeatRightIndex == null
                || One._SeatRightLittle == null)
        {
            Transform SearchAt = SeatBodyAncestor(One, Animator);
            if (SearchAt == null)
                SearchAt = Animator.transform;
            foreach (Transform Bone in SearchAt.gameObject
                    .GetComponentsInChildren<Transform>(true))
            {
                if (One._SeatLeftUpperArm == null
                        && (Bone.name == "Left_UpperArm"
                            || Bone.name == "LeftUpperArm"
                            || Bone.name == "Left_Arm"
                            || Bone.name == "LeftArm"))
                    One._SeatLeftUpperArm = Bone;
                else if (One._SeatLeftLowerArm == null
                        && (Bone.name == "Left_LowerArm"
                            || Bone.name == "LeftLowerArm"
                            || Bone.name == "Left_ForeArm"
                            || Bone.name == "LeftForeArm"
                            || Bone.name == "LeftForearm"))
                    One._SeatLeftLowerArm = Bone;
                else if (One._SeatLeftHand == null
                        && (Bone.name == "Left_Hand"
                            || Bone.name == "LeftHand"))
                    One._SeatLeftHand = Bone;
                else if (One._SeatRightUpperArm == null
                        && (Bone.name == "Right_UpperArm"
                            || Bone.name == "RightUpperArm"
                            || Bone.name == "Right_Arm"
                            || Bone.name == "RightArm"))
                    One._SeatRightUpperArm = Bone;
                else if (One._SeatRightLowerArm == null
                        && (Bone.name == "Right_LowerArm"
                            || Bone.name == "RightLowerArm"
                            || Bone.name == "Right_ForeArm"
                            || Bone.name == "RightForeArm"
                            || Bone.name == "RightForearm"))
                    One._SeatRightLowerArm = Bone;
                else if (One._SeatRightHand == null
                        && (Bone.name == "Right_Hand"
                            || Bone.name == "RightHand"))
                    One._SeatRightHand = Bone;
                else if (One._SeatLeftMiddle == null
                        && SeatFingerName(Bone.name, "Left",
                            "Middle"))
                    One._SeatLeftMiddle = Bone;
                else if (One._SeatLeftIndex == null
                        && SeatFingerName(Bone.name, "Left",
                            "Index"))
                    One._SeatLeftIndex = Bone;
                else if (One._SeatLeftLittle == null
                        && (SeatFingerName(Bone.name, "Left",
                                "Little")
                            || SeatFingerName(Bone.name, "Left",
                                "Pinky")))
                    One._SeatLeftLittle = Bone;
                else if (One._SeatLeftThumb == null
                        && SeatFingerName(Bone.name, "Left",
                            "Thumb"))
                    One._SeatLeftThumb = Bone;
                else if (One._SeatRightMiddle == null
                        && SeatFingerName(Bone.name, "Right",
                            "Middle"))
                    One._SeatRightMiddle = Bone;
                else if (One._SeatRightIndex == null
                        && SeatFingerName(Bone.name, "Right",
                            "Index"))
                    One._SeatRightIndex = Bone;
                else if (One._SeatRightLittle == null
                        && (SeatFingerName(Bone.name, "Right",
                                "Little")
                            || SeatFingerName(Bone.name, "Right",
                                "Pinky")))
                    One._SeatRightLittle = Bone;
                else if (One._SeatRightThumb == null
                        && SeatFingerName(Bone.name, "Right",
                            "Thumb"))
                    One._SeatRightThumb = Bone;
            }
        }
        if (One._SeatLeftUpperArm == null
                || One._SeatLeftLowerArm == null
                || One._SeatLeftHand == null
                || One._SeatRightUpperArm == null
                || One._SeatRightLowerArm == null
                || One._SeatRightHand == null)
            return false;
        One._SeatLeftUpperArmRest =
            One._SeatLeftUpperArm.localRotation;
        One._SeatLeftLowerArmRest =
            One._SeatLeftLowerArm.localRotation;
        One._SeatLeftHandRest =
            One._SeatLeftHand.localRotation;
        One._SeatRightUpperArmRest =
            One._SeatRightUpperArm.localRotation;
        One._SeatRightLowerArmRest =
            One._SeatRightLowerArm.localRotation;
        One._SeatRightHandRest =
            One._SeatRightHand.localRotation;
        One._SeatFingerBonesFound =
            One._SeatLeftMiddle != null
            || One._SeatLeftIndex != null
            || One._SeatRightMiddle != null
            || One._SeatRightIndex != null;
        return true;
    }

    /**
     * @brief Whether a bone name is a finger's proximal bone.
     * @note The spellings a generic rig carries for the
     *       first bone of a finger, with or without
     *       underscores and with Proximal, Finger or 1
     *       marking the segment.  Only the proximal segment
     *       counts: its position against the hand's is the
     *       finger direction the wrist orientation reads.
     */
    static bool SeatFingerName(string Name, string Side,
        string Finger)
    {
        return Name == Side + Finger + "Proximal"
            || Name == Side + "_" + Finger + "Proximal"
            || Name == Side + "_" + Finger + "_Proximal"
            || Name == Side + Finger + "FingerProximal"
            || Name == Side + Finger + "1"
            || Name == Side + "_" + Finger + "1"
            || Name == Side + Finger + "Finger1"
            || Name == Side + "_" + Finger + "Finger1";
    }

    /**
     * @brief Aim one bone's child direction in world space.
     * @note The Animator has already posed the bone this
     *       frame; the adjustment rotates the whole arm
     *       segment from where the clip put it to the wanted
     *       direction, blended by Blend so seating eases the
     *       arms down over about half a second instead of
     *       snapping.  World space throughout, so the rig's
     *       bone-local axes never enter into it.
     */
    static void AimSeatBone(Transform Bone, Transform Child,
        Vector3 Wanted, float Blend)
    {
        if (Bone == null || Child == null)
            return;
        Vector3 Current = Child.position - Bone.position;
        if (Current.sqrMagnitude < 0.000001f
                || Wanted.sqrMagnitude < 0.000001f)
            return;
        Quaternion Adjust = Quaternion.FromToRotation(
            Current.normalized, Wanted.normalized);
        if (Blend < 1.0f)
            Adjust = Quaternion.Slerp(Quaternion.identity,
                Adjust, Blend);
        Bone.rotation = Adjust * Bone.rotation;
    }

    /**
     * @brief Lower both arms to rest near armrests or thighs.
     * @note Upper arms down, a little forward and out;
     *       forearms forward and a little down, hands over
     *       the thighs or on the armrests -- the shape of a
     *       person sitting in a chair with nothing to reach
     *       for, derived from the sitter's own facing, never
     *       from the chair, so any seat in any scene gets
     *       the same resting arms (Doug, 2026-12-22: arms
     *       high reaching forward, manual and Flow sit
     *       alike), and the wrists oriented palms down,
     *       fingers forward, after the forearms -- aiming
     *       the arms alone left each hand holding the
     *       clip's wrist twist, fingers curled down off
     *       the armrest (Doug, 2026-12-22).  Re-asserted
     *       late every frame from the
     *       clip's fresh pose, so it cannot wind up.
     */
    static void LowerSeatArms(CharacterState One)
    {
        Vector3 Forward = One._Object != null
            ? One._Object.transform.forward : Vector3.forward;
        Forward.y = 0.0f;
        if (Forward.sqrMagnitude < 0.000001f)
            Forward = Vector3.forward;
        Forward = Forward.normalized;
        Vector3 Right = new Vector3(Forward.z, 0.0f,
            -Forward.x);
        float Blend = (Time.time - One._SeatArmsLoweredAt)
            / 0.5f;
        if (Blend > 1.0f)
            Blend = 1.0f;
        if (Blend < 0.0f)
            Blend = 0.0f;
        Vector3 LeftUpper = (Vector3.down
            + Forward * 0.25f - Right * 0.15f).normalized;
        Vector3 RightUpper = (Vector3.down
            + Forward * 0.25f + Right * 0.15f).normalized;
        Vector3 LeftFore = (Forward
            + Vector3.down * 0.15f
            - Right * 0.05f).normalized;
        Vector3 RightFore = (Forward
            + Vector3.down * 0.15f
            + Right * 0.05f).normalized;
        AimSeatBone(One._SeatLeftUpperArm,
            One._SeatLeftLowerArm, LeftUpper, Blend);
        AimSeatBone(One._SeatLeftLowerArm,
            One._SeatLeftHand, LeftFore, Blend);
        AimSeatBone(One._SeatRightUpperArm,
            One._SeatRightLowerArm, RightUpper, Blend);
        AimSeatBone(One._SeatRightLowerArm,
            One._SeatRightHand, RightFore, Blend);
        // Then the wrists, after the forearms are aimed, so
        // the finger direction is read against the lowered
        // forearm it must continue: palms down on the
        // armrests or thighs, fingers forward, blended with
        // the same blend so the whole arm settles together.
        OrientSeatHand(One._SeatLeftHand,
            One._SeatLeftLowerArm, One._SeatLeftMiddle,
            One._SeatLeftIndex, One._SeatLeftLittle,
            One._SeatLeftThumb, true, Forward, Blend);
        OrientSeatHand(One._SeatRightHand,
            One._SeatRightLowerArm, One._SeatRightMiddle,
            One._SeatRightIndex, One._SeatRightLittle,
            One._SeatRightThumb, false, Forward, Blend);
    }

    /**
     * @brief Turn one seated hand palms down, fingers forward.
     * @note World space throughout, from bone positions
     *       only, so the rig's bone-local axes never enter
     *       into it.  The fingers' current direction is the
     *       hand to its middle proximal bone, or to the
     *       index/little midpoint, or to the centroid of
     *       the hand's own children, or -- a hand with none
     *       of those -- the forearm direction itself.  The
     *       back of the hand is read from the palm plane:
     *       across the palm is index side minus little
     *       side, and the back is the finger direction
     *       crossed with that, signed by which hand it is
     *       (a left palm down has its thumb on the right,
     *       a right palm down on the left).  The hand is
     *       first aimed so its fingers point forward along
     *       the lowered forearm, level, then twisted about
     *       that finger direction until the back of the
     *       hand faces up -- palm down resting.  A hand
     *       whose palm plane cannot be read keeps the aim
     *       only, which still uncurls the fingers forward.
     *       Re-asserted late every frame from the clip's
     *       fresh pose, like the arm aim, so it cannot wind
     *       up, and blended with the arm blend.
     */
    static void OrientSeatHand(Transform Hand,
        Transform LowerArm, Transform Middle, Transform Index,
        Transform Little, Transform Thumb, bool IsLeft,
        Vector3 Forward, float Blend)
    {
        if (Hand == null || Blend <= 0.0f)
            return;
        Vector3 Fore = LowerArm != null
            ? Hand.position - LowerArm.position
            : Vector3.zero;
        Vector3 Wanted = Fore;
        Wanted.y = 0.0f;
        if (Wanted.sqrMagnitude < 0.000001f)
            Wanted = Forward;
        if (Wanted.sqrMagnitude < 0.000001f)
            return;
        Wanted = (Wanted.normalized
            + Vector3.down * 0.05f).normalized;
        Vector3 Fingers = Vector3.zero;
        if (Middle != null)
            Fingers = Middle.position - Hand.position;
        if (Fingers.sqrMagnitude < 0.000001f
                && Index != null && Little != null)
            Fingers = (Index.position + Little.position)
                * 0.5f - Hand.position;
        if (Fingers.sqrMagnitude < 0.000001f
                && Hand.childCount > 0)
        {
            Vector3 Sum = Vector3.zero;
            int Count = 0;
            for (int Child = 0; Child < Hand.childCount;
                    Child++)
            {
                Vector3 Offset = Hand.GetChild(Child).position
                    - Hand.position;
                if (Offset.sqrMagnitude >= 0.000001f)
                {
                    Sum += Offset;
                    Count++;
                }
            }
            if (Count > 0)
                Fingers = Sum * (1.0f / Count);
        }
        if (Fingers.sqrMagnitude < 0.000001f)
            Fingers = Fore;
        if (Fingers.sqrMagnitude < 0.000001f)
            return;
        Fingers = Fingers.normalized;
        Quaternion Adjust = Quaternion.FromToRotation(
            Fingers, Wanted);
        Vector3 Across = Vector3.zero;
        if (Index != null && Little != null)
            Across = Index.position - Little.position;
        else if (Thumb != null && Little != null)
            Across = Thumb.position - Little.position;
        else if (Thumb != null && Index != null)
            Across = Thumb.position - Index.position;
        if (Across.sqrMagnitude >= 0.000001f)
        {
            Vector3 Back = Vector3.Cross(Fingers,
                Across.normalized) * (IsLeft ? 1.0f : -1.0f);
            Back = Adjust * Back;
            Back -= Wanted * Vector3.Dot(Back, Wanted);
            Vector3 Up = Vector3.up
                - Wanted * Vector3.Dot(Vector3.up, Wanted);
            if (Back.sqrMagnitude >= 0.000001f
                    && Up.sqrMagnitude >= 0.000001f)
                Adjust = Quaternion.FromToRotation(
                    Back.normalized, Up.normalized) * Adjust;
        }
        if (Blend < 1.0f)
            Adjust = Quaternion.Slerp(Quaternion.identity,
                Adjust, Blend);
        Hand.rotation = Adjust * Hand.rotation;
    }

    /**
     * @brief Put the arm bones back at their captured rest.
     */
    static void RestoreSeatArms(CharacterState One)
    {
        if (One._SeatLeftUpperArm != null)
            One._SeatLeftUpperArm.localRotation =
                One._SeatLeftUpperArmRest;
        if (One._SeatLeftLowerArm != null)
            One._SeatLeftLowerArm.localRotation =
                One._SeatLeftLowerArmRest;
        if (One._SeatLeftHand != null)
            One._SeatLeftHand.localRotation =
                One._SeatLeftHandRest;
        if (One._SeatRightUpperArm != null)
            One._SeatRightUpperArm.localRotation =
                One._SeatRightUpperArmRest;
        if (One._SeatRightLowerArm != null)
            One._SeatRightLowerArm.localRotation =
                One._SeatRightLowerArmRest;
        if (One._SeatRightHand != null)
            One._SeatRightHand.localRotation =
                One._SeatRightHandRest;
    }

    /**
     * @brief Bend captured legs into the seated shape.
     * @note Absolute from the captured rest, never relative to
     *       the last frame, so re-asserting it late in every
     *       frame cannot wind the legs further round when the
     *       Animator does not reset them.  The angles are the
     *       manual sit's: thigh 80 degrees forward, shin 80
     *       back, a chair's shape.
     */
    static void BendSeatLegs(CharacterState One)
    {
        Quaternion Thigh = Quaternion.Euler(-80.0f, 0.0f, 0.0f);
        Quaternion Shin = Quaternion.Euler(80.0f, 0.0f, 0.0f);
        if (One._SeatLeftUpperLeg != null)
            One._SeatLeftUpperLeg.localRotation =
                One._SeatLeftUpperLegRest * Thigh;
        if (One._SeatLeftLowerLeg != null)
            One._SeatLeftLowerLeg.localRotation =
                One._SeatLeftLowerLegRest * Shin;
        if (One._SeatRightUpperLeg != null)
            One._SeatRightUpperLeg.localRotation =
                One._SeatRightUpperLegRest * Thigh;
        if (One._SeatRightLowerLeg != null)
            One._SeatRightLowerLeg.localRotation =
                One._SeatRightLowerLegRest * Shin;
    }

    /**
     * @brief Hold the seated pose late in the frame.
     * @note The application still runs its own avatar update
     *       while Flow holds the character seated: it feeds
     *       Seated false, cross-fades Idle when its locomotion
     *       sees no movement, resets its body's local
     *       position, and bends or un-bends legs in its own
     *       LateUpdate -- each of which un-sat Captain in
     *       Doug's runs.  This runs after that LateUpdate
     *       (the session's execution order sits above the
     *       avatar's), so Flow's pose is the last word before
     *       the frame is shown: ApplyAnimator has already
     *       re-fed the Bool; this re-drops the body ancestor
     *       to the stored offset, re-bends the legs whether
     *       or not a Bool is declared, and cross-fades back
     *       to the seated state only when the Animator is
     *       neither in it (shortNameHash against the state's
     *       short name, under either spelling of its path)
     *       nor on its way there, so a settled sitter is
     *       never re-cross-faded frame after frame.  A body
     *       that spawned after SeatNow, or an Animator swapped
     *       under the sitter, begins the pose here, in words.
     *       About a second after the pose began, one readback
     *       sentence logs the Animator's current state
     *       shortNameHash and the Seated Bool read back, so
     *       the Console shows what the controller did with
     *       what Flow fed it.
     */
    void ReassertSeatedPose(CharacterState One)
    {
        if (!EnsureAnimator(One))
        {
            One._SeatPoseBegun = false;
            return;
        }
        Transform Body = SeatBodyAncestor(One, One._Animator);
        if (!One._SeatPoseBegun
                || One._SeatPoseAnimator != One._Animator
                || One._SeatBodyTransform != Body)
        {
            BeginSeatedPose(One);
            ApplyAnimator(One, null);
            return;
        }
        if (One._SeatBodyDropped
                && One._SeatBodyTransform != null)
            One._SeatBodyTransform.localPosition =
                One._SeatBodyOriginalLocalPosition
                + new Vector3(0.0f, -One._SeatBodyDrop, 0.0f);
        if (One._SeatLegsBent)
            BendSeatLegs(One);
        if (One._SeatArmsLowered)
            LowerSeatArms(One);
        if (One._SeatPoseState.Length > 0
                && !One._Animator.IsInTransition(0)
                && One._Animator.GetCurrentAnimatorStateInfo(0)
                    .shortNameHash
                    != Animator.StringToHash(
                        One._SeatPoseStateName))
            One._Animator.CrossFade(One._SeatPoseState, 0.15f);
        if (One._SeatPoseReadbackPending
                && Time.time >= One._SeatPoseReadbackAt)
        {
            One._SeatPoseReadbackPending = false;
            LogSeatedPoseReadback(One);
        }
    }

    /**
     * @brief Log what the Animator did with the seated pose.
     * @note One sentence, about a second after seating: the
     *       current state's shortNameHash, whether that hash
     *       is Seated, Sit, Sitting or Idle, and the Seated
     *       Bool read back from the Animator itself -- the
     *       three facts that separate "Flow never fed it"
     *       from "the controller declares the Bool but no
     *       transition takes it anywhere", which is the run
     *       Doug reported (2026-12-22).  The body object and
     *       its held local position and the bent legs are
     *       named too, so the whole pose is in one line.
     */
    void LogSeatedPoseReadback(CharacterState One)
    {
        Animator Animator = One._Animator;
        AnimatorStateInfo Info =
            Animator.GetCurrentAnimatorStateInfo(0);
        RefreshAnimatorParams(One);
        bool HasSeatedBool = HasAnimatorParam(One, "Seated",
            AnimatorControllerParameterType.Bool);
        Debug.Log("[RiverFlow] Character \"" + One._Name
            + "\" seated pose readback about a second after "
            + "seating: the Animator on \""
            + Animator.gameObject.name
            + "\" is in a state with shortNameHash "
            + Info.shortNameHash
            + " (Seated "
            + (Info.shortNameHash
                    == Animator.StringToHash("Seated"))
            + ", Sit "
            + (Info.shortNameHash
                    == Animator.StringToHash("Sit"))
            + ", Sitting "
            + (Info.shortNameHash
                    == Animator.StringToHash("Sitting"))
            + ", Idle "
            + (Info.shortNameHash
                    == Animator.StringToHash("Idle"))
            + "), its Seated Bool reads "
            + (HasSeatedBool
                ? Animator.GetBool("Seated").ToString()
                : "not declared")
            + ", the body object "
            + (One._SeatBodyTransform != null
                ? "\"" + One._SeatBodyTransform.name
                    + "\" is held at local "
                    + One._SeatBodyTransform.localPosition
                : "was not dropped, the Animator being on "
                    + "the root")
            + ", its legs are "
            + (One._SeatLegsBent ? "bent" : "not bent")
            + ", and its arms are "
            + (One._SeatArmsLowered
                ? "lowered, hands near the armrests or thighs, "
                    + "wrists oriented palms down with fingers "
                    + "forward"
                    + (One._SeatFingerBonesFound
                        ? " from its finger bones' positions"
                        : " from the forearm direction, no "
                            + "finger bones being found")
                : "not lowered")
            + ".");
    }

    /**
     * @brief Take the seated pose off, restoring what was there.
     * @note The body returns to the exact local position stored
     *       before the drop, the legs to their captured rest
     *       rotations, and a cross-faded seated state hands
     *       back to Idle when the controller has one -- only
     *       on this transition, never per frame.  A body or
     *       bone already destroyed is simply forgotten.
     *       Standing, cancelling, a Move order and unregister
     *       all come through here, so no path leaves a dropped
     *       or bent body standing.
     */
    void RestoreSeatedPose(CharacterState One)
    {
        if (One._SeatBodyDropped
                && One._SeatBodyTransform != null)
            One._SeatBodyTransform.localPosition =
                One._SeatBodyOriginalLocalPosition;
        One._SeatBodyDropped = false;
        One._SeatBodyTransform = null;
        if (One._SeatLegsBent)
        {
            if (One._SeatLeftUpperLeg != null)
                One._SeatLeftUpperLeg.localRotation =
                    One._SeatLeftUpperLegRest;
            if (One._SeatLeftLowerLeg != null)
                One._SeatLeftLowerLeg.localRotation =
                    One._SeatLeftLowerLegRest;
            if (One._SeatRightUpperLeg != null)
                One._SeatRightUpperLeg.localRotation =
                    One._SeatRightUpperLegRest;
            if (One._SeatRightLowerLeg != null)
                One._SeatRightLowerLeg.localRotation =
                    One._SeatRightLowerLegRest;
        }
        One._SeatLegsBent = false;
        if (One._SeatArmsLowered)
            RestoreSeatArms(One);
        One._SeatArmsLowered = false;
        One._SeatLeftUpperArm = null;
        One._SeatLeftLowerArm = null;
        One._SeatLeftHand = null;
        One._SeatLeftMiddle = null;
        One._SeatLeftIndex = null;
        One._SeatLeftLittle = null;
        One._SeatLeftThumb = null;
        One._SeatRightUpperArm = null;
        One._SeatRightLowerArm = null;
        One._SeatRightHand = null;
        One._SeatRightMiddle = null;
        One._SeatRightIndex = null;
        One._SeatRightLittle = null;
        One._SeatRightThumb = null;
        One._SeatFingerBonesFound = false;
        One._SeatLeftUpperLeg = null;
        One._SeatLeftLowerLeg = null;
        One._SeatRightUpperLeg = null;
        One._SeatRightLowerLeg = null;
        string IdleTarget;
        if (One._SeatPoseState.Length > 0
                && EnsureAnimator(One)
                && SeatStateTarget(One._Animator, "Idle",
                    out IdleTarget))
            One._Animator.CrossFade(IdleTarget, 0.15f);
        One._SeatPoseState = "";
        One._SeatPoseStateName = "";
        One._SeatPoseBegun = false;
        One._SeatPoseAnimator = null;
        One._SeatPoseReadbackPending = false;
        One._SeatPoseNoBodyLogged = false;
        One._ManualSeatPose = false;
        One._ManualSeatPoseAnimator = null;
    }

    /**
     * @brief Re-assert every seated character's pose and stance.
     * @note Called late in the frame by the session, after
     *       the application's own avatar Update and LateUpdate
     *       have run -- the session's execution order must sit
     *       above the avatar component's, or the avatar's own
     *       LateUpdate (its leg bend, its body placement) runs
     *       after this and un-sits the character before the
     *       frame is shown (Doug, 2026-12-22): a
     *       local player component that does not know Flow
     *       seated it rewrites its rotation from look yaw,
     *       moves under gravity and input, and feeds its
     *       Animator Seated false every frame, so the sitter
     *       stood beside the chair in a standing pose while
     *       Flow held it seated (Doug, 2026-12-22).  The
     *       seated pin and the Animator stance are Flow's
     *       while seated, so they are put back last, before
     *       the frame is shown; the application yields by
     *       gating its movement actions in Flow, or by
     *       reading the snapshot's Seated itself.
     */
    public void ReassertSeatedCharacters()
    {
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState One = FindCharacter(Name);
            if (One == null || IsWriteBound(One))
                continue;
            if (One._SeatPhase == "Seated")
            {
                PinSeatedPose(One);
                ApplyAnimator(One, null);
                ReassertSeatedPose(One);
            }
            else if (One._SeatPhase.Length == 0)
                ReassertManualSeatedPose(One);
        }
    }

    /**
     * @brief Arm pose for a character the application seated.
     * @note Manual sitting never goes through Flow seating,
     *       so its arms kept the seated clip's high reach
     *       and twisted wrists while a Flow sit rested flat
     *       (Doug, 2026-12-22).  Late in the frame, after
     *       the application's own update has fed its Seated
     *       Bool, a registered character Flow did not seat
     *       whose Animator Seated Bool reads true is seated
     *       by the application: the same arm lowering and
     *       wrist orientation a Flow sit gets are applied,
     *       and nothing else -- no pin, no body drop, no
     *       leg bend, no Bool feeding; the seat is the
     *       application's.  When the Bool reads false again
     *       the arms go back to their captured rest.  A
     *       character with no Seated Bool declared cannot
     *       be told apart this way and is left alone.
     */
    void ReassertManualSeatedPose(CharacterState One)
    {
        if (!EnsureAnimator(One))
        {
            if (One._ManualSeatPose)
                EndManualSeatedPose(One, false);
            return;
        }
        RefreshAnimatorParams(One);
        bool AppSeated = HasAnimatorParam(One, "Seated",
                AnimatorControllerParameterType.Bool)
            && One._Animator.GetBool("Seated");
        if (!AppSeated)
        {
            if (One._ManualSeatPose)
                EndManualSeatedPose(One, true);
            return;
        }
        if (!One._ManualSeatPose
                || One._ManualSeatPoseAnimator != One._Animator
                || One._SeatLeftUpperArm == null
                || !IsUnder(One._SeatLeftUpperArm,
                    One._Animator.transform))
        {
            bool WasLowered = One._ManualSeatPose
                && One._SeatArmsLowered;
            if (WasLowered)
                RestoreSeatArms(One);
            bool ArmsCaptured =
                CaptureSeatArms(One, One._Animator);
            One._ManualSeatPose = true;
            One._ManualSeatPoseAnimator = One._Animator;
            One._SeatArmsLowered = ArmsCaptured;
            One._SeatArmsLoweredAt = Time.time;
            Debug.Log("[RiverFlow] Character \"" + One._Name
                + "\" manual seated pose: the application "
                + "seated it itself (its Animator Seated Bool "
                + "reads true and Flow did not seat it), so "
                + (ArmsCaptured
                    ? "Flow lowers its arms and orients its "
                        + "wrists palms down with fingers "
                        + "forward, the same resting pose a "
                        + "Flow sit gets"
                        + (One._SeatFingerBonesFound
                            ? ", read from its finger bones' "
                                + "positions"
                            : ", no finger bones being found, "
                                + "so from the forearm "
                                + "direction")
                    : "it has no arm bones Flow can lower, "
                        + "so its arms keep the seated "
                        + "clip's own pose")
                + "; the seat, body and legs stay the "
                + "application's, and the arms go back to "
                + "normal when it stands.");
        }
        if (One._SeatArmsLowered)
            LowerSeatArms(One);
    }

    /**
     * @brief Take the manual arm pose off on standing.
     * @param LogIt Whether to log the sentence; a vanished
     *        Animator is forgotten quietly.
     */
    void EndManualSeatedPose(CharacterState One, bool LogIt)
    {
        if (One._SeatArmsLowered)
            RestoreSeatArms(One);
        One._SeatArmsLowered = false;
        One._SeatLeftUpperArm = null;
        One._SeatLeftLowerArm = null;
        One._SeatLeftHand = null;
        One._SeatLeftMiddle = null;
        One._SeatLeftIndex = null;
        One._SeatLeftLittle = null;
        One._SeatLeftThumb = null;
        One._SeatRightUpperArm = null;
        One._SeatRightLowerArm = null;
        One._SeatRightHand = null;
        One._SeatRightMiddle = null;
        One._SeatRightIndex = null;
        One._SeatRightLittle = null;
        One._SeatRightThumb = null;
        One._SeatFingerBonesFound = false;
        One._ManualSeatPose = false;
        One._ManualSeatPoseAnimator = null;
        if (LogIt)
            Debug.Log("[RiverFlow] Character \"" + One._Name
                + "\" manual seated pose ended: it stood up "
                + "(its Animator Seated Bool reads false "
                + "again), so its arms and wrists are back "
                + "at their captured rest.");
    }

    /**
     * @brief Start one seating walk's steering state clean.
     * @param One The character walking.
     * @param Start Where the walk starts, for the logs.
     * @param TargetName The seat target Flow named, or "".
     * @param SeatKnown Whether SeatWorldPosition means the
     *        seat for this walk (a StandUp from stance alone
     *        has no seat point worth naming).
     * @note Called by SitOn and by StandUp's step-off, so a
     *       detour, a stall budget or a best distance from
     *       an earlier walk never leaks into the next one.
     */
    static void ResetSeatWalk(CharacterState One, Vector3 Start,
        string TargetName, bool SeatKnown)
    {
        One._SeatBlockedSeconds = 0.0;
        One._SeatLastDistance = -1.0;
        One._SeatWalkStart = Start;
        One._SeatWalkTarget = TargetName ?? "";
        One._SeatWalkSeatKnown = SeatKnown;
        One._SeatDetourSide = 0;
        One._SeatLastDetourSide = 0;
        One._SeatDetourSeconds = 0.0;
        One._SeatDetourWedgedSeconds = 0.0;
        One._SeatDetourProgressSeconds = 0.0;
        One._SeatStallSeconds = 0.0;
        One._SeatBestDistance = -1.0;
    }

    /** @brief The walk's target in words, or nothing. */
    static string SeatWalkTargetWords(CharacterState One)
    {
        return One._SeatWalkTarget.Length > 0
            ? " \"" + One._SeatWalkTarget + "\"" : "";
    }

    /**
     * @brief Say a detour side change in one plain sentence.
     * @note Once per side change -- the first detour and
     *       each switch to the other side -- never per
     *       frame, so the Console shows the walk thinking
     *       without flooding it.
     */
    static void LogSeatDetour(CharacterState One, bool Standing,
        Vector3 Destination, double Now, bool Switched)
    {
        Debug.Log("[RiverFlow] Character \"" + One._Name
            + "\" is blocked "
            + (Standing ? "stepping off" : "on the way to")
            + SeatWalkTargetWords(One) + ", "
            + Now.ToString("0.00")
            + " metres from "
            + (Standing ? "the step-off spot "
                : "the approach spot ")
            + DescribePoint(Destination) + " at "
            + DescribePoint(One._Object.transform.position)
            + ", so it walks around to its "
            + (One._SeatDetourSide > 0 ? "right" : "left")
            + (Switched
                ? " instead, the other side having got it no "
                    + "closer"
                : "")
            + ", still heading generally for the spot.");
    }

    /**
     * @brief One character's seating this frame.
     * @note Going walks to in front of the seat, following it
     *       if Flow moves the chair meanwhile, turning to
     *       travel as MoveTo does.  Something in the way is
     *       walked around, not given up on: half a second
     *       with no progress steers the walk sideways --
     *       mostly across its heading, still heading
     *       generally for its spot -- one side first, then
     *       the other when that side is wedged or has had
     *       its turn, and straight again the moment the
     *       distance starts falling.  Only six seconds
     *       without ever getting closer than the walk has
     *       already been ends it standing, its Wait answered
     *       with Error NoValue in words naming the seat, the
     *       spot, where the walk started and where it
     *       stopped.  Blocked close to the spot still seats
     *       from where it stopped, as before: that is the
     *       seat's own collider, not an obstacle to round.
     *       The Standing step-off walks the same way.
     *       Turning faces the seat, then
     *       seats.  Seated re-pins the local offset each frame
     *       -- local 0,0,0 by default, Doug's rule -- so the
     *       chair's Flow motion is the only motion, and a seat
     *       point destroyed under its sitter stands the sitter
     *       where it is, in words.  Standing walks the
     *       step-off to where it sat down from.
     */
    void AdvanceSeating(CharacterState One, double Delta)
    {
        if (One._SeatPhase.Length == 0 || Delta <= 0.0
                || IsWriteBound(One))
            return;
        if (One._SeatPhase == "Seated")
        {
            if (One._SeatHasTarget && One._SeatPoint == null)
            {
                Debug.LogError("[RiverFlow] Character \"" + One._Name
                    + "\" was seated on \"" + One._SeatTarget
                    + "\", whose seat point is gone; it stands"
                    + " where it is.");
                CancelSeating(One, false);
                One._Stance = "Stand";
                One._SeatTarget = "";
                MarkCharacterChanged(One);
                return;
            }
            PinSeatedPose(One);
            return;
        }
        if (One._SeatPhase == "Turning")
        {
            if (!One._SeatTurnYawKnown)
            {
                One._SeatTurnYaw =
                    One._Object.transform.eulerAngles.y;
                One._SeatTurnYawKnown = true;
            }
            double Turned = TurnToward(One._SeatTurnYaw,
                SeatYaw(One), 360.0 * Delta);
            One._SeatTurnYaw = Turned;
            One._Object.transform.rotation =
                Quaternion.Euler(0.0f, (float)Turned, 0.0f);
            if (Math.Abs(NormalizeAngle(SeatYaw(One) - Turned))
                    <= 0.5)
                SeatNow(One);
            return;
        }
        bool Standing = One._SeatPhase == "Standing";
        Vector3 Destination = Standing
            ? One._SeatStepOffPosition
            : SeatApproachPosition(One);
        Vector3 At = One._Object.transform.position;
        double Distance = GroundDistance(At, Destination);
        double Step = One._Speed * Delta;
        if (Distance <= Math.Max(0.05, Step))
        {
            One._SeatDetourSide = 0;
            MoveCharacterBy(One, Destination - At);
            if (Standing)
            {
                FinishStandUp(One);
                return;
            }
            One._Moving = false;
            One._Speed = 0.0;
            if (Math.Abs(NormalizeAngle(SeatYaw(One)
                    - One._Object.transform.eulerAngles.y)) > 1.0)
            {
                One._SeatPhase = "Turning";
                One._SeatTurnYaw =
                    One._Object.transform.eulerAngles.y;
                One._SeatTurnYawKnown = true;
                MarkCharacterChanged(One);
            }
            else
                SeatNow(One);
            return;
        }
        Vector3 Heading = new Vector3(Destination.x - At.x, 0.0f,
            Destination.z - At.z).normalized;
        // On a detour the walk steers mostly across its
        // heading, still heading generally for its spot:
        // the forward share keeps it pressing toward the
        // spot, so the moment the obstacle's edge passes,
        // the distance starts falling and the walk resumes
        // straight.  The controller is never disabled for
        // this -- it is what slides the capsule along the
        // obstacle, and the application moves it every
        // frame besides.
        Vector3 Steer = Heading;
        if (One._SeatDetourSide != 0)
        {
            Vector3 Right = new Vector3(Heading.z, 0.0f,
                -Heading.x);
            Steer = (Heading * 0.35f
                + Right * (float)One._SeatDetourSide).normalized;
        }
        double Wanted = Math.Atan2(Steer.x, Steer.z)
            * 180.0 / Math.PI;
        double TurnedYaw = TurnToward(
            One._Object.transform.eulerAngles.y, Wanted,
            360.0 * Delta);
        One._Object.transform.rotation =
            Quaternion.Euler(0.0f, (float)TurnedYaw, 0.0f);
        // The height comes along: a step-off leaves a seat
        // half a metre up for the ground it sat down from,
        // and a Going walk keeps its own height, its
        // destination being at that height already.
        Vector3 Move = Steer * (float)Step;
        Move.y = (float)((Destination.y - At.y)
            * Math.Min(1.0, Step / Distance));
        MoveCharacterBy(One, Move);
        double Now = GroundDistance(
            One._Object.transform.position, Destination);
        double Moved = GroundDistance(At,
            One._Object.transform.position);
        bool Progress = One._SeatLastDistance < 0.0
            || Now < One._SeatLastDistance - 0.0001;
        // The stall budget: time since this walk last got
        // closer to its spot than it had ever been.  A
        // detour sideways is not progress by this measure
        // -- the distance grows while it rounds the
        // obstacle -- so the budget has to cover rounding
        // it and coming back, which is why it is six
        // seconds and not the old two.
        if (One._SeatBestDistance < 0.0
                || Now < One._SeatBestDistance - 0.05)
        {
            One._SeatBestDistance = Now;
            One._SeatStallSeconds = 0.0;
        }
        else
            One._SeatStallSeconds += Delta;
        // Progress resumes: the obstacle's edge has passed
        // and the distance is falling at a real approach
        // rate, sustained -- one creeping frame up to the
        // obstacle's face is not a way around it, and
        // resuming on it only stalls and detours again in
        // a cycle.  A quarter second of falling distance
        // heads straight for the spot again.  The side
        // that worked is remembered, in case the same
        // obstacle blocks the walk a second time.
        if (One._SeatDetourSide != 0
                && One._SeatLastDistance >= 0.0
                && Now < One._SeatLastDistance - Step * 0.2)
            One._SeatDetourProgressSeconds += Delta;
        else if (One._SeatDetourSide != 0 && !Progress)
            One._SeatDetourProgressSeconds = 0.0;
        if (One._SeatDetourSide != 0
                && One._SeatDetourProgressSeconds >= 0.25)
        {
            One._SeatDetourSide = 0;
            One._SeatDetourSeconds = 0.0;
            One._SeatDetourWedgedSeconds = 0.0;
            One._SeatDetourProgressSeconds = 0.0;
            Debug.Log("[RiverFlow] Character \"" + One._Name
                + "\" found a way around what was blocking it"
                + (Standing ? " stepping off" : " on the way to")
                + SeatWalkTargetWords(One)
                + ", and heads straight for "
                + (Standing ? "the step-off spot "
                    : "the approach spot ")
                + DescribePoint(Destination) + " again, "
                + Now.ToString("0.00")
                + " metres from it at "
                + DescribePoint(One._Object.transform.position)
                + ".");
        }
        if (!Progress)
        {
            One._SeatBlockedSeconds += Delta;
            // Blocked close to the spot is the seat's own
            // collider holding the capsule off the ideal
            // approach point: a character told to sit on
            // that chair seats anyway, turning from where
            // it stopped.  Blocked farther away is a real
            // obstruction and still errors in words.
            // Close is the approach distance plus a capsule:
            // blocked within 1.25 metres of a spot one metre
            // in front of the seat is at the chair, whatever
            // geometry holds the capsule off the spot itself.
            bool Close = Now <= 1.25;
            if (Close && One._SeatBlockedSeconds >= 0.75)
            {
                One._SeatBlockedSeconds = 0.0;
                One._SeatLastDistance = -1.0;
                One._Moving = false;
                One._Speed = 0.0;
                if (Standing)
                {
                    Debug.Log("[RiverFlow] Character \""
                        + One._Name + "\" stepped off"
                        + SeatWalkTargetWords(One) + "; the seat's"
                        + " collider held it "
                        + Now.ToString("0.00")
                        + " metres from the step-off spot.");
                    FinishStandUp(One);
                    return;
                }
                Debug.Log("[RiverFlow] Character \""
                    + One._Name + "\" reached \""
                    + One._SeatTarget + "\"; the seat's"
                    + " collider held it "
                    + Now.ToString("0.00")
                    + " metres from the approach spot "
                    + DescribePoint(Destination) + " (seat point "
                    + DescribePoint(SeatWorldPosition(One)) + ", "
                    + GroundDistance(
                        One._Object.transform.position,
                        SeatWorldPosition(One)).ToString("0.00")
                    + " metres from the seat), stopped at "
                    + DescribePoint(One._Object.transform.position)
                    + ", so it seats from where it stopped.");
                One._SeatPhase = "Turning";
                One._SeatTurnYaw =
                    One._Object.transform.eulerAngles.y;
                One._SeatTurnYawKnown = true;
                MarkCharacterChanged(One);
                return;
            }
            // Blocked farther away is a real obstruction
            // between the character and its spot, and the
            // walk goes around it: half a second stopped
            // starts a detour to one side, a side that is
            // wedged (barely moving at all) or has had two
            // and a half seconds without progress gives way
            // to the other side, and the resume above heads
            // straight again when the distance falls.  The
            // blocked clock restarts on each side change,
            // so the close seat-anyway above needs its own
            // fresh three quarters of a second blocked
            // close, not credit from a detour farther out.
            if (!Close && One._SeatDetourSide == 0
                    && One._SeatBlockedSeconds >= 0.5)
            {
                One._SeatDetourSide = One._SeatLastDetourSide != 0
                    ? One._SeatLastDetourSide : 1;
                One._SeatLastDetourSide = One._SeatDetourSide;
                One._SeatDetourSeconds = 0.0;
                One._SeatDetourWedgedSeconds = 0.0;
                One._SeatDetourProgressSeconds = 0.0;
                One._SeatBlockedSeconds = 0.0;
                LogSeatDetour(One, Standing, Destination, Now,
                    false);
            }
            else if (!Close && One._SeatDetourSide != 0)
            {
                One._SeatDetourSeconds += Delta;
                if (Moved < Step * 0.25)
                    One._SeatDetourWedgedSeconds += Delta;
                else
                    One._SeatDetourWedgedSeconds = 0.0;
                if (One._SeatDetourWedgedSeconds >= 0.75
                        || One._SeatDetourSeconds >= 2.5)
                {
                    One._SeatDetourSide = -One._SeatDetourSide;
                    One._SeatLastDetourSide =
                        One._SeatDetourSide;
                    One._SeatDetourSeconds = 0.0;
                    One._SeatDetourWedgedSeconds = 0.0;
                    One._SeatDetourProgressSeconds = 0.0;
                    One._SeatBlockedSeconds = 0.0;
                    LogSeatDetour(One, Standing, Destination,
                        Now, true);
                }
            }
            // The error is the stall budget running out:
            // six seconds without ever getting closer to
            // the spot than the walk had already been,
            // direct and both detour sides tried.  It names
            // the target, the seat, the spot, where the
            // walk started and where it stopped, so the
            // geometry that beat it can be found in the
            // scene from the log alone.
            if (One._SeatStallSeconds >= 6.0)
            {
                LibraryCall Pending = One._PendingSeat;
                One._PendingSeat = null;
                One._SeatPhase = "";
                One._SeatPoint = null;
                One._SeatHasTarget = false;
                One._SeatDetourSide = 0;
                One._Stance = "Stand";
                One._Gait = "Idle";
                One._Speed = 0.0;
                One._Moving = false;
                Debug.LogError("[RiverFlow] Character \""
                    + One._Name + "\" could not "
                    + (Standing ? "step off" : "reach the seat")
                    + SeatWalkTargetWords(One)
                    + "; it tried walking straight and around "
                    + "both sides of what blocked it for six "
                    + "seconds without getting closer, and "
                    + "stopped "
                    + Now.ToString("0.00")
                    + " metres from the spot it was walking to "
                    + DescribePoint(Destination)
                    + (One._SeatWalkSeatKnown
                        ? " (seat point "
                            + DescribePoint(SeatWorldPosition(One))
                            + ", " + GroundDistance(
                                One._Object.transform.position,
                                SeatWorldPosition(One))
                                .ToString("0.00")
                            + " metres from the seat)"
                        : "")
                    + ". The walk started at "
                    + DescribePoint(One._SeatWalkStart)
                    + " and it stands where it stopped, at "
                    + DescribePoint(One._Object.transform.position)
                    + ".");
                if (Pending != null)
                    Pending.Complete(false, "NoValue",
                        (Standing
                            ? "Flow.Character.StandUp could not step \""
                            : "Flow.Character.SitOn could not reach the seat for \"")
                        + One._Name
                        + "\""
                        + (One._SeatWalkTarget.Length > 0
                            ? " on \"" + One._SeatWalkTarget + "\""
                            : "")
                        + "; it walked straight and around both "
                        + "sides of what blocked it and stopped "
                        + Now.ToString("0.00")
                        + " metres away, and stands there.");
                MarkCharacterChanged(One);
                return;
            }
        }
        else
            One._SeatBlockedSeconds = 0.0;
        One._SeatLastDistance = Now;
    }

    /**
     * @brief SetHolding: None, Pistol or Rifle, or a pack item.
     * @param Call Object; Item (Holding is also accepted).
     * @return True, always synchronous.  Showing the item is the
     *       application's choice, as the draft says: this host
     *       records it, feeds the Animator's Item integer and
     *       Holding bools, and keeps the holding hand out of an
     *       automatic press.
     */
    bool CharacterSetHolding(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Item = ParamStringAny(Call, "None",
            new string[] { "Item", "Holding" });
        RequireKnownName(One, "Item", Item, Call.Name);
        if (IsWriteBound(One))
            return true;
        One._Item = Item;
        AfterCharacterCall(One);
        return true;
    }

    /**
     * @brief Play: one action -- Wave, Point, Nod, Fire, Reload,
     *        or a pack action -- over whatever else is going on.
     * @param Call Object; Action; Wait (false: return when the
     *        action finishes).
     * @return True started; false Wait=true and it is running.
     *        Finished, with the Action, fires as it ends, before
     *        the Wait completes.  A new Play stops the running
     *        action with no Finished and its Wait completing Ok.
     * @note The action is timed on the host clock -- Wave 1.2
     *       seconds, Point and Nod 0.8, Fire 0.3, Reload 1.5, a
     *       pack action 1.0 -- and a trigger named for it, or
     *       Play followed by its name, is set on an Animator
     *       that declares one; with no trigger, a state of the
     *       action's name is cross-faded to when the controller
     *       has one.  ActionCount counts every Play started,
     *       which is what a Bind Write watches for.
     */
    bool CharacterPlay(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Action = ParamString(Call, "Action", "");
        bool Wait = ParamBool(Call, "Wait", false);
        RequireKnownName(One, "Action", Action, Call.Name);
        if (IsWriteBound(One))
            return true;
        StartAction(One, Action, Wait ? Call : null);
        MarkCharacterChanged(One);
        PushCharacterBinding(One, false);
        return !Wait;
    }

    /**
     * @brief Speak: a character speaks one voice line.
     * @param Call Object; Media, a Loadable naming the voice line;
     *        Volume (1); Show (true: Speak also shows the
     *        character; false is an off-screen voice); Wait
     *        (false: return when the line ends).
     * @return True started; false Wait=true and the line is running.
     * @note Generic host behavior, no scene code (Doug,
     *       2026-12-22): the line plays positioned at the
     *       character, Show makes the character object active,
     *       and the mouth moves with the voice loudness when the
     *       character carries an expression player component
     *       (found by type name, so this host needs no avatar
     *       library reference); a character with no face is just
     *       positioned audio.  Speaking again replaces the line,
     *       the replaced Wait completing Ok with no Finished.
     *       A line that ends on its own fires Flow.Media.Finished
     *       before its Wait completes, as Media.Play does, which
     *       is also what releases the DLL's implicit media hold.
     *       Only Tone and Audio records are voice lines; anything
     *       else refuses LoadFailed in words.
     */
    bool CharacterSpeak(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Media = ParamString(Call, "Media", "");
        double Volume = ParamFloat(Call, "Volume", 1.0);
        bool Show = ParamBool(Call, "Show", true);
        bool Wait = ParamBool(Call, "Wait", false);
        if (Volume < 0.0 || Volume > 1.0 || double.IsNaN(Volume))
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Volume must be from 0.0 to 1.0; "
                + Volume + " was given.");
        LoadedResource Record;
        string MediaKey;
        if (!TryLoadedRecord(Media, out Record, out MediaKey)
            || (Record._Kind != "Tone" && Record._Kind != "Audio")
            || Record._Clip == null)
            throw new FlowLibraryException("LoadFailed",
                Call.Name + " Media \"" + Media + "\" is "
                + (Record == null ? "not loaded in this host"
                    : "a loaded " + Record._Kind + " record")
                + ", not a voice line (Tone or Audio), so there is"
                + " nothing to speak.");
        if (IsWriteBound(One))
            return true;
        StopSpeech(One, false);
        if (Show && One._Object != null && !One._Object.activeSelf)
            One._Object.SetActive(true);
        if (One._SpeechSource == null)
        {
            One._SpeechSource =
                One._Object.GetComponent<AudioSource>();
            if (One._SpeechSource == null)
                One._SpeechSource =
                    One._Object.AddComponent<AudioSource>();
            One._SpeechSource.playOnAwake = false;
            One._SpeechSource.spatialBlend = 1.0f;
        }
        One._SpeechSource.clip = Record._Clip;
        One._SpeechSource.volume = (float)Volume;
        One._SpeechSource.loop = false;
        One._SpeechSource.Play();
        One._SpeechMedia = MediaKey;
        One._SpeechElapsed = 0.0;
        One._SpeechDuration = RecordLengthSeconds(Record);
        One._SpeechLevel = 0.0;
        One._PendingSpeak = Wait ? Call : null;
        BindExpressionPlayer(One);
        return !Wait;
    }

    /**
     * @brief Advance every speaking character's mouth and clock.
     * @param Delta Host-clock seconds since the last Update.
     * @note The mouth follows the voice loudness, smoothed, the
     *       prototype's reading; viseme lip sync replaces the
     *       loudness inside this host later and Flow does not
     *       see the difference.  A line whose clip ended, or
     *       whose known duration ran out, ends naturally:
     *       Finished fires, then the Wait completes.
     */
    void AdvanceSpeech(double Delta)
    {
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState One;
            if (!_Characters.TryGetValue(Name, out One)
                || One._SpeechMedia.Length == 0)
                continue;
            if (One._Object == null)
            {
                StopSpeech(One, false);
                continue;
            }
            One._SpeechElapsed += Delta;
            DriveMouth(One);
            bool Ended = One._SpeechSource == null
                || !One._SpeechSource.isPlaying
                || (One._SpeechDuration > 0.0
                    && One._SpeechElapsed >= One._SpeechDuration);
            if (Ended && One._SpeechElapsed > 0.0)
                StopSpeech(One, true);
        }
    }

    /**
     * @brief End one character's line, now.
     * @param One The character.
     * @param Natural True the line ended on its own: Finished
     *        fires.  False it was replaced or settled: no
     *        Finished, the Media.Stop reading.
     * @note The mouth closes either way and a pending Wait
     *       completes Ok after Finished, as Media.Play's does.
     */
    void StopSpeech(CharacterState One, bool Natural)
    {
        if (One._SpeechMedia.Length == 0)
            return;
        string Media = One._SpeechMedia;
        One._SpeechMedia = "";
        One._SpeechElapsed = 0.0;
        One._SpeechDuration = 0.0;
        One._SpeechLevel = 0.0;
        if (One._SpeechSource != null)
            One._SpeechSource.Stop();
        SetJaw(One, 0.0f);
        LibraryCall Pending = One._PendingSpeak;
        One._PendingSpeak = null;
        if (Natural)
            FireFinished(Media);
        CompleteCall(Pending);
    }

    /**
     * @brief Find the character's expression player, if it has one.
     * @param One The character.
     * @note By type name through reflection, so this host carries
     *       no avatar-library reference and a character with no
     *       face simply has no mouth to drive.  The jaw
     *       expression is the one whose name carries jaw and
     *       open, else the first jaw or viseme-aa name, the
     *       prototype's matching.  Blink is slowed to a natural
     *       speed when the component carries those fields.
     */
    void BindExpressionPlayer(CharacterState One)
    {
        One._ExpressionPlayer = null;
        One._JawExpressionId = null;
        if (One._Object == null)
            return;
        foreach (Component Candidate in
                 One._Object.GetComponentsInChildren<Component>(true))
        {
            if (Candidate == null
                || Candidate.GetType().Name != "DynamicExpressionPlayer")
                continue;
            One._ExpressionPlayer = Candidate;
            break;
        }
        if (One._ExpressionPlayer == null)
            return;
        System.Type Kind = One._ExpressionPlayer.GetType();
        SetField(One._ExpressionPlayer, Kind, "EnableBlinking", true);
        SetField(One._ExpressionPlayer, Kind, "BlinkDuration", 0.35f);
        SetField(One._ExpressionPlayer, Kind, "BlinkIntervalMin", 2.0f);
        SetField(One._ExpressionPlayer, Kind, "BlinkIntervalMax", 6.0f);
        SetField(One._ExpressionPlayer, Kind, "EnableSaccades", true);
        System.Reflection.MethodInfo Ids =
            Kind.GetMethod("GetExpressionIds");
        if (Ids == null)
            return;
        string[] Names = Ids.Invoke(One._ExpressionPlayer, null)
            as string[];
        if (Names == null)
            return;
        string Fallback = null;
        foreach (string Id in Names)
        {
            string Lower = Id.ToLowerInvariant();
            if (Lower.Contains("jaw") && Lower.Contains("open"))
            {
                One._JawExpressionId = Id;
                return;
            }
            if (Fallback == null && (Lower.Contains("jaw")
                || (Lower.Contains("viseme") && Lower.Contains("aa"))))
                Fallback = Id;
        }
        One._JawExpressionId = Fallback;
    }

    /** @brief Set one public field by name, when it stands. */
    static void SetField(Component Target, System.Type Kind,
        string Name, object Value)
    {
        System.Reflection.FieldInfo Field = Kind.GetField(Name);
        if (Field != null)
            Field.SetValue(Target, Value);
    }

    /**
     * @brief Move the mouth with the voice loudness, smoothed.
     * @param One The speaking character.
     */
    void DriveMouth(CharacterState One)
    {
        if (One._ExpressionPlayer == null
            || One._JawExpressionId == null
            || One._SpeechSource == null
            || !One._SpeechSource.isPlaying)
            return;
        float[] Samples = new float[256];
        One._SpeechSource.GetOutputData(Samples, 0);
        double Sum = 0.0;
        foreach (float Sample in Samples)
            Sum += Sample * Sample;
        double Level = Math.Sqrt(Sum / Samples.Length);
        One._SpeechLevel += (Level - One._SpeechLevel) * 0.5;
        double Jaw = One._SpeechLevel * 6.0;
        if (Jaw > 1.0)
            Jaw = 1.0;
        SetJaw(One, (float)Jaw);
    }

    /**
     * @brief Set the jaw expression, 0 closed to 1 open.
     * @param One The character.
     * @param Jaw The jaw amount.
     */
    void SetJaw(CharacterState One, float Jaw)
    {
        if (One._ExpressionPlayer == null
            || One._JawExpressionId == null)
            return;
        System.Reflection.MethodInfo Set =
            One._ExpressionPlayer.GetType().GetMethod(
                "SetExpression",
                new System.Type[] { typeof(string), typeof(float) });
        if (Set != null)
            Set.Invoke(One._ExpressionPlayer,
                new object[] { One._JawExpressionId, Jaw });
    }

    /**
     * @brief SetHandedness: Right, Left or Both; starts Right.
     * @param Call Object; Handedness (Hand is also accepted).
     * @return True, always synchronous.  The main hand holds the
     *       item, does one-hand actions, and breaks a press tie;
     *       changing it moves the held item in the state this
     *       host reports and in the Animator's Handedness
     *       integer.  Both reads as Right for the tie and the
     *       holding hand, either hand being main.
     */
    bool CharacterSetHandedness(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string Handedness = ParamStringAny(Call, "Right",
            new string[] { "Handedness", "Hand" });
        if (Handedness != "Right" && Handedness != "Left"
                && Handedness != "Both")
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Handedness \"" + Handedness
                + "\" is not Right, Left or Both.");
        if (IsWriteBound(One))
            return true;
        One._Handedness = Handedness;
        AfterCharacterCall(One);
        return true;
    }

    /**
     * @brief SetAutoPress: this character presses what is clicked.
     * @param Call Object; Enabled (true).
     * @return True, always synchronous.  One character at a time:
     *       enabling one disables the last.  From then on an
     *       Interaction click -- a mouse click this host picks,
     *       or SimulateClick -- fires Clicked at once, never
     *       delayed, and the character then presses the clicked
     *       object at the clicked point when the click carried
     *       one.  A Write-bound character is not moved by it,
     *       as the draft says, and a character does not press
     *       itself.  The press itself does not click: no Clicked
     *       comes from pressing, here or in Press.
     */
    bool CharacterSetAutoPress(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        bool Enabled = ParamBool(Call, "Enabled", true);
        if (Enabled)
        {
            foreach (string Name in _CharacterOrder)
            {
                CharacterState Other;
                if (_Characters.TryGetValue(Name, out Other))
                    Other._AutoPress = Other == One;
            }
            _AutoPressCharacter = One._Name;
        }
        else
        {
            One._AutoPress = false;
            if (_AutoPressCharacter == One._Name)
                _AutoPressCharacter = "";
        }
        return true;
    }

    /**
     * @brief Press: a finger out to a target, touch, back, linger.
     * @param Call Object; Target, an object by name, path or
     *        ObjectRef; Hand
     *        (Auto: the nearer index finger, a tie to the main
     *        hand, and never the holding hand unless it is
     *        named); Wait (false: return when the whole press
     *        ends, after the linger).  A Position Param, when
     *        the declaration carries one, is the exact point
     *        pressed on the target; without it the point is the
     *        target bounds nearest the pressing hand.
     * @return True started, or out of reach; false Wait=true and
     *         the press is running.  Pressed, with Object, Target
     *        and Hand, fires at the touch.  Out of reach is not
     *        pressed and not an error, and its Wait returns at
     *        once.  An unknown Target throws NoValue, a bad Hand
     *        OutOfRange.  Pressing does not click.
     * @note The hands are independent: a press with one hand
     *       leaves the other hand's press running, and a new
     *       press with a hand already reaching out retargets it
     *       with no Pressed for the interrupted reach and its
     *       Wait completing Ok.  No lean, turn or step: the
     *       character stands as it stood, and a tracked hand is
     *       never moved by this -- there is no tracked hand in
     *       this host, only the Animator parameters and the
     *       recorded press point an application reads back.
     */
    bool CharacterPress(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string TargetName = ParamObjectString(Call, "Target", "");
        string Hand = ParamString(Call, "Hand", "Auto");
        bool Wait = ParamBool(Call, "Wait", false);
        if (Hand != "Auto" && Hand != "Left" && Hand != "Right")
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Hand \"" + Hand
                + "\" is not Auto, Left or Right.");
        GameObject Target;
        TargetName = ResolveObjectKey(TargetName, Call.Name,
            out Target);
        Vector3 Point;
        bool HasPoint = OptionalPosition(Call, out Point);
        if (IsWriteBound(One))
            return true;
        bool Started = StartPress(One, TargetName,
            HasPoint ? Point : (Vector3?)null, Hand,
            Wait ? Call : null);
        AfterCharacterCall(One);
        return !Wait || !Started;
    }

    /**
     * @brief SetPressStyle: how far and how the finger presses.
     * @param Call Object; Reach (0, this host's own reach);
     *        Out (0.1 seconds reaching), Back (0.2, the retreat
     *        after the touch), Linger (0.5, held near the target
     *        before the press ends and the next press starts
     *        from there in spirit -- the timing is what this
     *        host keeps).  With no Object, or an empty one, the
     *        style is set on every registered character.
     * @return True, always synchronous.  A negative Reach, Out,
     *       Back or Linger throws OutOfRange and nothing changes.
     */
    bool CharacterSetPressStyle(LibraryCall Call)
    {
        double Reach = ParamFloat(Call, "Reach", 0.0);
        double Out = ParamFloat(Call, "Out", 0.1);
        double Back = ParamFloat(Call, "Back", 0.2);
        double Linger = ParamFloat(Call, "Linger", 0.5);
        RequireNonNegative(Call.Name, "Reach", Reach);
        RequireNonNegative(Call.Name, "Out", Out);
        RequireNonNegative(Call.Name, "Back", Back);
        RequireNonNegative(Call.Name, "Linger", Linger);
        string ObjectName = ParamObjectString(Call, "Object", "");
        List<CharacterState> Targets = new List<CharacterState>();
        if (ObjectName.Length > 0)
            Targets.Add(ResolveCharacter(ObjectName, Call.Name));
        else
            foreach (string Name in _CharacterOrder)
            {
                CharacterState One = FindCharacter(Name);
                if (One != null)
                    Targets.Add(One);
            }
        foreach (CharacterState One in Targets)
        {
            One._PressReach = Reach;
            One._PressOut = Out;
            One._PressBack = Back;
            One._PressLinger = Linger;
        }
        return true;
    }

    /**
     * @brief SetPressPrivate: a target whose presses stay private.
     * @param Call Object; Target, an object by name, path or
     *        ObjectRef; Private
     *        (true).  With no Object, or an empty one, the mark
     *        is set on every registered character.
     * @return True, always synchronous.  A private press still
     *       presses and still fires Pressed here; it never
     *       changes a bound State variable -- PressHand, PressAt
     *       and PressCount in a Bind Read keep the last public
     *       press -- as the draft requires.  An unknown Target
     *       throws NoValue.
     */
    bool CharacterSetPressPrivate(LibraryCall Call)
    {
        string TargetName = ParamObjectString(Call, "Target", "");
        bool Private = ParamBool(Call, "Private", true);
        GameObject Target;
        TargetName = ResolveObjectKey(TargetName, Call.Name,
            out Target);
        string ObjectName = ParamObjectString(Call, "Object", "");
        List<CharacterState> Targets = new List<CharacterState>();
        if (ObjectName.Length > 0)
            Targets.Add(ResolveCharacter(ObjectName, Call.Name));
        else
            foreach (string Name in _CharacterOrder)
            {
                CharacterState One = FindCharacter(Name);
                if (One != null)
                    Targets.Add(One);
            }
        foreach (CharacterState One in Targets)
        {
            if (Private)
                One._PrivateTargets.Add(TargetName);
            else
                One._PrivateTargets.Remove(TargetName);
        }
        return true;
    }

    /**
     * @brief AddAnimations: add one animation pack to a character.
     * @param Call Pack, the Loadable Name of the pack; Object
     *        (empty: every character, and characters registered
     *        later); Wait (false), answered at once here -- the
     *        pack is already loaded when this host is called, the
     *        DLL having loaded it first as the draft describes.
     * @return True added, or already added: re-adding a pack is
     *       a no-op.  A Pack naming no Loadable in scope never
     *       reaches this host -- the DLL refuses it LoadFailed
     *       before dispatch -- and an empty Pack throws
     *       LoadFailed here; an Object that is not a character
     *       throws NoValue.
     * @note The pack stub, stated plainly: a pack whose loaded
     *       asset is an AnimatorOverrideController is really put
     *       on the character's Animator, the last pack added
     *       winning, and really taken off again on removal.  Any
     *       other pack -- loaded as a file, a bundle or a
     *       primitive, or not loaded yet, the DLL's pack loading
     *       being a later slice -- is recorded by name and adds
     *       its Pack.Name gait,
     *       stance, item and action names to what this host
     *       knows, which is the draft's naming rule; the
     *       animations behind those names are the application's
     *       Animator's business until a pack format is chosen.
     *       A pack added to a Write-bound character applies at
     *       once, the missed Action aside, because the next
     *       Write state it reads is judged against the new names.
     */
    bool CharacterAddAnimations(LibraryCall Call)
    {
        string Pack = ParamStringAny(Call, "",
            new string[] { "Pack", "Name" });
        string ObjectName = ParamObjectString(Call, "Object", "");
        CharacterState One = ObjectName.Length > 0
            ? ResolveCharacter(ObjectName, Call.Name) : null;
        if (Pack.Length == 0)
            throw new FlowLibraryException("LoadFailed",
                Call.Name + " was given no Pack to add.");
        LoadedResource Record;
        _Loaded.TryGetValue(Pack, out Record);
        if (One != null)
            AddPackTo(One, Pack, Record);
        else
        {
            if (!_GlobalPacks.Contains(Pack))
                _GlobalPacks.Add(Pack);
            foreach (string Name in _CharacterOrder)
            {
                CharacterState Each = FindCharacter(Name);
                if (Each != null)
                    ApplyPackController(Each, Pack, Record);
            }
        }
        return true;
    }

    /**
     * @brief RemoveAnimations: take one pack off a character.
     * @param Call Pack; Object (empty: off every character).
     * @return True, always synchronous: removing a pack that is
     *       not there is a no-op, as the draft says.  What the
     *       pack was supplying falls back: a pack gait to Walk
     *       at the Walk speed, a pack stance to Stand, a pack
     *       item to None, and a pack action stops with no
     *       Finished and its Wait completing Ok.  An override
     *       controller the pack put on comes off and the one
     *       under it -- an earlier pack's, or the character's
     *       own -- goes back on.
     */
    bool CharacterRemoveAnimations(LibraryCall Call)
    {
        string Pack = ParamStringAny(Call, "",
            new string[] { "Pack", "Name" });
        string ObjectName = ParamObjectString(Call, "Object", "");
        if (ObjectName.Length > 0)
        {
            CharacterState One = ResolveCharacter(ObjectName,
                Call.Name);
            RemovePackFrom(One, Pack);
            AfterCharacterCall(One);
            return true;
        }
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState Each = FindCharacter(Name);
            if (Each == null)
                continue;
            RemovePackFrom(Each, Pack);
            AfterCharacterCall(Each);
        }
        _GlobalPacks.Remove(Pack);
        return true;
    }

    /**
     * @brief Bind: share this character's State through a variable.
     * @param Call Object; VarRef, a Flow.Character.State variable;
     *        Direction (Read; Write makes the character do what
     *        the variable says, in place; Both does both, the
     *        Read push keeping the variable the character's own
     *        state and the Write poll applying what somebody else
     *        set in it).
     * @return True, always synchronous.  One binding per
     *       character: a new Bind replaces the old.  Read sets
     *       the variable at once, inside this handler, and on
     *       every change after, private presses withheld.  Write
     *       takes the variable as it stands at Bind -- gait,
     *       angle, speed, stance, item, airborne and handedness
     *       applied, the Action and press counts remembered and
     *       NOT acted on, so a late joiner does not wave or
     *       press for a count that changed before it arrived --
     *       and then polls it each Update.  A VarRef that is not
     *       a Flow.Character.State variable throws NoValue; a
     *       bad Direction throws OutOfRange.
     * @note Position is not in State and is not bound here: it is
     *       shared separately through Place.Bind, as the draft
     *       says, and a Write-bound character moves in place.
     */
    bool CharacterBind(LibraryCall Call)
    {
        CharacterState One = ResolveCharacter(
            ParamObjectString(Call, "Object", ""), Call.Name);
        string VarRef = ParamString(Call, "VarRef", "");
        string Direction = ParamString(Call, "Direction", "Read");
        if (Direction != "Read" && Direction != "Write"
                && Direction != "Both")
            throw new FlowLibraryException("OutOfRange",
                Call.Name + " Direction \"" + Direction
                + "\" is not Read, Write or Both.");
        if (_Flow == null)
            throw new FlowLibraryException("LibraryUnavailable",
                Call.Name + " has no Flow instance to bind "
                + VarRef + " in.");
        FlowValue Variable = _Flow.GetVariable(VarRef);
        if (!IsCharacterStateValue(Variable))
            throw new FlowLibraryException("NoValue",
                Call.Name + " VarRef \"" + VarRef
                + "\" is not a Flow.Character.State variable.");
        One._BindVarRef = VarRef;
        One._BindDirection = Direction;
        One._WriteSeen = "";
        One._WriteBoundSeen = false;
        if (Direction == "Write" || Direction == "Both")
            ApplyWriteState(One, Variable, true);
        if (Direction == "Read" || Direction == "Both")
        {
            One._BindDirty = true;
            if (!PushCharacterBinding(One, true))
            {
                One._BindVarRef = "";
                One._BindDirection = "";
                throw new FlowLibraryException("NoValue",
                    Call.Name + " could not set " + VarRef + ": "
                    + _Flow.LastErrorText());
            }
        }
        ApplyAnimator(One, null);
        return true;
    }

    /**
     * @brief Unbind: end one character's Bind, either direction.
     * @param Call Object; VarRef when the declaration carries
     *        one, read and not needed: the character holds one
     *        binding and this ends it.
     * @return True, always: unbinding what is not bound is a
     *       no-op, an unknown character included, so cleanup in
     *       Flow never needs to know whether a Bind landed.
     *       The character keeps doing what it was doing; a
     *       Write-bound character simply becomes its own again.
     */
    bool CharacterUnbind(LibraryCall Call)
    {
        string ObjectName = ParamObjectString(Call, "Object", "");
        CharacterState One = FindCharacterForGiven(ObjectName);
        if (One != null)
        {
            One._BindVarRef = "";
            One._BindDirection = "";
            One._BindDirty = false;
            One._WriteSeen = "";
            One._WriteBoundSeen = false;
        }
        return true;
    }

    /**
     * @brief Advance every character one host frame.
     * @param Delta This frame's seconds, the Update delta.
     * @note Order inside the frame: Write-bound variables are
     *       polled first, so a mirrored state is what this frame
     *       animates; then each character's action, presses,
     *       jump and locomotion advance, Events firing before
     *       the pending Waits they end complete, as Place Moved
     *       does; the Animator is fed last, with the state the
     *       character ended the frame in.  Bind Read pushes are
     *       Update's, after this, so Flow reads the same state.
     */
    void AdvanceCharacters(double Delta)
    {
        PollWriteBindings();
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState One = FindCharacter(Name);
            if (One == null)
                continue;
            AdvanceAction(One, Delta);
            AdvancePress(One, One._PressLeft, Delta);
            AdvancePress(One, One._PressRight, Delta);
            AdvanceJump(One, Delta);
            AdvanceSeating(One, Delta);
            // Seating owns the movement while it runs: the
            // plain locomotion step would move the character
            // forward a second time each frame, past the
            // approach spot and into the seat.
            if (One._SeatPhase.Length == 0)
                AdvanceLocomotion(One, Delta);
            ApplyAnimator(One, null);
        }
    }

    /** @brief One Play action's clock; Finished at its end. */
    void AdvanceAction(CharacterState One, double Delta)
    {
        if (One._Action.Length == 0)
            return;
        One._ActionElapsed += Delta;
        if (One._ActionElapsed < One._ActionDuration)
            return;
        string Finished = One._Action;
        bool Mirrored = One._ActionMirrored;
        One._Action = "";
        One._ActionMirrored = false;
        One._ActionElapsed = 0.0;
        LibraryCall Pending = One._PendingPlay;
        One._PendingPlay = null;
        if (!Mirrored)
            FireCharacterEvent("Flow.Character.Finished",
                new FlowNamedValue("Object",
                    FlowValue.FromString(One._Name)),
                new FlowNamedValue("Action",
                    FlowValue.FromString(Finished)));
        CompleteCall(Pending);
        MarkCharacterChanged(One);
    }

    /**
     * @brief One hand's press clock: out, touch, back, linger.
     * @note The touch is the end of Out: Pressed fires there,
     *       PressCount counts it, and a public press becomes the
     *       press a Bind Read shares while a private one leaves
     *       the shared press exactly as it was.  The Wait, when
     *       there is one, completes after the linger, the whole
     *       press being what was waited on.  A zero Out touches
     *       on the first Advance, never inside the Press call,
     *       so Pressed is always heard after Press returns.
     */
    void AdvancePress(CharacterState One, PressSlot Slot, double Delta)
    {
        if (Slot._Phase == PressPhase.None)
            return;
        Slot._Elapsed += Delta;
        if (Slot._Phase == PressPhase.Out
                && Slot._Elapsed >= One._PressOut)
        {
            Slot._Phase = PressPhase.Back;
            Slot._Elapsed = 0.0;
            One._PressHand = Slot._Hand;
            One._PressTarget = Slot._Target;
            One._PressAt = Slot._Point;
            if (!Slot._Mirrored)
            {
                One._PressCount++;
                if (!Slot._Private)
                {
                    One._PublicPressHand = Slot._Hand;
                    One._PublicPressAt = Slot._Point;
                    One._PublicPressCount = One._PressCount;
                }
                FireCharacterEvent("Flow.Character.Pressed",
                    new FlowNamedValue("Object",
                        FlowValue.FromString(One._Name)),
                    new FlowNamedValue("Target",
                        FlowValue.FromString(Slot._Target)),
                    new FlowNamedValue("Hand",
                        FlowValue.FromString(Slot._Hand)));
            }
            MarkCharacterChanged(One);
            return;
        }
        if (Slot._Phase == PressPhase.Back
                && Slot._Elapsed >= One._PressBack)
        {
            Slot._Phase = PressPhase.Linger;
            Slot._Elapsed = 0.0;
            return;
        }
        if (Slot._Phase == PressPhase.Linger
                && Slot._Elapsed >= One._PressLinger)
        {
            Slot._Phase = PressPhase.None;
            Slot._Elapsed = 0.0;
            LibraryCall Pending = Slot._PendingCall;
            Slot._PendingCall = null;
            if (One._PressHand == Slot._Hand
                    && One._PressLeft._Phase == PressPhase.None
                    && One._PressRight._Phase == PressPhase.None)
                One._PressHand = "";
            CompleteCall(Pending);
            MarkCharacterChanged(One);
        }
    }

    /**
     * @brief One jump's ballistic clock; Landed at the ground.
     * @note The ground is the height the character jumped from.
     *       A Place move that carries a jumping character to a
     *       different height is the application's business: the
     *       jump still ends at its own ground, and an InPlace
     *       jump ends on time alone, the object never rising.
     */
    void AdvanceJump(CharacterState One, double Delta)
    {
        if (!One._InAir || Delta <= 0.0 || IsWriteBound(One))
            return;
        double Gravity = CharacterGravity > 0.0f
            ? CharacterGravity : 9.81;
        One._VerticalVelocity -= Gravity * Delta;
        Vector3 At = One._Object.transform.position;
        double NextY = (One._JumpInPlace ? One._GroundY
            + JumpHeightAt(One) : At.y)
            + One._VerticalVelocity * Delta;
        if (One._JumpInPlace)
            One._JumpRise = NextY - One._GroundY;
        if (NextY <= One._GroundY && One._VerticalVelocity < 0.0)
        {
            if (!One._JumpInPlace)
                One._Object.transform.position =
                    new Vector3(At.x, (float)One._GroundY, At.z);
            One._JumpRise = 0.0;
            One._InAir = false;
            One._VerticalVelocity = 0.0;
            LibraryCall Pending = One._PendingJump;
            One._PendingJump = null;
            FireCharacterEvent("Flow.Character.Landed",
                new FlowNamedValue("Object",
                    FlowValue.FromString(One._Name)));
            CompleteCall(Pending);
            MarkCharacterChanged(One);
            return;
        }
        if (!One._JumpInPlace)
            MoveCharacterBy(One,
                new Vector3(0.0f, (float)(NextY - At.y), 0.0f));
    }

    /** @brief An InPlace jump's current rise, for its clock alone. */
    static double JumpHeightAt(CharacterState One)
    {
        return One._JumpRise;
    }

    /**
     * @brief One character's locomotion this frame.
     * @note Move walks its direction relative to the facing the
     *       character has now, so a Place.SetRotation between
     *       frames turns the walk with it, and never turns the
     *       character itself.  MoveTo walks the straight line to
     *       its point and turns to face travel -- unless Flow
     *       turns the character itself with Place.SetRotation
     *       while it walks, which this host sees as a facing it
     *       did not set and takes as Flow's word: the walk goes
     *       on to the point and the facing stays Flow's, so
     *       MoveTo, then SetRotation, then SetStance Sit sits
     *       the character facing the way Flow turned it.  Arrival
     *       is the ground distance reaching Near, the exact
     *       point when Near is 0, and a CharacterController
     *       that holds the character off the point with no
     *       progress for two seconds ends the walk Arrived Ok
     *       false.  InPlace, and a Write-bound character, walk
     *       on the spot: gait, angle and speed are the state,
     *       the object does not translate.
     */
    void AdvanceLocomotion(CharacterState One, double Delta)
    {
        if (!One._Moving || Delta <= 0.0)
            return;
        Vector3 At = One._Object.transform.position;
        if (One._MoveTo)
        {
            double Distance = GroundDistance(At, One._TargetPosition);
            double Step = One._Speed * Delta;
            if (Distance <= Math.Max(One._Near, Step))
            {
                if (One._Near == 0.0 && !One._InPlace
                        && !IsWriteBound(One))
                    MoveCharacterBy(One, new Vector3(
                        One._TargetPosition.x - At.x, 0.0f,
                        One._TargetPosition.z - At.z));
                FinishMoveTo(One, true);
                return;
            }
            Vector3 Heading = new Vector3(
                One._TargetPosition.x - At.x, 0.0f,
                One._TargetPosition.z - At.z).normalized;
            if (One._TurnToTravel)
            {
                double Yaw = One._Object.transform.eulerAngles.y;
                if (One._HasLastYaw
                        && Math.Abs(NormalizeAngle(Yaw - One._LastYaw))
                            > 0.5)
                    One._TurnToTravel = false;
                else
                {
                    double Wanted = Math.Atan2(Heading.x, Heading.z)
                        * 180.0 / Math.PI;
                    double Turned = TurnToward(Yaw, Wanted,
                        360.0 * Delta);
                    One._Object.transform.rotation =
                        Quaternion.Euler(0.0f, (float)Turned, 0.0f);
                    One._LastYaw = Turned;
                    One._HasLastYaw = true;
                }
            }
            if (!One._InPlace && !IsWriteBound(One))
                MoveCharacterBy(One, Heading * (float)Step);
            double Now = GroundDistance(
                One._Object.transform.position, One._TargetPosition);
            if (One._LastMoveToDistance >= 0.0
                    && Now > One._LastMoveToDistance - 0.0001
                    && !One._InPlace && !IsWriteBound(One))
            {
                One._BlockedSeconds += Delta;
                if (One._BlockedSeconds >= 2.0)
                {
                    FinishMoveTo(One, false);
                    return;
                }
            }
            else
                One._BlockedSeconds = 0.0;
            One._LastMoveToDistance = Now;
            return;
        }
        if (One._InPlace || IsWriteBound(One))
            return;
        double Facing = One._Object.transform.eulerAngles.y;
        double Radians = (Facing + One._Angle) * Math.PI / 180.0;
        Vector3 Direction = new Vector3((float)Math.Sin(Radians),
            0.0f, (float)Math.Cos(Radians));
        MoveCharacterBy(One, Direction * (float)(One._Speed * Delta));
    }

    /** @brief End one MoveTo at its point or short of it. */
    void FinishMoveTo(CharacterState One, bool Ok)
    {
        One._Moving = false;
        One._MoveTo = false;
        One._Gait = "Idle";
        One._Speed = 0.0;
        One._Angle = 0.0;
        LibraryCall Pending = One._PendingMoveTo;
        One._PendingMoveTo = null;
        FireCharacterEvent("Flow.Character.Arrived",
            new FlowNamedValue("Object",
                FlowValue.FromString(One._Name)),
            new FlowNamedValue("Ok", FlowValue.FromBool(Ok)));
        CompleteCall(Pending);
        MarkCharacterChanged(One);
    }

    /**
     * @brief Move one character's object by a delta, honestly.
     * @note A present, enabled CharacterController moves it, so
     *       walls stop a walk the way they stop the application;
     *       without one the transform moves.  A controller the
     *       application disabled is left disabled and the
     *       transform moves, the application's choice standing.
     */
    static void MoveCharacterBy(CharacterState One, Vector3 Delta)
    {
        if (One._Controller != null && One._Controller.enabled)
            One._Controller.Move(Delta);
        else
            One._Object.transform.position =
                One._Object.transform.position + Delta;
    }

    /**
     * @brief Put one character on a seat point, facing a yaw.
     * @note A CharacterController is disabled for the placement
     *       and restored after, so a seat inside the chair's own
     *       collider does not push the sitter out of it; the
     *       facing is yaw alone, a seat never tips a character.
     */
    static void TeleportCharacter(CharacterState One, Vector3 Point,
        double Yaw)
    {
        bool WasEnabled = One._Controller != null
            && One._Controller.enabled;
        if (WasEnabled)
            One._Controller.enabled = false;
        One._Object.transform.position = Point;
        One._Object.transform.rotation =
            Quaternion.Euler(0.0f, (float)Yaw, 0.0f);
        if (WasEnabled)
            One._Controller.enabled = true;
    }

    /**
     * @brief The seat transform of one target object.
     * @return Its SitPoint child when it has one (Doug's
     *         reusable seat marker, the CaptainChair's), else
     *         its SeatPoint child, else its Seat child, else
     *         the object itself: a chair whose origin is not
     *         its seat carries the seat as a named child, and
     *         Flow names the chair either way.
     */
    static Transform SeatTransformOf(GameObject Target)
    {
        Transform[] Children =
            Target.GetComponentsInChildren<Transform>(true);
        Transform Seat = null;
        foreach (Transform Child in Children)
        {
            if (Child == Target.transform)
                continue;
            if (Child.gameObject.name == "SitPoint")
                return Child;
            if (Child.gameObject.name == "SeatPoint" && Seat == null)
                Seat = Child;
            if (Child.gameObject.name == "Seat" && Seat == null)
                Seat = Child;
        }
        return Seat != null ? Seat : Target.transform;
    }

    /** @brief Start one Play action, stopping the running one. */
    void StartAction(CharacterState One, string Action,
        LibraryCall Pending)
    {
        StartAction(One, Action, Pending, false);
    }

    /** @brief Start one action, mirrored from a bound State or not. */
    void StartAction(CharacterState One, string Action,
        LibraryCall Pending, bool Mirrored)
    {
        StopAction(One);
        One._Action = Action;
        One._ActionMirrored = Mirrored;
        One._ActionCount++;
        One._ActionElapsed = 0.0;
        One._ActionDuration = ActionDuration(Action);
        One._PendingPlay = Pending;
        ApplyAnimator(One, Action);
    }

    /** @brief Stop the running action, no Finished, Wait Ok. */
    static void StopAction(CharacterState One)
    {
        One._Action = "";
        One._ActionMirrored = false;
        One._ActionElapsed = 0.0;
        if (One._PendingPlay != null)
        {
            One._PendingPlay.Complete(true, "", "");
            One._PendingPlay = null;
        }
    }

    /** @brief How long one action runs on the host clock. */
    static double ActionDuration(string Action)
    {
        switch (Action)
        {
            case "Wave": return 1.2;
            case "Point": return 0.8;
            case "Nod": return 0.8;
            case "Fire": return 0.3;
            case "Reload": return 1.5;
            default: return 1.0;
        }
    }

    /** @brief Stop locomotion, no Arrived, a pending Wait Ok. */
    static void StopLocomotion(CharacterState One)
    {
        One._Moving = false;
        One._MoveTo = false;
        One._BlockedSeconds = 0.0;
        One._LastMoveToDistance = -1.0;
        if (One._PendingMoveTo != null)
        {
            One._PendingMoveTo.Complete(true, "", "");
            One._PendingMoveTo = null;
        }
    }

    /**
     * @brief Start one press, when the target is in reach.
     * @return True the press started; false out of reach, which
     *         is not pressed and not an error.  The point pressed
     *         is the given point, else the target bounds nearest
     *         the pressing hand.  A hand already reaching out is
     *         retargeted: its interrupted reach fires no Pressed
     *         and its Wait completes Ok.
     */
    bool StartPress(CharacterState One, string TargetName,
        Vector3? GivenPoint, string Hand, LibraryCall Pending)
    {
        GameObject Target = ObjectForKey(TargetName);
        if (Target == null)
            return false;
        string Chosen = Hand == "Auto"
            ? ChoosePressHand(One, Target) : Hand;
        Vector3 Point = GivenPoint.HasValue ? GivenPoint.Value
            : NearestBoundsPoint(Target, HandPosition(One, Chosen));
        double Reach = One._PressReach > 0.0
            ? One._PressReach : CharacterPressReach;
        if (Distance(HandPosition(One, Chosen), Point) > Reach)
            return false;
        PressSlot Slot = Chosen == "Left"
            ? One._PressLeft : One._PressRight;
        if (Slot._PendingCall != null)
        {
            Slot._PendingCall.Complete(true, "", "");
            Slot._PendingCall = null;
        }
        Slot._Target = TargetName;
        Slot._Point = Point;
        Slot._Phase = PressPhase.Out;
        Slot._Elapsed = 0.0;
        Slot._Private = One._PrivateTargets.Contains(TargetName);
        Slot._Mirrored = false;
        Slot._PendingCall = Pending;
        One._PressHand = Chosen;
        One._PressTarget = TargetName;
        One._PressAt = Point;
        ApplyAnimator(One, "Press" + Chosen);
        ApplyAnimator(One, "Press");
        MarkCharacterChanged(One);
        return true;
    }

    /**
     * @brief Which hand an automatic press uses.
     * @note The nearer hand to the target, a tie to the main
     *       hand, and never the holding hand while an item is
     *       held -- a named hand in Press is the only way the
     *       holding hand presses.
     */
    string ChoosePressHand(CharacterState One, GameObject Target)
    {
        string Main = MainHand(One);
        if (One._Item != "None")
            return Main == "Left" ? "Right" : "Left";
        Vector3 At = Target.transform.position;
        double Left = Distance(HandPosition(One, "Left"), At);
        double Right = Distance(HandPosition(One, "Right"), At);
        if (Math.Abs(Left - Right) < 0.0001)
            return Main;
        return Left < Right ? "Left" : "Right";
    }

    /** @brief The main hand: Left only when handedness says Left. */
    static string MainHand(CharacterState One)
    {
        return One._Handedness == "Left" ? "Left" : "Right";
    }

    /**
     * @brief Where one hand roughly is, for reach and choice.
     * @note The Animator's humanoid hand bone when it has one;
     *       else a point beside the character at hand height,
     *       turned with its facing.  Reach is judged from here,
     *       which is the honest approximation a host with no
     *       tracked hands can make.
     */
    static Vector3 HandPosition(CharacterState One, string Hand)
    {
        if (One._Animator != null && One._Animator.isHuman)
        {
            Transform Bone = One._Animator.GetBoneTransform(
                Hand == "Left" ? HumanBodyBones.LeftHand
                    : HumanBodyBones.RightHand);
            if (Bone != null)
                return Bone.position;
        }
        double Yaw = One._Object.transform.eulerAngles.y
            * Math.PI / 180.0;
        double Side = Hand == "Left" ? -0.25 : 0.25;
        Vector3 At = One._Object.transform.position;
        return new Vector3(
            At.x + (float)(Math.Cos(Yaw) * Side),
            At.y + 1.2f,
            At.z - (float)(Math.Sin(Yaw) * Side));
    }

    /** @brief The point of one object's bounds nearest a point. */
    static Vector3 NearestBoundsPoint(GameObject Target, Vector3 From)
    {
        Bounds Whole = ObjectBounds(Target);
        Vector3 Low = Whole.min;
        Vector3 High = Whole.max;
        return new Vector3(
            Math.Max(Low.x, Math.Min(High.x, From.x)),
            Math.Max(Low.y, Math.Min(High.y, From.y)),
            Math.Max(Low.z, Math.Min(High.z, From.z)));
    }

    /**
     * @brief An Interaction click landed; the auto-press follows.
     * @note Called after Clicked fires, so the click is never
     *       delayed by the press.  The clicked point is the
     *       mouse pick's point when the click came from the
     *       mouse; an injected click presses the target bounds
     *       nearest the hand, as Press does.
     */
    void AutoPressClicked(string ObjectName)
    {
        if (_AutoPressCharacter.Length == 0
                || _AutoPressCharacter == ObjectName)
            return;
        CharacterState One = FindCharacter(_AutoPressCharacter);
        if (One == null || !One._AutoPress || IsWriteBound(One))
            return;
        StartPress(One, ObjectName,
            _HasMouseClickPoint ? _MouseClickPoint : (Vector3?)null,
            "Auto", null);
        ApplyAnimator(One, null);
        PushCharacterBinding(One, false);
    }

    /** @brief Add one pack to one character, override and all. */
    void AddPackTo(CharacterState One, string Pack,
        LoadedResource Record)
    {
        if (!One._Packs.Contains(Pack))
            One._Packs.Add(Pack);
        ApplyPackController(One, Pack, Record);
        One._WriteSeen = "";
    }

    /**
     * @brief Put a pack's override controller on, when it has one.
     * @note The character's own controller is remembered the
     *       first time a pack replaces it, so removal restores
     *       exactly what was there.  A pack with no override
     *       asset changes no controller: its names are known,
     *       its animations are the application's.
     */
    void ApplyPackController(CharacterState One, string Pack,
        LoadedResource Record)
    {
        AnimatorOverrideController Override =
            Record != null ? Record._Asset as AnimatorOverrideController
                : null;
        if (Override == null || One._Animator == null)
            return;
        if (!One._HasOriginalController)
        {
            One._OriginalController =
                One._Animator.runtimeAnimatorController;
            One._HasOriginalController = true;
        }
        One._Animator.runtimeAnimatorController = Override;
        One._AnimatorParams = null;
        ApplyAnimator(One, null);
    }

    /**
     * @brief Take one pack off one character, with the fallbacks.
     * @note A pack gait still walking falls to Walk, a pack
     *       stance to Stand, a pack item to None, a pack action
     *       stops; an override controller comes off in favour of
     *       the last remaining pack's, or the character's own.
     *       A name another pack still supplies -- the same
     *       Pack.Name from a global pack -- does not fall back.
     */
    void RemovePackFrom(CharacterState One, string Pack)
    {
        bool WasOwn = One._Packs.Remove(Pack);
        bool WasGlobal = _GlobalPacks.Contains(Pack);
        if (!WasOwn && !WasGlobal)
            return;
        if (!IsPackNameExcept(One, One._Gait, Pack)
                && NameFromPack(One._Gait, Pack))
        {
            One._Gait = One._Moving ? "Walk" : "Idle";
            One._Speed = One._Moving
                ? ComputeSpeed(One, "Walk", 0.0) : 0.0;
        }
        if (!IsPackNameExcept(One, One._Stance, Pack)
                && NameFromPack(One._Stance, Pack))
            One._Stance = "Stand";
        if (!IsPackNameExcept(One, One._Item, Pack)
                && NameFromPack(One._Item, Pack))
            One._Item = "None";
        if (One._Action.Length > 0
                && !IsPackNameExcept(One, One._Action, Pack)
                && NameFromPack(One._Action, Pack))
            StopAction(One);
        RestorePackController(One, Pack);
        One._WriteSeen = "";
        MarkCharacterChanged(One);
    }

    /** @brief Put back the controller under a removed pack. */
    void RestorePackController(CharacterState One, string Removed)
    {
        if (One._Animator == null || !One._HasOriginalController)
            return;
        AnimatorOverrideController Standing = null;
        foreach (string Pack in AllPacksOf(One))
        {
            if (Pack == Removed)
                continue;
            LoadedResource Record;
            if (_Loaded.TryGetValue(Pack, out Record)
                    && Record._Asset is AnimatorOverrideController)
                Standing = (AnimatorOverrideController)Record._Asset;
        }
        One._Animator.runtimeAnimatorController = Standing != null
            ? (RuntimeAnimatorController)Standing
            : One._OriginalController;
        if (Standing == null)
            One._HasOriginalController = false;
        One._AnimatorParams = null;
    }

    /** @brief Every pack on one character, global packs included. */
    List<string> AllPacksOf(CharacterState One)
    {
        List<string> All = new List<string>(_GlobalPacks);
        foreach (string Pack in One._Packs)
            if (!All.Contains(Pack))
                All.Add(Pack);
        return All;
    }

    /** @brief Whether a name is a Pack.Name some added pack supplies. */
    bool IsPackName(CharacterState One, string Name)
    {
        foreach (string Pack in AllPacksOf(One))
            if (NameFromPack(Name, Pack))
                return true;
        return false;
    }

    /** @brief Whether a pack other than one supplies a name. */
    bool IsPackNameExcept(CharacterState One, string Name,
        string Except)
    {
        foreach (string Pack in AllPacksOf(One))
            if (Pack != Except && NameFromPack(Name, Pack))
                return true;
        return false;
    }

    /** @brief Whether a name is spelled Pack.Something for a pack. */
    static bool NameFromPack(string Name, string Pack)
    {
        return Name != null && Pack != null && Pack.Length > 0
            && Name.Length > Pack.Length + 1
            && Name.StartsWith(Pack + ".", StringComparison.Ordinal);
    }

    /**
     * @brief Whether one name is known for its kind on a character.
     * @note The draft's names, plus Idle for a gait, plus any
     *       Pack.Name an added pack supplies.  An application
     *       need not have every defined name animated; knowing
     *       the name is the host's half, the animation is its
     *       Animator's.
     */
    bool IsKnownName(CharacterState One, string Kind, string Name)
    {
        if (string.IsNullOrEmpty(Name))
            return false;
        switch (Kind)
        {
            case "Gait":
                if (Name == "Idle" || Name == "Walk"
                        || Name == "Run" || Name == "Sprint")
                    return true;
                break;
            case "Stance":
                if (Name == "Stand" || Name == "Crouch"
                        || Name == "Prone" || Name == "Sit"
                        || Name == "Swim")
                    return true;
                break;
            case "Item":
                if (Name == "None" || Name == "Pistol"
                        || Name == "Rifle")
                    return true;
                break;
            case "Action":
                if (Name == "Wave" || Name == "Point"
                        || Name == "Nod" || Name == "Fire"
                        || Name == "Reload")
                    return true;
                break;
        }
        return IsPackName(One, Name);
    }

    /** @brief Refuse an unknown gait, stance, item or action. */
    void RequireKnownName(CharacterState One, string Kind,
        string Name, string CallableName)
    {
        if (!IsKnownName(One, Kind, Name))
            throw new FlowLibraryException("NoValue",
                CallableName + " " + Kind + " \"" + Name
                + "\" is not a " + Kind.ToLowerInvariant()
                + " this character knows.");
    }

    /** @brief Refuse a negative or non-finite number Param. */
    static void RequireNonNegative(string CallableName, string Param,
        double Value)
    {
        if (Value < 0.0 || double.IsNaN(Value)
                || double.IsInfinity(Value))
            throw new FlowLibraryException("OutOfRange",
                CallableName + " " + Param
                + " must not be negative; " + Value + " was given.");
    }

    /** @brief Refuse a non-finite number Param. */
    static void RequireFinite(string CallableName, string Param,
        double Value)
    {
        if (double.IsNaN(Value) || double.IsInfinity(Value))
            throw new FlowLibraryException("OutOfRange",
                CallableName + " " + Param + " must be a finite"
                + " number; " + Value + " was given.");
    }

    /**
     * @brief The speed a gait runs at on this character.
     * @note A Speed Flow gave is used as given.  Speed 0 is this
     *       host's own speed for the gait, slowed by stance --
     *       Crouch half, Prone three tenths, Swim seven tenths
     *       -- and a pack gait walks at the Walk speed.
     */
    double ComputeSpeed(CharacterState One, string Gait,
        double Requested)
    {
        if (Requested > 0.0)
            return Requested;
        double Base = Gait == "Run" ? CharacterRunSpeed
            : Gait == "Sprint" ? CharacterSprintSpeed
            : CharacterWalkSpeed;
        if (One._Stance == "Crouch")
            Base *= 0.5;
        else if (One._Stance == "Prone")
            Base *= 0.3;
        else if (One._Stance == "Swim")
            Base *= 0.7;
        return Base;
    }

    /**
     * @brief One compass direction's angle from facing.
     * @note Degrees clockwise from above, Forward 0, Right 90,
     *       Back 180, Left -90, the diagonals between.  Backward
     *       spellings are accepted beside Back, so a declaration
     *       choice does not strand a Flow file.
     */
    static bool TryDirectionAngle(string Direction, out double Angle)
    {
        switch (Direction)
        {
            case "Forward": Angle = 0.0; return true;
            case "ForwardRight": Angle = 45.0; return true;
            case "Right": Angle = 90.0; return true;
            case "BackRight":
            case "BackwardRight": Angle = 135.0; return true;
            case "Back":
            case "Backward": Angle = 180.0; return true;
            case "BackLeft":
            case "BackwardLeft": Angle = -135.0; return true;
            case "Left": Angle = -90.0; return true;
            case "ForwardLeft": Angle = -45.0; return true;
            default: Angle = 0.0; return false;
        }
    }

    /** @brief An angle folded to -180..180 degrees. */
    static double NormalizeAngle(double Angle)
    {
        double Folded = Angle % 360.0;
        if (Folded > 180.0)
            Folded -= 360.0;
        if (Folded <= -180.0)
            Folded += 360.0;
        return Folded;
    }

    /** @brief A yaw turned toward another, at most a step. */
    static double TurnToward(double From, double To, double Step)
    {
        double Difference = NormalizeAngle(To - From);
        if (Math.Abs(Difference) <= Step)
            return To;
        return From + (Difference > 0.0 ? Step : -Step);
    }

    /** @brief Ground-plane distance between two points. */
    static double GroundDistance(Vector3 A, Vector3 B)
    {
        double X = A.x - B.x;
        double Z = A.z - B.z;
        return Math.Sqrt(X * X + Z * Z);
    }

    /** @brief Straight distance between two points. */
    static double Distance(Vector3 A, Vector3 B)
    {
        double X = A.x - B.x;
        double Y = A.y - B.y;
        double Z = A.z - B.z;
        return Math.Sqrt(X * X + Y * Y + Z * Z);
    }

    /** @brief Whether a character is driven by its bound variable. */
    static bool IsWriteBound(CharacterState One)
    {
        return One._BindDirection == "Write"
            || One._BindDirection == "Both";
    }

    /** @brief After a Character call: animate and share the state. */
    void AfterCharacterCall(CharacterState One)
    {
        ApplyAnimator(One, null);
        MarkCharacterChanged(One);
        PushCharacterBinding(One, false);
    }

    /** @brief Note a state change a Bind Read is owed. */
    static void MarkCharacterChanged(CharacterState One)
    {
        if (One._BindDirection == "Read"
                || One._BindDirection == "Both")
            One._BindDirty = true;
    }

    /** @brief Push every character Bind Read that changed. */
    void PushCharacterBindings()
    {
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState One = FindCharacter(Name);
            if (One != null && One._BindDirty)
                PushCharacterBinding(One, false);
        }
    }

    /**
     * @brief Set one character's bound variable to its State now.
     * @return True the variable holds the state, or there is no
     *         Read binding to push.  A push the DLL refuses --
     *         the variable is gone -- drops the binding with a
     *         Console line, the Place Bind Read reading.
     */
    bool PushCharacterBinding(CharacterState One, bool Force)
    {
        if (_Flow == null || One._BindVarRef.Length == 0
                || (One._BindDirection != "Read"
                    && One._BindDirection != "Both"))
            return true;
        if (!Force && !One._BindDirty)
            return true;
        if (!_Flow.SetVariable(One._BindVarRef,
                CharacterStateValue(One)))
        {
            Debug.LogError("[RiverFlow] Character Bind Read push of "
                + One._BindVarRef + " for \"" + One._Name
                + "\" was refused and the binding dropped: "
                + _Flow.LastErrorText());
            One._BindVarRef = "";
            One._BindDirection = "";
            One._BindDirty = false;
            return false;
        }
        One._BindDirty = false;
        if (One._BindDirection == "Both")
        {
            One._WriteSeen = WriteStateKey(CharacterStateValue(One));
            One._WriteBoundSeen = true;
            One._WriteActionCount = One._ActionCount;
            One._WritePressCount = One._PublicPressCount;
        }
        return true;
    }

    /**
     * @brief One character's State Record, in declared order.
     * @note Gait, Angle, Speed, Stance, Item, InAir, Action,
     *       ActionCount, Handedness, PressHand, PressAt,
     *       PressCount.  The press three are the public press:
     *       a private press never reaches a bound variable.
     *       Angle is the direction angle from facing, -180..180;
     *       Speed is the effective speed, 0 at Idle.
     */
    static FlowValue CharacterStateValue(CharacterState One)
    {
        return FlowValue.FromRecord("Flow.Character.State",
            FlowValue.FromString(One._Gait),
            FlowValue.FromFloat32((float)One._Angle),
            FlowValue.FromFloat32((float)One._Speed),
            FlowValue.FromString(One._Stance),
            FlowValue.FromString(One._Item),
            FlowValue.FromBool(One._InAir),
            FlowValue.FromString(One._Action),
            FlowValue.FromUInt32(One._ActionCount),
            FlowValue.FromString(One._Handedness),
            FlowValue.FromString(One._PublicPressHand),
            FlowValue.FromVector3D32(One._PublicPressAt.x,
                One._PublicPressAt.y, One._PublicPressAt.z),
            FlowValue.FromUInt32(One._PublicPressCount));
    }

    /** @brief Whether a value is a Flow.Character.State Record. */
    static bool IsCharacterStateValue(FlowValue Value)
    {
        return Value.Presence == FlowPresence.Value
            && Value.Type == FlowType.Record
            && (Value.TypeName == "Flow.Character.State"
                || Value.TypeName == "Character.State"
                || string.IsNullOrEmpty(Value.TypeName));
    }

    /**
     * @brief Poll every Write-bound variable for a new State.
     * @note The variable is read each Update and applied only
     *       when its contents changed since the last reading, so
     *       an unchanged variable does not restart an action or
     *       a press every frame.  A variable that is gone, or
     *       stops being a State, drops the binding with a
     *       Console line rather than refusing every frame.
     */
    void PollWriteBindings()
    {
        if (_Flow == null)
            return;
        foreach (string Name in new List<string>(_CharacterOrder))
        {
            CharacterState One = FindCharacter(Name);
            if (One == null || !IsWriteBound(One)
                    || One._BindVarRef.Length == 0)
                continue;
            FlowValue Variable = _Flow.GetVariable(One._BindVarRef);
            if (!IsCharacterStateValue(Variable))
            {
                Debug.LogError("[RiverFlow] Character Bind Write of "
                    + One._BindVarRef + " for \"" + One._Name
                    + "\" no longer reads as a Flow.Character.State"
                    + " and the binding is dropped.");
                One._BindVarRef = "";
                One._BindDirection = "";
                continue;
            }
            string Seen = WriteStateKey(Variable);
            if (One._WriteBoundSeen && Seen == One._WriteSeen)
                continue;
            One._WriteSeen = Seen;
            ApplyWriteState(One, Variable, !One._WriteBoundSeen);
            One._WriteBoundSeen = true;
        }
    }

    /** @brief A Write State's contents as one comparable string. */
    static string WriteStateKey(FlowValue Variable)
    {
        System.Text.StringBuilder Key =
            new System.Text.StringBuilder();
        if (Variable.Items != null)
            foreach (FlowValue Member in Variable.Items)
            {
                Key.Append(Member.Type).Append(':')
                    .Append(Member.Text ?? "").Append(':')
                    .Append(Member.Signed).Append(':')
                    .Append(Member.Unsigned).Append(':')
                    .Append(Member.Real.ToString("R",
                        System.Globalization.CultureInfo
                            .InvariantCulture)).Append(';');
                if (Member.Items != null)
                    foreach (FlowValue Part in Member.Items)
                        Key.Append(Part.Real.ToString("R",
                            System.Globalization.CultureInfo
                                .InvariantCulture)).Append(',');
            }
        return Key.ToString();
    }

    /**
     * @brief Make one character do what a bound State says.
     * @param Initial True at Bind: the Action and press counts
     *        are remembered, not acted on, so a late joiner
     *        does not repeat what it missed.
     * @note In place, always: gait, angle and speed animate, the
     *       object does not translate, and position arrives
     *       through Place.Bind.  A name this host does not know
     *       falls back -- gait Walk, stance Stand, item None,
     *       no action -- with no Error, and a pack added later
     *       is judged afresh on the next change.  An ActionCount
     *       change plays the Action; a PressCount change presses
     *       at PressAt with PressHand, reach not judged, the
     *       press having already happened where it was made.
     *       No Events fire for a mirrored state: Jumped, Landed,
     *       Finished and Pressed belong to the character that
     *       did the thing, not to its copy.
     */
    void ApplyWriteState(CharacterState One, FlowValue Variable,
        bool Initial)
    {
        string Gait = RecordString(Variable, 0, "Idle");
        double Angle = RecordFloat(Variable, 1, 0.0);
        double Speed = RecordFloat(Variable, 2, 0.0);
        string Stance = RecordString(Variable, 3, "Stand");
        string Item = RecordString(Variable, 4, "None");
        bool InAir = RecordBool(Variable, 5, false);
        string Action = RecordString(Variable, 6, "");
        uint ActionCount = RecordUInt(Variable, 7, 0);
        string Handedness = RecordString(Variable, 8, "Right");
        string PressHand = RecordString(Variable, 9, "");
        Vector3 PressAt = RecordVector(Variable, 10,
            One._Object.transform.position);
        uint PressCount = RecordUInt(Variable, 11, 0);

        StopLocomotion(One);
        One._Gait = IsKnownName(One, "Gait", Gait) ? Gait : "Walk";
        One._Angle = NormalizeAngle(Angle);
        One._Direction = "Forward";
        One._RequestedSpeed = Speed > 0.0 ? Speed : 0.0;
        One._Moving = One._Gait != "Idle";
        One._MoveTo = false;
        One._InPlace = true;
        One._Stance = IsKnownName(One, "Stance", Stance)
            ? Stance : "Stand";
        if (One._Stance == "Sit")
        {
            One._Moving = false;
            One._Gait = "Idle";
        }
        One._Speed = One._Moving
            ? ComputeSpeed(One, One._Gait, One._RequestedSpeed)
            : 0.0;
        One._Item = IsKnownName(One, "Item", Item) ? Item : "None";
        One._Handedness = Handedness == "Left" || Handedness == "Both"
            ? Handedness : "Right";
        if (InAir != One._InAir)
        {
            One._InAir = InAir;
            One._JumpInPlace = true;
            One._GroundY = One._Object.transform.position.y;
            One._JumpRise = InAir ? CharacterJumpHeight : 0.0;
            One._VerticalVelocity = 0.0;
        }
        if (Initial)
        {
            One._WriteActionCount = ActionCount;
            One._WritePressCount = PressCount;
            One._ActionCount = ActionCount;
            One._PressCount = PressCount;
            One._PublicPressCount = PressCount;
            One._PublicPressHand = PressHand;
            One._PublicPressAt = PressAt;
        }
        else
        {
            if (ActionCount != One._WriteActionCount)
            {
                One._WriteActionCount = ActionCount;
                if (Action.Length > 0
                        && IsKnownName(One, "Action", Action))
                {
                    StartAction(One, Action, null, true);
                    One._ActionCount = ActionCount;
                }
                else
                {
                    StopAction(One);
                    One._ActionCount = ActionCount;
                }
            }
            if (PressCount != One._WritePressCount)
            {
                One._WritePressCount = PressCount;
                string Hand = PressHand == "Left" ? "Left" : "Right";
                PressSlot Slot = Hand == "Left"
                    ? One._PressLeft : One._PressRight;
                Slot._Target = "";
                Slot._Point = PressAt;
                Slot._Phase = PressPhase.Out;
                Slot._Elapsed = 0.0;
                Slot._Private = false;
                Slot._Mirrored = true;
                One._PressHand = Hand;
                One._PressAt = PressAt;
                ApplyAnimator(One, "Press" + Hand);
            }
        }
        ApplyAnimator(One, null);
    }

    /** @brief One State member as a String, by declared order. */
    static string RecordString(FlowValue Record, int Index,
        string Default)
    {
        if (Record.Items == null || Index >= Record.Items.Length)
            return Default;
        FlowValue Member = Record.Items[Index];
        return Member.Type == FlowType.String
            ? Member.Text ?? "" : Default;
    }

    /** @brief One State member as a number, by declared order. */
    static double RecordFloat(FlowValue Record, int Index,
        double Default)
    {
        if (Record.Items == null || Index >= Record.Items.Length)
            return Default;
        FlowValue Member = Record.Items[Index];
        if (Member.Type == FlowType.Float32)
            return Member.Float32Value;
        if (Member.Type == FlowType.Float64)
            return Member.Float64Value;
        return Default;
    }

    /** @brief One State member as a Bool, by declared order. */
    static bool RecordBool(FlowValue Record, int Index, bool Default)
    {
        if (Record.Items == null || Index >= Record.Items.Length)
            return Default;
        FlowValue Member = Record.Items[Index];
        return Member.Type == FlowType.Bool
            ? Member.BoolValue : Default;
    }

    /** @brief One State member as a UInt32, by declared order. */
    static uint RecordUInt(FlowValue Record, int Index, uint Default)
    {
        if (Record.Items == null || Index >= Record.Items.Length)
            return Default;
        FlowValue Member = Record.Items[Index];
        return Member.Type == FlowType.UInt32
            ? Member.UInt32Value : Default;
    }

    /** @brief One State member as a Vector3, by declared order. */
    static Vector3 RecordVector(FlowValue Record, int Index,
        Vector3 Default)
    {
        if (Record.Items == null || Index >= Record.Items.Length)
            return Default;
        FlowValue Member = Record.Items[Index];
        if (Member.Items == null)
            return Default;
        double[] Parts = Member.Components();
        if (Parts.Length != 3)
            return Default;
        return new Vector3((float)Parts[0], (float)Parts[1],
            (float)Parts[2]);
    }

    /**
     * @brief Feed one character's state to its Animator.
     * @param Trigger A trigger to set -- Jump, Press, PressLeft,
     *        PressRight, or a Play action's name -- or null for
     *        the standing parameters alone.  A Play action also
     *        tries Play followed by its name, and with no trigger
     *        parameter at all, a state of the action's name is
     *        cross-faded to when the controller has one.
     * @note Only parameters the Animator declares are set, so a
     *       controller with none of them is left exactly as the
     *       application made it and no warning is logged for a
     *       parameter that was never promised.  The contract:
     *       Speed, the effective speed in metres per second
     *       (the Starter Assets blend tree's thresholds are in
     *       metres per second, so a normalized value there
     *       leaves the body in Idle and it slides);
     *       SpeedNormalized, that speed over the Sprint speed,
     *       0..1; MotionSpeed, that speed over the Walk speed,
     *       0..1, so a walking character's legs play at full
     *       rate; Angle, the direction angle from facing in
     *       degrees; Moving, InAir, Grounded and FreeFall
     *       (in air and falling) bools; Seated
     *       for Sit, and Crouching, Prone and Swimming for their
     *       stances; HoldingPistol and HoldingRifle; and the
     *       Stance, Item, Gait and Handedness integers -- Stand,
     *       Crouch, Prone, Sit, Swim as 0..4; None, Pistol,
     *       Rifle as 0..2; Idle, Walk, Run, Sprint as 0..3;
     *       Right, Left, Both as 0..2; a pack name as 10.  Root
     *       motion is the application's setting and is not
     *       touched: this host moves the object, so a character
     *       whose Animator also moves it wants root motion off,
     *       as LocalAvatar already has it.
     */
    void ApplyAnimator(CharacterState One, string Trigger)
    {
        if (!EnsureAnimator(One))
            return;
        Animator Animator = One._Animator;
        RefreshAnimatorParams(One);
        double Sprint = CharacterSprintSpeed > 0.0f
            ? CharacterSprintSpeed : 6.0;
        double Walk = CharacterWalkSpeed > 0.0f
            ? CharacterWalkSpeed : 1.4;
        // Direction: Angle is clockwise from facing, so its
        // cosine is the forward share.  A forward-only
        // Idle/Walk/Run controller (the Starter Assets one)
        // plays backpedal by running the gait in reverse --
        // negative MotionSpeed -- with Speed picking the
        // clip by the forward component's size; pure strafe
        // keeps some clip speed so the legs move, and a
        // controller with a real 2D blend reads Angle and
        // the signed MotionSpeed instead.  MoveTo turns to
        // travel, so its Angle is 0 and this is plain
        // forward, unchanged.
        double ForwardShare = Math.Cos(
            One._Angle * Math.PI / 180.0);
        double ClipSpeed = One._Speed
            * (0.35 + 0.65 * Math.Abs(ForwardShare));
        SetAnimatorFloat(One, "Speed", (float)ClipSpeed);
        SetAnimatorFloat(One, "SpeedNormalized",
            (float)Math.Max(0.0, Math.Min(1.0, ClipSpeed / Sprint)));
        double Playback = Math.Max(0.0,
            Math.Min(1.0, One._Speed / Walk));
        if (ForwardShare < -0.2)
            Playback = -Playback;
        else if (Math.Abs(ForwardShare) <= 0.2 && One._Moving)
            Playback *= 0.6;
        SetAnimatorFloat(One, "MotionSpeed", (float)Playback);
        SetAnimatorFloat(One, "Angle", (float)One._Angle);
        SetAnimatorBool(One, "Moving", One._Moving);
        SetAnimatorBool(One, "InAir", One._InAir);
        SetAnimatorBool(One, "Grounded", !One._InAir);
        SetAnimatorBool(One, "FreeFall",
            One._InAir && One._VerticalVelocity < 0.0);
        // Jump is a Bool in the Starter Assets controller,
        // not a trigger: held while rising, it takes the
        // JumpStart transition; FreeFall and Grounded carry
        // InAir and JumpLand from there.
        SetAnimatorBool(One, "Jump",
            One._InAir && One._VerticalVelocity > 0.0);
        SetAnimatorBool(One, "Seated", One._Stance == "Sit");
        SetAnimatorBool(One, "Crouching", One._Stance == "Crouch");
        SetAnimatorBool(One, "Prone", One._Stance == "Prone");
        SetAnimatorBool(One, "Swimming", One._Stance == "Swim");
        SetAnimatorBool(One, "HoldingPistol", One._Item == "Pistol");
        SetAnimatorBool(One, "HoldingRifle", One._Item == "Rifle");
        SetAnimatorInt(One, "Stance", StanceIndex(One._Stance));
        SetAnimatorInt(One, "Item", ItemIndex(One._Item));
        SetAnimatorInt(One, "Gait", GaitIndex(One._Gait));
        SetAnimatorInt(One, "Handedness",
            One._Handedness == "Left" ? 1
                : One._Handedness == "Both" ? 2 : 0);
        if (Trigger == null || Trigger.Length == 0)
            return;
        if (SetAnimatorTrigger(One, Trigger))
            return;
        if (SetAnimatorTrigger(One, "Play" + Trigger))
            return;
        if (Animator.HasState(0, Animator.StringToHash(Trigger)))
            Animator.CrossFade(Trigger, 0.15f);
        else if (Trigger == "Jump" && Animator.HasState(0,
                Animator.StringToHash("JumpStart")))
            Animator.CrossFade("JumpStart", 0.1f);
    }

    /** @brief Cache an Animator's parameter names and types. */
    static void RefreshAnimatorParams(CharacterState One)
    {
        RuntimeAnimatorController Controller =
            One._Animator.runtimeAnimatorController;
        if (One._AnimatorParams != null
                && One._AnimatorParamsFor == Controller)
            return;
        One._AnimatorParams =
            new Dictionary<string, AnimatorControllerParameterType>();
        One._AnimatorParamsFor = Controller;
        if (Controller == null)
            return;
        foreach (AnimatorControllerParameter Param
                in One._Animator.parameters)
            One._AnimatorParams[Param.name] = Param.type;
    }

    /** @brief Whether an Animator declares one parameter. */
    static bool HasAnimatorParam(CharacterState One, string Name,
        AnimatorControllerParameterType Type)
    {
        AnimatorControllerParameterType Found;
        return One._AnimatorParams != null
            && One._AnimatorParams.TryGetValue(Name, out Found)
            && Found == Type;
    }

    /** @brief Set a Float parameter the Animator declares. */
    static void SetAnimatorFloat(CharacterState One, string Name,
        float Value)
    {
        if (HasAnimatorParam(One, Name,
                AnimatorControllerParameterType.Float))
            One._Animator.SetFloat(Name, Value);
    }

    /** @brief Set a Bool parameter the Animator declares. */
    static void SetAnimatorBool(CharacterState One, string Name,
        bool Value)
    {
        if (HasAnimatorParam(One, Name,
                AnimatorControllerParameterType.Bool))
            One._Animator.SetBool(Name, Value);
    }

    /** @brief Set an Int parameter the Animator declares. */
    static void SetAnimatorInt(CharacterState One, string Name,
        int Value)
    {
        if (HasAnimatorParam(One, Name,
                AnimatorControllerParameterType.Int))
            One._Animator.SetInteger(Name, Value);
    }

    /**
     * @brief Set a Trigger parameter the Animator declares.
     * @return True the trigger was declared and set.
     */
    static bool SetAnimatorTrigger(CharacterState One, string Name)
    {
        if (!HasAnimatorParam(One, Name,
                AnimatorControllerParameterType.Trigger))
            return false;
        One._Animator.SetTrigger(Name);
        return true;
    }

    /** @brief A stance's Animator integer; a pack stance is 10. */
    static int StanceIndex(string Stance)
    {
        switch (Stance)
        {
            case "Stand": return 0;
            case "Crouch": return 1;
            case "Prone": return 2;
            case "Sit": return 3;
            case "Swim": return 4;
            default: return 10;
        }
    }

    /** @brief An item's Animator integer; a pack item is 10. */
    static int ItemIndex(string Item)
    {
        switch (Item)
        {
            case "None": return 0;
            case "Pistol": return 1;
            case "Rifle": return 2;
            default: return 10;
        }
    }

    /** @brief A gait's Animator integer; a pack gait is 10. */
    static int GaitIndex(string Gait)
    {
        switch (Gait)
        {
            case "Idle": return 0;
            case "Walk": return 1;
            case "Run": return 2;
            case "Sprint": return 3;
            default: return 10;
        }
    }

    /**
     * @brief The character one Call names, or its refusal.
     * @return The living character, named by its registered name
     *         or reached by path or ObjectRef to its object, as
     *         every Object Param resolves.  Throws
     *         FlowLibraryException Ambiguous for a path matching
     *         more than one object, NoValue when nothing stands
     *         there, and NoValue in different words when an object
     *         stands there but is not a character: Flow hears the
     *         draft's errors as the Kinds they are, and the words
     *         say which half is missing.  A character is still
     *         made by RegisterCharacter alone -- Find can name
     *         the object, it cannot make it a character.
     */
    CharacterState ResolveCharacter(string ObjectName,
        string CallableName)
    {
        CharacterState One = FindCharacter(ObjectName);
        if (One != null)
            return One;
        GameObject Object = ResolveObject(ObjectName, CallableName);
        One = CharacterForObject(Object);
        if (One != null)
            return One;
        throw new FlowLibraryException("NoValue",
            CallableName + " Object \"" + ObjectName
            + "\" is not a character: RegisterCharacter names "
            + "a character.");
    }

    /** @brief The character standing on one object, or null. */
    CharacterState CharacterForObject(GameObject Object)
    {
        foreach (string Name in _CharacterOrder)
        {
            CharacterState One = FindCharacter(Name);
            if (One != null && One._Object == Object)
                return One;
        }
        return null;
    }

    /**
     * @brief The character one spelling stands for, refusing nothing.
     * @return The character by registered name, path or ObjectRef,
     *         or null: cleanup paths (Unbind) use this, so an
     *         unknown or ambiguous spelling is a no-op there.
     */
    CharacterState FindCharacterForGiven(string Given)
    {
        CharacterState One = FindCharacter(Given);
        if (One != null)
            return One;
        GameObject Found;
        int MatchCount;
        return TryResolveObject(Given, out Found, out MatchCount)
            ? CharacterForObject(Found) : null;
    }

    /**
     * @brief The character one name is registered to, or null.
     * @note A character whose object Unity has destroyed
     *       unregisters itself here, its Waits completing Ok and
     *       no Events firing, the destroyed-object reading
     *       FindObject already gives every other library.
     */
    CharacterState FindCharacter(string Name)
    {
        if (Name == null)
            return null;
        CharacterState One;
        if (!_Characters.TryGetValue(Name, out One))
            return null;
        if (One._Object == null)
        {
            ForgetCharacter(Name);
            return null;
        }
        return One;
    }

    /**
     * @brief Take one character out of the registry, silently.
     * @note Locomotion, action, jump and presses stop with no
     *       Events and their Waits completing Ok; the Bind and
     *       any auto-press drop.  The object itself is not
     *       touched and stays registered as an object unless
     *       the caller is unregistering that too.
     */
    void ForgetCharacter(string Name)
    {
        CharacterState One;
        if (Name == null || !_Characters.TryGetValue(Name, out One))
            return;
        SettleCharacter(One);
        _Characters.Remove(Name);
        _CharacterOrder.Remove(Name);
        if (_AutoPressCharacter == Name)
            _AutoPressCharacter = "";
    }

    /**
     * @brief Settle one character: nothing running, nothing owed.
     * @note Detach and unregister share this: every pending Wait
     *       completes Ok, no Event fires, the character idles at
     *       the height it stands at, and its Bind drops.  The
     *       registry entry itself stands, for Detach; forgetting
     *       is ForgetCharacter's half.
     */
    void SettleCharacter(CharacterState One)
    {
        CancelSeating(One, true);
        One._Stance = "Stand";
        One._SeatTarget = "";
        StopSpeech(One, false);
        StopLocomotion(One);
        StopAction(One);
        One._Gait = "Idle";
        One._Speed = 0.0;
        One._Angle = 0.0;
        One._InAir = false;
        One._JumpRise = 0.0;
        One._VerticalVelocity = 0.0;
        CompleteCall(One._PendingJump);
        One._PendingJump = null;
        foreach (PressSlot Slot in new PressSlot[]
                { One._PressLeft, One._PressRight })
        {
            Slot._Phase = PressPhase.None;
            CompleteCall(Slot._PendingCall);
            Slot._PendingCall = null;
        }
        One._PressHand = "";
        One._AutoPress = false;
        One._BindVarRef = "";
        One._BindDirection = "";
        One._BindDirty = false;
        One._WriteSeen = "";
        One._WriteBoundSeen = false;
        ApplyAnimator(One, null);
    }

    /**
     * @brief Fire one Flow.Character Event.
     * @note A refusal from the DLL -- the library not required,
     *       a name it does not know -- is logged, not thrown:
     *       the character arrived, landed, finished or pressed
     *       either way, the FireMoved reading.
     */
    void FireCharacterEvent(string Name,
        params FlowNamedValue[] Params)
    {
        if (_Flow == null || _Flow.IsDisposed)
            return;
        if (!_Flow.FireLibraryEvent(Name, Params))
            Debug.LogError("[RiverFlow] " + Name
                + " was refused: " + _Flow.LastErrorText());
    }

    /** @brief Answer one pending Wait call Ok, once, if it stands. */
    static void CompleteCall(LibraryCall Pending)
    {
        if (Pending != null)
            Pending.Complete(true, "", "");
    }

    /** @brief Whether a Call carries one Param at all. */
    static bool HasParam(LibraryCall Call, string Name)
    {
        return Call.Param(Name).HasValue;
    }

    /** @brief One String Param under any of its accepted names. */
    static string ParamStringAny(LibraryCall Call, string Default,
        string[] Names)
    {
        foreach (string Name in Names)
        {
            FlowValue Value = Call.Param(Name);
            if (Value.HasValue && Value.Type == FlowType.String)
                return Value.Text ?? "";
        }
        return Default;
    }

    /**
     * @brief An optional Position Param, and whether it was given.
     * @param Call The call: Position, a Vector3D of any
     *        precision, and HasPosition when the declaration
     *        carries it.
     * @param Point The position, when given.
     * @return True a position was really given: HasPosition true,
     *         or, with no HasPosition Param, a Position that is
     *         not all zero -- so a declaration whose Position
     *         defaults to (0,0,0) reads as not given, and the
     *         world origin is spelled HasPosition=true.
     *         HasPosition true with no Position throws NoValue,
     *         a seam fault said in words.
     */
    static bool OptionalPosition(LibraryCall Call, out Vector3 Point)
    {
        Point = Vector3.zero;
        bool HasFlag = HasParam(Call, "HasPosition");
        bool Flag = ParamBool(Call, "HasPosition", false);
        if (!HasParam(Call, "Position"))
        {
            if (HasFlag && Flag)
                throw new FlowLibraryException("NoValue",
                    Call.Name + " HasPosition is true but no"
                    + " Position was given.");
            return false;
        }
        double[] Parts = ParamComponents(Call, "Position", 3);
        Point = new Vector3((float)Parts[0], (float)Parts[1],
            (float)Parts[2]);
        if (HasFlag)
            return Flag;
        return Parts[0] != 0.0 || Parts[1] != 0.0 || Parts[2] != 0.0;
    }

    /** @brief One Int32 Param, or the default when it was not given. */
    static int ParamInt(LibraryCall Call, string Name, int Default)
    {
        FlowValue Value = Call.Param(Name);
        return Value.HasValue && Value.Type == FlowType.Int32
            ? Value.Int32Value : Default;
    }

    /** @brief One String Param, or the default when it was not given. */
    static string ParamString(LibraryCall Call, string Name, string Default)
    {
        FlowValue Value = Call.Param(Name);
        return Value.HasValue && Value.Type == FlowType.String
            ? Value.Text ?? "" : Default;
    }

    /**
     * @brief One object-naming Param, in ResolveObject's spelling.
     * @param Call The call.  @param Name Object, Target or Source.
     * @param Default When the Param was not given.
     * @return A String Param as written -- a registered name, a
     *         name or path, or the ObjectRef marker the DLL spells
     *         an ObjectRef Param as.  An ObjectRef value arriving
     *         as itself, kind 57 with the host id in its Id child
     *         (mirrored in Text by the shim), reads as that same
     *         marker here, empty included, so both spellings of
     *         the seam resolve the one way.
     */
    static string ParamObjectString(LibraryCall Call, string Name,
        string Default)
    {
        FlowValue Value = Call.Param(Name);
        if (!Value.HasValue)
            return Default;
        if (Value.Type == FlowType.String)
            return Value.Text ?? "";
        if (Value.Type == FlowType.ObjectRef)
            return ObjectRefMarkerPrefix + Value.ObjectRefId;
        return Default;
    }

    /** @brief One object-naming Param under any of its accepted names. */
    static string ParamObjectAny(LibraryCall Call, string[] Names)
    {
        foreach (string Name in Names)
        {
            FlowValue Value = Call.Param(Name);
            if (Value.HasValue && (Value.Type == FlowType.String
                || Value.Type == FlowType.ObjectRef))
                return ParamObjectString(Call, Name, "");
        }
        return "";
    }

    /** @brief One Bool Param, or the default when it was not given. */
    static bool ParamBool(LibraryCall Call, string Name, bool Default)
    {
        FlowValue Value = Call.Param(Name);
        return Value.HasValue && Value.Type == FlowType.Bool
            ? Value.BoolValue : Default;
    }

    /** @brief One Float Param, Float32 as declared, or the default. */
    static double ParamFloat(LibraryCall Call, string Name, double Default)
    {
        FlowValue Value = Call.Param(Name);
        if (!Value.HasValue)
            return Default;
        if (Value.Type == FlowType.Float32)
            return Value.Float32Value;
        if (Value.Type == FlowType.Float64)
            return Value.Float64Value;
        return Default;
    }

    /**
     * @brief One compound Param's flat components, count checked.
     * @param Call The call.
     * @param Name The Param name: Position, Rotation, Scale, Transform.
     * @param Count 3, or 9 for a Transform.
     * @return The components in declared order.  Throws
     *         FlowLibraryException NoValue when the Param is missing
     *         or holds some other shape: the DLL declares these
     *         Params, so a wrong shape is a seam fault said in words,
     *         never a plausible wrong pose.
     */
    static double[] ParamComponents(LibraryCall Call, string Name, int Count)
    {
        FlowValue Value = Call.Param(Name);
        if (!Value.HasValue || Value.Items == null)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Param " + Name + " was not given a value.");
        double[] Components = Value.Components();
        if (Components.Length != Count)
            throw new FlowLibraryException("NoValue",
                Call.Name + " Param " + Name + " holds " + Components.Length
                + " components, not " + Count + ".");
        return Components;
    }
}



/**
 * @brief One character's state, copied out of the host.
 * @note RiverFlowUnityHost.CharacterStateOf hands this out: what
 *       Flow last asked the character to do, for an application
 *       that shows a held item, places a finger at PressAt, or
 *       logs the state.  A snapshot, not a handle -- changing it
 *       changes nothing in the host or in Flow.
 */
public sealed class FlowCharacterSnapshot
{
    /** @brief The character's registered name. */
    public string Name;
    /** @brief The character's object. */
    public GameObject Object;
    /** @brief Its Animator, or null when it has none. */
    public Animator Animator;
    /** @brief Idle, Walk, Run, Sprint, or a pack gait. */
    public string Gait;
    /** @brief The Move direction name last given. */
    public string Direction;
    /** @brief Direction angle from facing, degrees, -180..180. */
    public double Angle;
    /** @brief Effective speed, metres per second; 0 at Idle. */
    public double Speed;
    /** @brief Stand, Crouch, Prone, Sit, Swim, or a pack stance. */
    public string Stance;
    /** @brief The Target last sat or stood at, or "". */
    public string SeatTarget;
    /** @brief SitOn phase: "", Going, Turning, Seated, Standing. */
    public string SeatPhase;
    /** @brief True seated by SitOn, a child of the seat point. */
    public bool Seated;
    /** @brief None, Pistol, Rifle, or a pack item. */
    public string Item;
    /** @brief The running Play action, or "". */
    public string Action;
    /** @brief How many Play actions have started. */
    public uint ActionCount;
    /** @brief Right, Left or Both. */
    public string Handedness;
    /** @brief Whether the character is in the air. */
    public bool InAir;
    /** @brief Whether locomotion is running. */
    public bool Moving;
    /** @brief The pressing hand, Left or Right, or "". */
    public string PressHand;
    /** @brief The latest press target's name, or "". */
    public string PressTarget;
    /** @brief Where the latest press lands, world coordinates. */
    public Vector3 PressAt;
    /** @brief How many presses have touched. */
    public uint PressCount;
    /** @brief Whether this character presses what is clicked. */
    public bool AutoPress;
    /** @brief Whether a bound variable is driving it. */
    public bool WriteBound;
    /** @brief The bound State variable, or "". */
    public string BoundVariable;
}
/**
 * @brief One stored LAN dtspcd pairing (Section 17.7, slice 7e).
 * @note Host and CommandPort name the daemon machine, Fingerprint
 *       is its certificate's 64 hex digits as the operator showed
 *       them, and Token is what pairing issued.  Together they let
 *       a later run reconnect over pinned TLS with no code typed.
 *       The token is a credential: keep the store protected and
 *       never log the token.
 */
public sealed class DtspcdPairing
{
    public string Host;
    public int CommandPort;
    public string Fingerprint;
    public string Token;
}

/**
 * @brief Where the application keeps a LAN dtspcd pairing (7e).
 * @note The storage seam: the host owns when to load, save, and
 *       forget; the application owns where, because protected
 *       storage differs per platform (DPAPI on Windows, Keystore
 *       on Android, a profile-folder file as the plain fallback).
 *       Implementations must not log the token.
 */
public interface IDtspcdPairingStore
{
    /** @brief The stored pairing, or false when none is stored. */
    bool TryLoad(out DtspcdPairing Pairing);

    /** @brief Store this pairing, replacing any older one. */
    bool Save(DtspcdPairing Pairing);

    /** @brief Forget any stored pairing.  Safe when none is stored. */
    void Clear();
}
