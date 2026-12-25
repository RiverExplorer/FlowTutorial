/**
 * @file FlowSession.cs
 * @brief Generic Flow session MonoBehaviour for UnitySupport:
 *        owns the Flow instance and its Unity host, loads the
 *        application's Flow file, steps it every frame, and
 *        holds the registration statics application code calls
 *        to name its characters, media, input actions and UI
 *        panels for Flow.
 * @note This is the game-independent half of what was
 *       RiverFlowCoopSession.  Nothing here names a game, a
 *       scene, a character, a lobby or an account: the
 *       application supplies its Flow file path and an
 *       IFlowSessionHooks implementation, and everything
 *       game-specific (its characters, its panel, its login,
 *       its multiplayer pipe) stays in application code,
 *       reached through the hooks at the same points in the
 *       frame where it ran before the split.
 * @note The namespace is load-bearing.  A global FlowSession
 *       type already exists: the native session handle
 *       RiverFlowFdl.CreateSession returns.  This
 *       MonoBehaviour is RiverExplorer.UnitySupport.FlowSession
 *       so the two never collide; application code aliases it
 *       (using FlowSessionBehaviour =
 *       RiverExplorer.UnitySupport.FlowSession;) rather than
 *       importing the namespace, which would make the bare
 *       name FlowSession ambiguous.
 * @note Registration statics work before this component
 *       exists: input actions and UI panels named early are
 *       held and given to the host the moment it attaches,
 *       before the Flow file loads and long before its first
 *       Step, so one generic hook call works whenever the
 *       application makes it.  Character and media
 *       registration needs the loaded Flow, so those return
 *       false until FlowReady and the caller calls again
 *       next frame, as before.
 * @note Execution order 20000 is load-bearing, as it was on
 *       the combined session: Flow's character state (a
 *       seated stance, gait, speed) is fed to the Animator
 *       here, and an avatar component that does not know Flow
 *       seated it would otherwise overwrite Seated with its
 *       own standing state every frame.  The order must sit
 *       above the avatar component's own (LocalAvatar runs at
 *       10000 in AdventureHUB), or that LateUpdate runs after
 *       this one and un-sits the character Flow is holding
 *       seated.  At 20000 the seated re-assert in LateUpdate
 *       below is the last word on the pose before the frame
 *       is shown, on PC and Oculus/Android alike.  Update
 *       runs at the same order it always did, so the Flow
 *       step still lands after the application's avatar
 *       Update and before any LateUpdate.
 */
using System;
using System.Collections;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace RiverExplorer.UnitySupport
{
    /**
     * @brief The game-specific callbacks FlowSession makes.
     * @note Every callback fires at the point in the frame
     *       where the corresponding game code ran inside the
     *       combined session before the split, so moving game
     *       code behind this interface changes no ordering.
     *       A game with nothing to do at a point implements
     *       that callback empty.
     */
    public interface IFlowSessionHooks
    {
        /**
         * @brief The Flow file loaded; the first Step is next.
         * @param Flow The loaded Flow instance.
         * @note Set any variable a Flow task must already see
         *       when it first waits here: a Task that starts
         *       waiting after an Event fired does not get that
         *       firing, so initial values belong before the
         *       first Step, not after FlowReady.
         */
        void OnFlowLoaded(RiverFlowFdl Flow);

        /**
         * @brief Flow is loaded, stepped once, and ready.
         * @param WarningCount Load warnings the loader counted.
         * @note FlowReady is already true when this fires, so
         *       registration statics called from here register
         *       at once instead of being held.
         */
        void OnFlowReady(int WarningCount);

        /**
         * @brief The Flow file could not be loaded.
         * @param StatusWords One sentence saying what failed,
         *        ready to show the player and log.
         * @note FlowReady stays false and nothing steps; solo
         *       application play is unaffected.
         */
        void OnFlowLoadFailed(string StatusWords);

        /**
         * @brief This frame's Flow step and event drain are done.
         * @note Fires only while FlowReady, after Host.Update,
         *       Flow.Step and the Error drain, in Update at
         *       execution order 20000: the point where the
         *       combined session pumped its multiplayer pipe
         *       and read the variables the step just changed.
         */
        void OnAfterFlowStep();

        /**
         * @brief Late frame, after the seated re-assert.
         * @note The last word before the frame is shown, at
         *       execution order 20000: the point where the
         *       combined session re-freed the cursor while its
         *       panel was open, after the avatar's own
         *       LateUpdate.
         */
        void OnLateFrame();
    }

    /**
     * @brief Owns one Flow instance and its Unity host.
     * @note One per process, persistent across scenes, created
     *       by the application's session shim on its own
     *       holder object.  The application calls Configure
     *       with its Flow file path and hooks, then BeginLoad;
     *       until then nothing loads and the registration
     *       statics simply hold what they are given.
     */
    [DefaultExecutionOrder(20000)]
    public class FlowSession : MonoBehaviour
    {
        /**
         * @brief Log prefix for every line this component writes.
         * @note The application sets its own prefix before
         *       creating the component (AdventureHUB sets
         *       "[COOP-SESSION]") so its Console lines read
         *       exactly as they did before the split.  A
         *       registration refused before that assignment
         *       logs under the default prefix; that is the only
         *       line whose prefix can differ.
         */
        public static string LogTag = "[FLOW-SESSION]";

        static FlowSession _Instance;

        /** @brief The one session component, or null before it. */
        public static FlowSession Instance
        {
            get { return _Instance; }
        }

        RiverFlowFdl _Flow;
        RiverFlowUnityHost _Host;
        bool _FlowReady;
        string _FlowFilePath;
        IFlowSessionHooks _Hooks;

        /** @brief The Flow instance, null until BeginLoad runs. */
        public RiverFlowFdl Flow
        {
            get { return _Flow; }
        }

        /** @brief The Unity host, null until BeginLoad runs. */
        public RiverFlowUnityHost Host
        {
            get { return _Host; }
        }

        /** @brief True once the Flow file is loaded and stepping. */
        public bool FlowReady
        {
            get { return _FlowReady; }
        }

        // Flow.Input registrations handed over before the host
        // exists (the application may name its actions at startup,
        // before the Flow file has loaded): held here and given to
        // the host the moment it attaches, before the first Step,
        // so one generic hook call works whenever it is made.
        static readonly List<KeyValuePair<string, InputAction>>
            _PendingInputActions =
                new List<KeyValuePair<string, InputAction>>();
        static readonly List<InputActionAsset> _PendingInputAssets =
            new List<InputActionAsset>();
        // RegisterInputActions guard (Doug, 2026-12-22): the
        // application's hook call sits in a per-frame path
        // (LocalAvatar.ReadViewAndSitInput), so the same asset
        // arrives hundreds of times a session.  An asset whose
        // action set is unchanged since it was registered with
        // the current host registers and logs once; a changed
        // action set, or a new host, registers again.
        static RiverFlowUnityHost _InputActionsHost;
        static readonly Dictionary<InputActionAsset, string>
            _RegisteredInputAssets =
                new Dictionary<InputActionAsset, string>();
        // Flow.UI panels named before the host exists, held the
        // same way and given to the host when it attaches.
        static readonly List<KeyValuePair<string, Canvas>>
            _PendingUIPanels =
                new List<KeyValuePair<string, Canvas>>();

        /**
         * @brief Forget every static before a Play session starts.
         * @note The tutorial project turns domain reload off
         *       for a faster Play, so without this reset the
         *       statics below survive from one Play session
         *       into the next in the same editor: the old
         *       session component, and registrations handed
         *       over for a host that no longer exists.  A
         *       lesson then appears to remember the last run
         *       (Doug, 2026-12-24: Lesson 2 already knew the
         *       nickname Captain and skipped the message that
         *       says it holds no value yet).  Subsystem
         *       registration runs before the first scene loads
         *       on every Play, domain reload or not, so each
         *       Play starts with no session and no held
         *       registrations, and the scene registers its
         *       panel and actions again as it wakes.
         */
        [RuntimeInitializeOnLoadMethod(
            RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStaticsForPlay()
        {
            _Instance = null;
            _PendingInputActions.Clear();
            _PendingInputAssets.Clear();
            _InputActionsHost = null;
            _RegisteredInputAssets.Clear();
            _PendingUIPanels.Clear();
        }

        void Awake()
        {
            _Instance = this;
        }

        /**
         * @brief Name the Flow file and the game hooks.
         * @param FlowFilePath The application's Flow file,
         *        relative to StreamingAssets, for example
         *        "Configuration/AdventureHUB-Flow.xml".
         * @param Hooks The game's callbacks, or null for none.
         * @note Call before BeginLoad.  Nothing loads here, so
         *       the application keeps its own startup order:
         *       AdventureHUB parses its command line first,
         *       then configures and begins the load at the
         *       point where it used to start the coroutine.
         */
        public void Configure(string FlowFilePath,
            IFlowSessionHooks Hooks)
        {
            _FlowFilePath = FlowFilePath;
            _Hooks = Hooks;
        }

        /**
         * @brief Start loading the configured Flow file.
         * @note The load is a coroutine (UnityWebRequest, so
         *       the same StreamingAssets path works in the
         *       editor, the Windows exe and on Quest, where
         *       StreamingAssets is inside the package).  The
         *       outcome arrives through OnFlowLoaded,
         *       OnFlowReady or OnFlowLoadFailed.
         */
        public void BeginLoad()
        {
            StartCoroutine(LoadFlowFile());
        }

        /**
         * @brief Register any scene object as a named Flow character.
         * @param Name The exact name Flow will use, for example
         *        RiverDunsel.  No empty name, no colon.
         * @param Object The character's object.
         * @return True registered.  False when the Flow session is
         *         not ready yet (call again next frame), the object
         *         is missing, or the host refused, logged in words.
         * @note Generic, Doug 2026-12-22: FlowCharacterRegistration
         *       calls this from data in the Inspector, so no scene
         *       code names a character.  RegisterCharacterObject
         *       above stays the Captain's own path.
         */
        public static bool RegisterNamedCharacter(string Name,
            GameObject Object)
        {
            if (_Instance == null || !_Instance._FlowReady
                || _Instance._Host == null || Object == null
                || string.IsNullOrEmpty(Name))
                return false;
            GameObject Existing = _Instance._Host.FindObject(Name);
            if (Existing != null && Existing != Object)
                _Instance._Host.UnregisterObject(Name);
            bool Ok = _Instance._Host.RegisterCharacter(Name, Object);
            if (!Ok)
                Debug.LogError(LogTag + " Character \"" + Name
                    + "\" register refused: "
                    + _Instance._Host.LastError);
            return Ok;
        }

        /**
         * @brief Take one named character out of the Flow registry.
         * @param Name The registered character name.
         * @return True unregistered; false not ready or not a
         *         character.  The object itself stands.
         */
        public static bool UnregisterNamedCharacter(string Name)
        {
            if (_Instance == null || _Instance._Host == null
                || string.IsNullOrEmpty(Name))
                return false;
            return _Instance._Host.UnregisterCharacter(Name);
        }

        /**
         * @brief Register one application AudioClip as named Flow media.
         * @param Name The Loadable Name Flow will use, for example
         *        RiverDunselFirstMessage.
         * @param Clip The clip, set in an Inspector field.
         * @return True registered.  False when the Flow session is
         *         not ready yet (call again next frame), the clip is
         *         missing, or the host refused, logged in words.
         * @note Generic, Doug 2026-12-22: FlowAudioClipRegistration
         *       calls this from Inspector data, so Character.Speak
         *       and Media.Play reach the clip by name on PC and on
         *       Oculus/Android alike.
         */
        public static bool RegisterNamedAudioClip(string Name,
            AudioClip Clip)
        {
            if (_Instance == null || !_Instance._FlowReady
                || _Instance._Host == null || Clip == null
                || string.IsNullOrEmpty(Name))
                return false;
            bool Ok = _Instance._Host.RegisterAudioClip(Name, Clip);
            if (!Ok)
                Debug.LogError(LogTag + " Media \"" + Name
                    + "\" register refused: "
                    + _Instance._Host.LastError);
            return Ok;
        }

        /**
         * @brief Take one named AudioClip out of Flow media.
         * @param Name The registered media name.
         * @return True removed; false not ready or not registered.
         *         The clip itself stands.
         */
        public static bool UnregisterNamedAudioClip(string Name)
        {
            if (_Instance == null || _Instance._Host == null
                || string.IsNullOrEmpty(Name))
                return false;
            return _Instance._Host.UnregisterAudioClip(Name);
        }

        /**
         * @brief Name one application input action for Flow.Input.
         * @param Name The exact name Flow will use, for example
         *        SitStand.  No empty name, no colon.
         * @param Action The actual InputAction the application's
         *        code reads -- not an action from another instance
         *        of the same asset, which is a different object and
         *        gating it would gate nothing.
         * @return True accepted: registered now, or held and
         *         registered when the Flow host attaches.  False
         *         refused, logged in words.
         * @note Generic, Doug 2026-12-22: this is the one hook
         *       Flow.Input needs from the application, because
         *       Unity keeps no global list of input actions for the
         *       host to find.  Name the actions once, generically;
         *       after that Flow gates them by name with
         *       Input.SetActionEnabled, on PC and Oculus/Android
         *       alike, with no per-scene code.
         */
        public static bool RegisterNamedInputAction(string Name,
            InputAction Action)
        {
            if (string.IsNullOrEmpty(Name) || Action == null)
            {
                Debug.LogError(LogTag + " Input action register "
                    + "refused: a name and the actual action are both "
                    + "needed.");
                return false;
            }
            if (_Instance == null || _Instance._Host == null)
            {
                for (int Index = 0;
                        Index < _PendingInputActions.Count; Index++)
                    if (_PendingInputActions[Index].Key == Name)
                    {
                        _PendingInputActions[Index] =
                            new KeyValuePair<string, InputAction>(
                                Name, Action);
                        return true;
                    }
                _PendingInputActions.Add(
                    new KeyValuePair<string, InputAction>(Name, Action));
                return true;
            }
            bool Ok = _Instance._Host.RegisterInputAction(Name, Action);
            if (!Ok)
                Debug.LogError(LogTag + " Input action \"" + Name
                    + "\" register refused: "
                    + _Instance._Host.LastError);
            return Ok;
        }

        /**
         * @brief Name every action in one asset for Flow.Input.
         * @param Asset The InputActionAsset whose actions the
         *        application reads -- the live instance, for
         *        example the asset inside the generated wrapper
         *        the application already holds
         *        (Settings.EnsureInputActions().asset), not a
         *        second copy of the same .inputactions file.
         * @return How many actions this call newly registered, or
         *         -1 held until the Flow host attaches, or 0
         *         refused, logged in words.
         * @note Each action registers under its own name when that
         *       name is unique in the asset (SitStand), and always
         *       under "Map/Action" (Player/SitStand).  One call
         *       with the shared asset is the whole hook: every
         *       action Flow may gate is named, and no scene code
         *       names an action after that.
         */
        public static int RegisterInputActions(InputActionAsset Asset)
        {
            if (Asset == null)
            {
                Debug.LogError(LogTag + " Input actions register "
                    + "refused: no asset was given.");
                return 0;
            }
            if (_Instance == null || _Instance._Host == null)
            {
                if (!_PendingInputAssets.Contains(Asset))
                    _PendingInputAssets.Add(Asset);
                return -1;
            }
            if (!object.ReferenceEquals(_InputActionsHost,
                    _Instance._Host))
            {
                _InputActionsHost = _Instance._Host;
                _RegisteredInputAssets.Clear();
            }
            string Signature = InputAssetSignature(Asset);
            string Known;
            if (_RegisteredInputAssets.TryGetValue(Asset, out Known)
                    && Known == Signature)
                return 0;
            int Added = _Instance._Host.RegisterInputActions(Asset);
            _RegisteredInputAssets[Asset] = Signature;
            Debug.Log(LogTag + " Flow.Input actions registered: "
                + string.Join(", ",
                    _Instance._Host.InputActionNames()) + ".");
            return Added;
        }

        /**
         * @brief Take one named input action out of Flow.Input.
         * @param Name The registered name.
         * @return True unregistered or unheld; false it was not
         *         registered.  The action itself stands, in
         *         whatever enabled state it is in.
         */
        public static bool UnregisterNamedInputAction(string Name)
        {
            bool Held = false;
            for (int Index = _PendingInputActions.Count - 1;
                    Index >= 0; Index--)
                if (_PendingInputActions[Index].Key == Name)
                {
                    _PendingInputActions.RemoveAt(Index);
                    Held = true;
                }
            if (_Instance != null && _Instance._Host != null
                    && _Instance._Host.UnregisterInputAction(Name))
                return true;
            return Held;
        }

        /**
         * @brief The action set of one asset, as one string.
         * @param Asset The asset to describe.
         * @return Every "Map/Action" name in order, joined; the
         *         RegisterInputActions guard compares it so an
         *         unchanged asset handed over every frame
         *         registers and logs once, while a changed action
         *         set registers again.
         */
        static string InputAssetSignature(InputActionAsset Asset)
        {
            List<string> Names = new List<string>();
            foreach (InputActionMap Map in Asset.actionMaps)
                foreach (InputAction Action in Map.actions)
                    Names.Add(Map.name + "/" + Action.name);
            return string.Join("\n", Names);
        }

        /**
         * @brief Give the host every input action named early.
         * @note Called the moment the host attaches, before the
         *       Flow file loads and long before its first Step, so
         *       an AutoStart task gating SitStand finds it
         *       registered.  The registered names are logged, so
         *       the Console says plainly whether the hook is
         *       connected and what Flow can gate.
         */
        void FlushPendingInputActions()
        {
            if (!object.ReferenceEquals(_InputActionsHost, _Host))
            {
                _InputActionsHost = _Host;
                _RegisteredInputAssets.Clear();
            }
            foreach (InputActionAsset Asset in _PendingInputAssets)
            {
                _Host.RegisterInputActions(Asset);
                _RegisteredInputAssets[Asset] =
                    InputAssetSignature(Asset);
            }
            _PendingInputAssets.Clear();
            foreach (KeyValuePair<string, InputAction> One
                    in _PendingInputActions)
                if (!_Host.RegisterInputAction(One.Key, One.Value))
                    Debug.LogError(LogTag + " Input action \""
                        + One.Key + "\" register refused: "
                        + _Host.LastError);
            _PendingInputActions.Clear();
            string[] Names = _Host.InputActionNames();
            Debug.Log(LogTag + " Flow.Input actions registered: "
                + (Names.Length > 0
                    ? string.Join(", ", Names)
                    : "none yet; the application has not named its "
                        + "input actions for Flow")
                + ".");
        }

        /**
         * @brief Name one Canvas as a panel for Flow.UI.Ask.
         * @param Name The exact panel name, for example
         *        CentralDisplay.  No empty name, no colon.
         * @param PanelCanvas The Canvas Ask messages are built
         *        on, flat or world-space alike; the first panel
         *        registered is the default Ask panel.
         * @return True accepted: registered now, or held and
         *         registered when the Flow host attaches.  False
         *         refused, logged in words.
         * @note Generic, Doug 2026-12-22:
         *       FlowUIPanelRegistration calls this from data in
         *       the Inspector, so no scene code names a panel,
         *       and an Ask that arrives before the panel
         *       registers waits in the host queue and shows when
         *       it does.
         */
        public static bool RegisterNamedUIPanel(string Name,
            Canvas PanelCanvas)
        {
            if (string.IsNullOrEmpty(Name) || PanelCanvas == null)
            {
                Debug.LogError(LogTag + " UI panel register "
                    + "refused: a name and the Canvas are both "
                    + "needed.");
                return false;
            }
            if (_Instance == null || _Instance._Host == null)
            {
                for (int Index = 0;
                        Index < _PendingUIPanels.Count; Index++)
                    if (_PendingUIPanels[Index].Key == Name)
                    {
                        _PendingUIPanels[Index] =
                            new KeyValuePair<string, Canvas>(
                                Name, PanelCanvas);
                        return true;
                    }
                _PendingUIPanels.Add(
                    new KeyValuePair<string, Canvas>(
                        Name, PanelCanvas));
                return true;
            }
            bool Ok = _Instance._Host.RegisterUIPanel(Name,
                PanelCanvas);
            if (!Ok)
                Debug.LogError(LogTag + " UI panel \"" + Name
                    + "\" register refused: "
                    + _Instance._Host.LastError);
            return Ok;
        }

        /**
         * @brief Take one named panel out of Flow.UI.
         * @param Name The registered panel name.
         * @return True unregistered or unheld; false it was not
         *         registered.  The Canvas itself stands.
         */
        public static bool UnregisterNamedUIPanel(string Name)
        {
            bool Held = false;
            for (int Index = _PendingUIPanels.Count - 1;
                    Index >= 0; Index--)
                if (_PendingUIPanels[Index].Key == Name)
                {
                    _PendingUIPanels.RemoveAt(Index);
                    Held = true;
                }
            if (_Instance != null && _Instance._Host != null
                    && _Instance._Host.UnregisterUIPanel(Name))
                return true;
            return Held;
        }

        /**
         * @brief Take one named panel out, only if it is this Canvas.
         * @param Name The registered panel name.
         * @param PanelCanvas The Canvas the caller registered.
         * @return True unregistered or unheld; false the name
         *         stands registered to a different Canvas, so a
         *         component disabling late cannot unregister the
         *         panel that replaced it.
         */
        public static bool UnregisterNamedUIPanel(string Name,
            Canvas PanelCanvas)
        {
            bool Held = false;
            for (int Index = _PendingUIPanels.Count - 1;
                    Index >= 0; Index--)
                if (_PendingUIPanels[Index].Key == Name
                        && _PendingUIPanels[Index].Value
                            == PanelCanvas)
                {
                    _PendingUIPanels.RemoveAt(Index);
                    Held = true;
                }
            if (_Instance != null && _Instance._Host != null
                    && _Instance._Host.UnregisterUIPanel(Name,
                        PanelCanvas))
                return true;
            return Held;
        }

        /**
         * @brief Give the host every panel named early.
         * @note Called the moment the host attaches, before the
         *       Flow file loads and long before its first Step,
         *       so an AutoStart Ask finds its panel registered.
         *       The registered names are logged, so the Console
         *       says plainly whether a panel stands and which
         *       one is the default.
         */
        void FlushPendingUIPanels()
        {
            foreach (KeyValuePair<string, Canvas> One
                    in _PendingUIPanels)
                if (!_Host.RegisterUIPanel(One.Key, One.Value))
                    Debug.LogError(LogTag + " UI panel \""
                        + One.Key + "\" register refused: "
                        + _Host.LastError);
            _PendingUIPanels.Clear();
            string[] Names = _Host.UIPanelNames();
            Debug.Log(LogTag + " Flow.UI panels registered: "
                + (Names.Length > 0
                    ? string.Join(", ", Names)
                        + " (the first is the default Ask panel)"
                    : "none yet; no panel has been named for Flow, "
                        + "so an Ask will wait until one registers")
                + ".");
        }

        /**
         * @brief Load the Flow file from StreamingAssets.
         * @note The host attaches and every held registration
         *       is flushed before the file loads, so an
         *       AutoStart task finds its input actions and
         *       panels already registered.  The game hook runs
         *       between the load and the first Step, the step
         *       runs once before FlowReady so tasks reach their
         *       Wait before anything fires an event at them,
         *       and only then is FlowReady set and announced.
         *       The Flow instance and its Unity host then step
         *       every frame, solo or in session; hosting and
         *       joining reuse them and are the game's affair.
         */
        /**
         * @brief Report a load failure in words, always.
         * @param StatusWords One sentence saying what failed.
         * @note The Console line is unconditional (Doug,
         *       2026-12-24): a game that passes no hooks, as
         *       the Flow tutorial does, must still hear why
         *       nothing happened, instead of a silent scene.
         *       The hook still fires for a game that shows
         *       the words to the player.
         */
        void ReportLoadFailed(string StatusWords)
        {
            Debug.LogError(LogTag + " " + StatusWords);
            if (_Hooks != null)
                _Hooks.OnFlowLoadFailed(StatusWords);
        }

        IEnumerator LoadFlowFile()
        {
            string Path = Application.streamingAssetsPath + "/"
                + _FlowFilePath;
            string Url = Path.Contains("://") ? Path : "file://" + Path;
            using (UnityWebRequest Request = UnityWebRequest.Get(Url)) {
                yield return Request.SendWebRequest();
                if (Request.result != UnityWebRequest.Result.Success) {
                    ReportLoadFailed("Flow file "
                        + _FlowFilePath
                        + " could not be read: " + Request.error
                        + " (looked in StreamingAssets at "
                        + Path + "). Nothing will run until "
                        + "the file is there.");
                    yield break;
                }
                Debug.Log(LogTag + " Flow file " + _FlowFilePath
                    + " read from StreamingAssets ("
                    + Request.downloadHandler.text.Length
                    + " characters). Starting the Flow runtime.");
                try {
                    _Flow = new RiverFlowFdl();
                    _Host = new RiverFlowUnityHost();
                    if (!_Host.Attach(_Flow)) {
                        ReportLoadFailed(
                            "Flow host refused: " + _Host.LastError);
                        yield break;
                    }
                    Debug.Log(LogTag + " Flow runtime started "
                        + "and the Unity host attached. Loading "
                        + _FlowFilePath + ".");
                    FlushPendingInputActions();
                    FlushPendingUIPanels();
                    int WarningCount;
                    string DisplayName = _FlowFilePath;
                    int Slash = DisplayName.LastIndexOf('/');
                    if (Slash >= 0)
                        DisplayName = DisplayName.Substring(Slash + 1);
                    if (!_Flow.LoadText(Request.downloadHandler.text,
                            DisplayName, out WarningCount)) {
                        ReportLoadFailed("Flow file "
                            + _FlowFilePath
                            + " refused: " + _Flow.LastErrorText());
                        yield break;
                    }
                    if (_Hooks != null)
                        _Hooks.OnFlowLoaded(_Flow);
                    _Flow.Step(0.0);
                    LogFlowEvents();
                    _FlowReady = true;
                    Debug.Log(LogTag + " Flow file " + _FlowFilePath
                        + " loaded and running"
                        + (WarningCount > 0
                            ? " with " + WarningCount
                                + " load warning(s)"
                            : "")
                        + ". Its AutoStart tasks have taken "
                        + "their first step.");
                    if (_Hooks != null)
                        _Hooks.OnFlowReady(WarningCount);
                } catch (Exception Caught) {
                    ReportLoadFailed(
                        "Loading the Flow file threw "
                        + Caught.GetType().Name + ": "
                        + Caught.Message
                        + " (a DllNotFoundException here means "
                        + "RiverFlowControl.dll or one of its "
                        + "dependency DLLs did not load).");
                }
            }
        }

        /**
         * @brief Drain Flow events; Errors go to the Console.
         * @note Nothing polled these before, so a Flow Error (for
         *       example a Place or Media call refused) was silent
         *       and the chair simply did not move.
         */
        void LogFlowEvents()
        {
            if (_Flow == null)
                return;
            foreach (FlowEvent One in _Flow.PollEvents()) {
                if (One.Name == "Error") {
                    FlowValue Message = One.Param("Message");
                    FlowValue Task = One.Param("Task");
                    Debug.LogError(LogTag + " Flow Error in "
                        + (Task.HasValue ? Task.StringValue : "?")
                        + ": " + (Message.HasValue
                            ? Message.StringValue : "(no message)"));
                    // A task that gated input and then errored
                    // never reaches its re-enable statement, and
                    // E stayed dead after the SitOn test (Doug,
                    // 2026-12-22): a failed Flow task must not
                    // leave the application's input gated.
                    if (_Host != null)
                        _Host.RestoreInputActionsDisabledByFlow();
                }
            }
        }

        public int VarInt(string Name)
        {
            if (_Flow == null)
                return -99999;
            FlowValue Value = _Flow.GetVariable(Name);
            return Value.HasValue ? Value.Int32Value : -99999;
        }

        public string VarText(string Name)
        {
            if (_Flow == null)
                return "(none)";
            FlowValue Value = _Flow.GetVariable(Name);
            return Value.HasValue ? Value.StringValue : "(none)";
        }

        void Update()
        {
            if (!_FlowReady)
                return;
            _Host.Update(Time.deltaTime);
            _Flow.Step(Time.deltaTime);
            LogFlowEvents();
            if (_Hooks != null)
                _Hooks.OnAfterFlowStep();
        }

        /**
         * @brief Last word on a seated character's pose.
         * @note Runs after the application's avatar Update and
         *       LateUpdate rewrites (execution order 20000),
         *       before the frame is shown; the game hook then
         *       gets the same late point for its own work,
         *       such as holding the cursor free while its
         *       panel is open.
         */
        void LateUpdate()
        {
            if (_FlowReady && _Host != null)
                _Host.ReassertSeatedCharacters();
            if (_Hooks != null)
                _Hooks.OnLateFrame();
        }

        /**
         * @brief End the Flow instance with this component.
         * @note The host detaches first, while the Flow
         *       instance still stands, and the instance is
         *       then disposed, which destroys the native
         *       runtime and every variable value in it.  This
         *       teardown is what makes each Play session
         *       start fresh (Doug, 2026-12-24): before it,
         *       stopping Play left the native instance rooted
         *       and undisposed in the editor, so a lesson
         *       could carry values such as a nickname set
         *       by the last run into the next run instead of
         *       starting from the Flow file's own defaults.
         *       In AdventureHUB the holder is
         *       DontDestroyOnLoad, so this runs only as the
         *       process ends there, exactly as before.
         */
        void OnDestroy()
        {
            bool HadFlow = _Flow != null;
            if (_Host != null)
                _Host.Detach();
            if (_Flow != null)
                _Flow.Dispose();
            _Host = null;
            _Flow = null;
            _FlowReady = false;
            if (_Instance == this)
                _Instance = null;
            if (HadFlow)
                Debug.Log(LogTag + " Flow session ended and "
                    + "its Flow instance is disposed, so the "
                    + "next Play starts from the Flow file's "
                    + "own defaults.");
        }
    }
}
