/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @brief The C# shim for the typed FDL runtime, Layer 6b + Section
 *        17.7 slice 7a, ABI 3.
 *
 * @note Section 17.7 slice 7a adds the download surface, additive on
 *       ABI 3: SetDownloadCatalog, SetDownloadCache, the prefetch
 *       limit, Prefetch/PrefetchGroup, LoadResource/UnloadResource/
 *       RequestResource, and DownloadContainers, plus ErrorKind
 *       DownloadFailed (7) and IntegrityFailed (8).  No network in
 *       this slice: the application supplies the catalog text it
 *       already holds locally and names a cache directory, and Flow
 *       verifies the containers are whole in that cache before it
 *       dispatches Flow.Resources.Load with ContainerPaths and
 *       AssetPath for the host to open.  Downloaded:{Name} and
 *       DownloadProgress:{Name} arrive through OnEvent/PollEvents
 *       like every other Event.
 *
 * @note Layer 6a adds FlowSession, additive on ABI 3: the in-process
 *       CO-OP session, engine-free with queued transport packets;
 *       Pump runs on the Step thread before Step.  Layer 4a added
 *       the library seam: a host
 *       registers one handler per library (Flow.Place, Flow.Resources)
 *       with RegisterLibraryHandler, the handler answers a LibraryCall
 *       at once or later through LibraryCall.Complete, and the host
 *       fires declared library Events back into Flow with
 *       FireLibraryEvent.  The Unity half of that seam lives in
 *       RiverFlowUnityHost.cs; this file still has no UnityEngine
 *       reference, so a handler exception is reported through the
 *       LibraryHandlerError event and LastLibraryException for the
 *       host to log, never through a Console of this file's own.
 *
 * @note A NEW file beside the legacy shim, on purpose.  RiverFlowUnity.cs
 *       talks to the legacy GC_ StateMachine API in the same DLL and is
 *       not touched, changed, or needed by this file; RiverFlowFdl talks
 *       only to the FDL_ API in src/Public/FdlCApi.hpp.  The names here
 *       (RiverFlowFdl, FlowValue, FlowEvent, the FDL_ prefix itself) are
 *       Doug's to change before anything ships.
 *
 * @note Plain C#, no MonoBehaviour and no UnityEngine reference at all.
 *       A MonoBehaviour owns one RiverFlowFdl, calls Step(Time.deltaTime)
 *       from Update, and Disposes it in OnDestroy.  That keeps the shim
 *       usable from an editor tool or a test harness too, and keeps all
 *       Unity logging in the caller, where the context is.
 *
 * @note UTF-8 bytes everywhere.  No string ever crosses P/Invoke as a
 *       C# string, so no ANSI code page is ever involved: every name,
 *       path, file text, and String value is encoded to UTF-8 bytes
 *       here, and every string the DLL hands out is copied into a C#
 *       string before the next native call, which is exactly what
 *       FdlCApi.hpp requires of a shim.
 *
 * @note Single-threaded, as the C API is: call everything from the
 *       thread that calls Step (Unity's main thread).  A native Callable
 *       handler may Get, Set, and fire Events while it runs; it may not
 *       Step, load a file, or Dispose its own instance.
 *
 * @note Ordering, the one subtle thing in this file.  Native Callables
 *       run live inside FDL_Step, but Events the DLL delivered are only
 *       seen when they are polled.  Left alone, a Report Callable would
 *       log before the VariableChanged Events that caused it.  So the
 *       trampoline below copies the Callable's parameters, then drains
 *       and delivers every pending Event, and only then runs the
 *       registered handler.  The Console therefore reads in the order
 *       things actually happened.
 */
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
#if UNITY_6000_5_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

/**
 * @brief The FDL type tags, exactly the FDL_Type numbers in FdlCApi.hpp.
 * @note Fixed numbers for the life of the API.  Layer 3a runs every type
 *       here except Typedef-as-a-tag (a Typedef value carries its
 *       effective type and the Typedef name in TypeName), all numbered
 *       from the start so a later layer adds behaviour without
 *       renumbering anything.  Exact tags, never widened: an Int32 comes
 *       back an Int32 and a Float32 a Float32.  The 128-bit types keep
 *       their tag and are carried 64-bit, with a load warning (Doug,
 *       2026-12-11), so C# reads them as long, ulong or double.
 */
public enum FlowType
{
    None = 0,
    Bool = 1,
    Int32 = 2,
    Int64 = 3,
    UInt32 = 4,
    UInt64 = 5,
    Float32 = 6,
    Float64 = 7,
    String = 8,
    Bits = 9,
    Blob = 10,
    Char = 11,
    Color8 = 12,
    Color16 = 13,
    Color32 = 14,
    Color64 = 15,
    Date = 16,
    DateTime = 17,
    Duration = 18,
    EulerD16 = 19,
    EulerD32 = 20,
    EulerD64 = 21,
    EulerD128 = 22,
    EulerR16 = 23,
    EulerR32 = 24,
    EulerR64 = 25,
    EulerR128 = 26,
    Float16 = 27,
    Float128 = 28,
    Int8 = 29,
    Int16 = 30,
    Int128 = 31,
    Mime = 32,
    Quaternion16 = 33,
    Quaternion32 = 34,
    Quaternion64 = 35,
    Quaternion128 = 36,
    Time = 37,
    Transform16 = 38,
    Transform32 = 39,
    Transform64 = 40,
    Transform128 = 41,
    UInt8 = 42,
    UInt16 = 43,
    UInt128 = 44,
    Vector2D16 = 45,
    Vector2D32 = 46,
    Vector2D64 = 47,
    Vector2D128 = 48,
    Vector3D16 = 49,
    Vector3D32 = 50,
    Vector3D64 = 51,
    Vector3D128 = 52,
    Array = 53,
    Enum = 54,
    Record = 55,
    Typedef = 56,
    ObjectRef = 57
}

/**
 * @brief Whether a value is there at all, the FDL_Presence numbers.
 * @note Missing is a name nothing declares.  Null is a declared variable
 *       holding no value, because it was removed.  The two are never
 *       confused.  Absent is the draft's "unchanged, not sent" state, in
 *       the model from day one for a later Sync layer; a Layer 1 declared
 *       variable never sits in it.
 */
public enum FlowPresence
{
    Missing = 0,
    Absent = 1,
    Null = 2,
    Value = 3
}

/**
 * @brief The ErrorKind numbers of draft Section 15.6.
 * @note An Error Event carries the kind twice: Kind, a real Enum value
 *       (Type Enum, TypeName "ErrorKind", the member name in Text, since
 *       Layer 2a), and KindCode, this number as a UInt32.
 */
public enum FlowErrorKind
{
    DivisionByZero = 0,
    OutOfRange = 1,
    NoValue = 2,
    LibraryUnavailable = 3,
    LoadFailed = 4,
    NoImplementation = 5,
    BadEvent = 6,
    DownloadFailed = 7,
    IntegrityFailed = 8,
    Ambiguous = 9
}

/**
 * @brief One resolved download container (Section 17.7, slice 7a).
 * @note Location is relative to the Base Url and to the cache
 *       directory; CachePath is where it sits in the cache, or ""
 *       when no cache directory was named.  Size is meaningful only
 *       when HasSize is true.  Digest is "sha256:<hex>", or "" when
 *       the catalog states none.  Engine is an EngineKind member
 *       name, or "" when the container serves every engine.
 *       ChunkId is the Chunk that holds it.
 */
public struct FlowDownloadContainer
{
    public string Location;
    public string CachePath;
    public string Digest;
    public string Engine;
    public string ChunkId;
    public ulong Size;
    public bool HasSize;

    /** @return The container in words, for a log line. */
    public override string ToString()
    {
        return (Location ?? "") + " (" + (HasSize ? Size + " bytes" : "size unstated")
            + ", chunk " + (ChunkId ?? "")
            + (string.IsNullOrEmpty(Engine) ? "" : ", " + Engine) + ")";
    }
}

/**
 * @brief Where dtspcd offload stands (Section 17.7, slice 7c).
 * @note Disabled is offload off, everything downloads in Flow.
 *       Discovering is looking for a daemon; jobs hold for the
 *       grace, then download direct.  Connected offloads new jobs.
 *       Unavailable heard nothing usable; jobs download direct
 *       while discovery keeps listening, so a daemon started later
 *       takes new jobs.
 */
public enum FlowDtspcdState
{
    Disabled = 0,
    Discovering = 1,
    Connected = 2,
    Unavailable = 3
}

/**
 * @brief One snapshot of dtspcd offload (Section 17.7, slice 7c).
 * @note Detail says it in words for a status line or a log
 *       ("connected to dtspcd at 127.0.0.1:51234", "no dtspcd
 *       session file ...; downloading directly").  Counts are since
 *       the last SetDtspcdOffload: containers sent to the daemon,
 *       handovers re-verified in the shared cache and taken, and
 *       containers that fell back to direct download after the
 *       daemon refused, failed, or was killed.  IssuedToken is set
 *       once after pairing; store it in the app's own protected
 *       storage and pass it back as the token on later runs.
 *       DaemonRunning is the daemon's active subscription count
 *       from its last status reply, or -1 when unknown.
 */
public struct FlowDtspcdStatus
{
    public FlowDtspcdState State;
    public bool Enabled;
    public bool Connected;
    public string Detail;
    public string Host;
    public int CommandPort;
    public uint Pid;
    public string Instance;
    public string DaemonCacheDirectory;
    public string IssuedToken;
    public ulong Offloaded;
    public ulong Handovers;
    public ulong Fallbacks;
    public int InFlight;
    public int DaemonRunning;
    public ulong DaemonCacheBytes;
    /** @brief True when the daemon connection is pinned TLS (7e). */
    public bool Tls;
    /**
     * @brief The pinned certificate fingerprint of the live TLS
     *        connection (7e), 64 lowercase hex digits, or "" when
     *        not connected over TLS.  Compare it with the
     *        fingerprint stored at pairing; a different one means
     *        a different daemon answered.
     */
    public string Fingerprint;

    /** @return The standing in words, for a log line. */
    public override string ToString()
    {
        return State + ": " + (Detail ?? "")
            + " (offloaded " + Offloaded + ", handovers " + Handovers
            + ", fallbacks " + Fallbacks
            + (Tls ? ", TLS fingerprint " + (Fingerprint ?? "") : "")
            + ")";
    }
}

/**
 * @brief The DeviceKind members (Section 29.2, Layer 3b).
 * @note The numbers are the draft's UInt8 member values, Other 255
 *       and not 16.  A DeviceConnected Event's Kind Param is an Enum
 *       value whose Text is the member name, for example "Gamepad",
 *       and whose TypeName is "DeviceKind".
 */
public enum FlowDeviceKind
{
    HMD = 0,
    Keyboard = 1,
    Mouse = 2,
    Gamepad = 3,
    VRController = 4,
    HandTracking = 5,
    EyeTracking = 6,
    Tracker = 7,
    Joystick = 8,
    SteeringWheel = 9,
    ArcadeStick = 10,
    Touchscreen = 11,
    Pen = 12,
    Microphone = 13,
    Speakers = 14,
    Webcam = 15,
    Other = 255
}

/**
 * @brief The DisconnectReason members (Section 29.2, Layer 3b).
 * @note Normal is an ordinary removal, Requested is the application
 *       or the user asking for the disconnect, Unexpected is the
 *       device dropping.  A DeviceDisconnected Event's Reason Param
 *       is an Enum value whose Text is the member name.
 */
public enum FlowDisconnectReason
{
    Normal = 0,
    Requested = 1,
    Unexpected = 2
}

/**
 * @brief What DecodeInstance did with one wire record (Layer 5a).
 * @note SkippedUnknown is not an error: a record whose Record
 *       Dictid this dictionary does not know is skipped by its
 *       Length and the session goes on (wire draft Section 9.2).
 */
public enum FlowDecodeOutcome
{
    Refused = 0,
    Applied = 1,
    SkippedUnknown = 2
}

/**
 * @brief What a decode skipped as unknown to this dictionary (Layer 5b).
 * @note UnknownRecordDictid is the Record Dictid skipped whole,
 *       0 when none.  UnknownMembers counts present unknown
 *       trailing members of a known Record.  UnknownEnumMembers
 *       counts Enum values whose member Dictid is unknown here:
 *       consumed, the old value kept.  SkippedItems and
 *       SkippedBytes count uninterpreted CBOR items and octets
 *       passed over by a Length.  Anything nonzero is a
 *       compatibility signal to log, never data to guess at.
 */
public struct FlowSkipReport
{
    public ulong UnknownRecordDictid;
    public ulong UnknownMembers;
    public ulong UnknownEnumMembers;
    public ulong SkippedItems;
    public ulong SkippedBytes;

    /** @brief True when anything was skipped. */
    public bool Anything
    {
        get
        {
            return UnknownRecordDictid != 0 || UnknownMembers != 0
                || UnknownEnumMembers != 0 || SkippedItems != 0 || SkippedBytes != 0;
        }
    }

    /** @return The report in words, for a log line. */
    public override string ToString()
    {
        if (!Anything)
            return "skipped nothing";
        return "skipped unknownRecord=" + UnknownRecordDictid
            + " unknownMembers=" + UnknownMembers
            + " unknownEnumMembers=" + UnknownEnumMembers
            + " items=" + SkippedItems + " bytes=" + SkippedBytes;
    }
}

/**
 * @brief One typed Flow value in C#.
 * @note The same recursive shape as FDL_Value, copied whole into C#:
 *       this is a snapshot, never a live view of the variable.  Only the
 *       member the Type names is meaningful: Signed for Bool (0 or 1) and
 *       the signed integers, Int128 included (carried 64-bit); Unsigned
 *       for the unsigned integers and Bits, whose width is Aux; Real for
 *       the floats, a narrower one already rounded by the DLL; Text for
 *       String, Char and an Enum's member name; Bytes for a Blob, NULs
 *       and all; Items for an Array (Aux is the element type), for an
 *       ObjectRef (its five children Id, Exists, Name, Path and
 *       Transform, in that order, exactly as they cross the C API --
 *       Text also holds the Id, "" when the ObjectRef is empty, so
 *       ObjectRefId reads the one place either way) and for
 *       every compound, children in declared order -- a Transform is
 *       three rows of three, calendar fields are in draft order.
 *       TypeName is the Typedef name, or an Enum's name, "" otherwise.
 *       Build one with the From* factories and read it with the typed
 *       properties, Field("Hour"), Item(1) and Components(), which
 *       refuse loudly instead of handing back a plausible wrong number.
 *       Nothing here clamps, wraps or rounds on its own: the DLL applies
 *       the declared rules (an Euler wraps, a Color past 1.0 is refused)
 *       and says so, so C# and Flow code get exactly the same answer.
 */
#if UNITY_6000_5_OR_NEWER
[NoAutoStaticsCleanup]
#endif
public struct FlowValue
{
    public FlowType Type;
    public FlowPresence Presence;
    public long Signed;
    public ulong Unsigned;
    public double Real;
    public string Text;

    /** @brief Child values for an Array or compound, copied whole; null otherwise. */
    public FlowValue[] Items;

    /** @brief Packed octets for a Blob, copied; null otherwise.  A NUL is data. */
    public byte[] Bytes;

    /** @brief The Typedef name, or an Enum's name; "" for a plain built-in. */
    public string TypeName;

    /** @brief A Bits width, or an Array's element FlowType; 0 otherwise. */
    public long Aux;

    /** @brief True when this holds an actual value. */
    public bool HasValue { get { return Presence == FlowPresence.Value; } }

    /**
     * @brief A Bool value.
     * @param Value The value.
     * @return The typed value.
     */
    public static FlowValue FromBool(bool Value)
    {
        FlowValue Made = Blank(FlowType.Bool);
        Made.Signed = Value ? 1 : 0;
        return Made;
    }

    /**
     * @brief An Int32 value.
     * @param Value The value.
     * @return The typed value.
     */
    public static FlowValue FromInt32(int Value)
    {
        FlowValue Made = Blank(FlowType.Int32);
        Made.Signed = Value;
        return Made;
    }

    /**
     * @brief An Int64 value.
     * @param Value The value.
     * @return The typed value.
     */
    public static FlowValue FromInt64(long Value)
    {
        FlowValue Made = Blank(FlowType.Int64);
        Made.Signed = Value;
        return Made;
    }

    /**
     * @brief A UInt32 value.
     * @param Value The value.
     * @return The typed value.
     */
    public static FlowValue FromUInt32(uint Value)
    {
        FlowValue Made = Blank(FlowType.UInt32);
        Made.Unsigned = Value;
        return Made;
    }

    /**
     * @brief A UInt64 value.
     * @param Value The value.
     * @return The typed value.
     */
    public static FlowValue FromUInt64(ulong Value)
    {
        FlowValue Made = Blank(FlowType.UInt64);
        Made.Unsigned = Value;
        return Made;
    }

    /**
     * @brief A Float32 value.
     * @param Value The value.  Carried in Real at float precision, exactly
     *        as the C API carries it; the tag is what says Float32.
     * @return The typed value.
     */
    public static FlowValue FromFloat32(float Value)
    {
        FlowValue Made = Blank(FlowType.Float32);
        Made.Real = Value;
        return Made;
    }

    /**
     * @brief A Float64 value.
     * @param Value The value.
     * @return The typed value.
     */
    public static FlowValue FromFloat64(double Value)
    {
        FlowValue Made = Blank(FlowType.Float64);
        Made.Real = Value;
        return Made;
    }

    /**
     * @brief A String value.
     * @param Value The text, any Unicode; null reads as the empty String.
     *        It crosses to the DLL as UTF-8 bytes with a byte count.
     * @return The typed value.
     */
    public static FlowValue FromString(string Value)
    {
        FlowValue Made = Blank(FlowType.String);
        Made.Text = Value ?? "";
        return Made;
    }


    /** @brief An Int8 value. @param Value The value. @return The typed value. */
    public static FlowValue FromInt8(sbyte Value) { FlowValue Made = Blank(FlowType.Int8); Made.Signed = Value; return Made; }

    /** @brief An Int16 value. @param Value The value. @return The typed value. */
    public static FlowValue FromInt16(short Value) { FlowValue Made = Blank(FlowType.Int16); Made.Signed = Value; return Made; }

    /**
     * @brief An Int128 value, carried 64-bit.
     * @param Value The value, in Int64 range: 128-bit values are not
     *        implemented, the file loaded with a warning saying so, and a
     *        hard-coded value past 64 bits is a load error (Doug,
     *        2026-12-11).  The tag still says Int128.
     * @return The typed value.
     */
    public static FlowValue FromInt128(long Value) { FlowValue Made = Blank(FlowType.Int128); Made.Signed = Value; return Made; }

    /** @brief A UInt8 value. @param Value The value. @return The typed value. */
    public static FlowValue FromUInt8(byte Value) { FlowValue Made = Blank(FlowType.UInt8); Made.Unsigned = Value; return Made; }

    /** @brief A UInt16 value. @param Value The value. @return The typed value. */
    public static FlowValue FromUInt16(ushort Value) { FlowValue Made = Blank(FlowType.UInt16); Made.Unsigned = Value; return Made; }

    /** @brief A UInt128 value, carried 64-bit, as FromInt128. @param Value The value. @return The typed value. */
    public static FlowValue FromUInt128(ulong Value) { FlowValue Made = Blank(FlowType.UInt128); Made.Unsigned = Value; return Made; }

    /**
     * @brief A Float16 value.
     * @param Value The value as a double; the DLL rounds it to true
     *        binary16 and refuses one that would be infinity.  No C#
     *        Half anywhere, so Unity's older language levels are fine.
     * @return The typed value.
     */
    public static FlowValue FromFloat16(double Value) { FlowValue Made = Blank(FlowType.Float16); Made.Real = Value; return Made; }

    /** @brief A Float128 value, carried as Float64, as FromInt128. @param Value The value. @return The typed value. */
    public static FlowValue FromFloat128(double Value) { FlowValue Made = Blank(FlowType.Float128); Made.Real = Value; return Made; }

    /**
     * @brief A Bits value, whole.
     * @param Value The bits as a number: Flow's 1010b, 0xA, 0o12 and 10
     *        are all 10 here.  There are no bitwise operators in Flow
     *        today; Bits are compared whole.
     * @param Width The declared width, 1 to 128.  A width past 64 is
     *        carried 64-bit, with the load warning.
     * @return The typed value, the width in Aux.
     */
    public static FlowValue FromBits(ulong Value, int Width)
    {
        FlowValue Made = Blank(FlowType.Bits);
        Made.Unsigned = Value;
        Made.Aux = Width;
        return Made;
    }

    /**
     * @brief A Char value: one Unicode code point.
     * @param Value The code point as a string, because one code point is
     *        not always one C# char -- an emoji is a surrogate pair, and
     *        the implicit default NUL is "\0", one zero byte.  The DLL
     *        refuses an empty string or two code points, in words.
     * @return The typed value.
     */
    public static FlowValue FromChar(string Value)
    {
        FlowValue Made = Blank(FlowType.Char);
        Made.Text = Value ?? "";
        return Made;
    }

    /** @brief A Char from one C# char. @param Value The character. @return The typed value. */
    public static FlowValue FromChar(char Value) { return FromChar(Value.ToString()); }

    /**
     * @brief A Blob value: packed octets, NULs and all.
     * @param Value The octets; null reads as empty.  Copied here, and
     *        copied again by the DLL on the way in, so mutating the
     *        caller's array afterwards changes nothing in Flow.  A Blob
     *        has no literal in a file: this, from the application, is
     *        how one gets its bytes, and MinSize/MaxSize are octets.
     * @return The typed value.
     */
    public static FlowValue FromBlob(byte[] Value)
    {
        FlowValue Made = Blank(FlowType.Blob);
        Made.Bytes = Value == null ? new byte[0] : (byte[])Value.Clone();
        return Made;
    }

    /**
     * @brief An Enum value, by name -- Enums are names, never numbers.
     * @param EnumName The Enum's name, for example "Weather".  For a
     *        Typedef of an Enum, the declaration decides; the member
     *        name is what is checked.
     * @param Member The member name, for example "Snow".  An unknown
     *        member is refused by the DLL, changing nothing.
     * @return The typed value.
     */
    public static FlowValue FromEnum(string EnumName, string Member)
    {
        FlowValue Made = Blank(FlowType.Enum);
        Made.TypeName = EnumName ?? "";
        Made.Text = Member ?? "";
        return Made;
    }

    /**
     * @brief An ObjectRef value: one application object, whole.
     * @param HostId The host's opaque id for the object -- the Unity
     *        host hands out the GameObject's instance id as text --
     *        or "" (or null) for an empty ObjectRef, one that refers
     *        to no object.  Flow code never sees the id: it holds the
     *        ObjectRef, tests Exists, and names the object with it.
     *        The id is this participant's alone and is never sent.
     * @param Name The object's name now, as Flow's Name member reads
     *        it; "" for the empty ObjectRef.
     * @param Path The object's full path now, as Flow's Path member
     *        reads it; "" for the empty ObjectRef.
     * @param TransformComponents The object's pose now, the nine
     *        Transform64 numbers (position, rotation Euler degrees,
     *        scale), as Flow's Transform member reads it; none for
     *        the empty ObjectRef, whose Transform child then holds
     *        no value.
     * @return The typed value, Type ObjectRef (kind 57): five
     *         children Id (String), Exists (Bool, true exactly when
     *         the id is not ""), Name (String), Path (String) and
     *         Transform (Transform64, or no value), the shape the
     *         C API carries -- a text-only ObjectRef is not a shape
     *         the ABI has and the DLL refuses one.  Text also holds
     *         the id, for ObjectRefId.
     * @note The members are a snapshot from when the host answered
     *       Find or GetChildren, not a live query: an object moved,
     *       renamed or destroyed afterwards still reads the Name,
     *       Path and Transform handed in here, and Exists still
     *       reads true.  Flow code that needs the current pose
     *       calls Place.TransformOf with the ObjectRef, which asks
     *       the host again; naming a destroyed object that way is
     *       refused NoValue.  An array of these is
     *       FromArray(FlowType.ObjectRef, ...), which is how
     *       Flow.Place.GetChildren hands its children back.
     */
    public static FlowValue FromObjectRef(string HostId, string Name,
        string Path, params double[] TransformComponents)
    {
        string Id = HostId ?? "";
        FlowValue Transform;
        if (Id.Length == 0 || TransformComponents == null
            || TransformComponents.Length == 0)
        {
            Transform = Blank(FlowType.Transform64);
            Transform.Presence = FlowPresence.Null;
        }
        else
            Transform = FromTransform64(TransformComponents);
        FlowValue Made = Blank(FlowType.ObjectRef);
        Made.Text = Id;
        Made.Items = new FlowValue[]
        {
            FromString(Id),
            FromBool(Id.Length != 0),
            FromString(Id.Length == 0 ? "" : Name ?? ""),
            FromString(Id.Length == 0 ? "" : Path ?? ""),
            Transform
        };
        return Made;
    }

    /**
     * @brief An ObjectRef by id alone, its snapshot members empty.
     * @param HostId As FromObjectRef above; "" is the empty
     *        ObjectRef, Exists false, Name and Path "", Transform
     *        no value, which is the whole of what an empty
     *        ObjectRef is.
     * @return The five-child ObjectRef, Name and Path "" and no
     *         Transform when the id names an object.
     * @note A host answering Find or GetChildren for a real object
     *       uses the four-argument form and hands in the object's
     *       current name, path and pose; this form is for the
     *       empty ObjectRef and for naming an object where no
     *       snapshot is owed.
     */
    public static FlowValue FromObjectRef(string HostId)
    {
        return FromObjectRef(HostId, "", "");
    }

    /**
     * @brief A whole Array value.
     * @param ElementType The element type, which an empty Array still
     *        needs: it has no children to say it.  The one thin spot in
     *        the encoding, stated: an empty Array of a Typedef carries
     *        the element's effective type only, not the Typedef name.
     * @param Items The elements, in order, each built with its own
     *        factory -- compounds, Enums and calendar values included.
     *        The DLL checks the whole tree against the declaration,
     *        bounds and all, before anything is stored.
     * @return The typed value.
     */
    public static FlowValue FromArray(FlowType ElementType, params FlowValue[] Items)
    {
        FlowValue Made = Blank(FlowType.Array);
        Made.Aux = (long)ElementType;
        Made.Items = Items == null ? new FlowValue[0] : (FlowValue[])Items.Clone();
        return Made;
    }

    /**
     * @brief A whole Record value (Layer 3a).
     * @param RecordName The Record, as declared.  It travels in
     *        TypeName, which is also what RecordName reads back.
     * @param Members The member values, in declared order, each built
     *        with its own factory -- compounds, Enums, nested Records
     *        and Arrays of Records included.  The DLL checks the whole
     *        tree against the declaration, member by member, before
     *        anything is stored.  A member with no value is
     *        FlowValue.NullValue() with its member type.
     * @return The typed value: Type Record, Length the member count,
     *         Aux 0 here (a value read back through an instance path
     *         carries that instance's key in Aux instead).
     */
    public static FlowValue FromRecord(string RecordName, params FlowValue[] Members)
    {
        FlowValue Made = Blank(FlowType.Record);
        Made.TypeName = RecordName ?? "";
        Made.Items = Members == null ? new FlowValue[0] : (FlowValue[])Members.Clone();
        return Made;
    }

    /**
     * @brief A numeric compound from its flat components, any precision.
     * @param Type A Vector2D/3D, EulerD/R, Quaternion, Color16/32/64 or
     *        Transform type, 16, 32, 64 or 128 (128 carried 64-bit).
     *        Color8 is FromColor8, because its components are bytes;
     *        calendar values have their own factories.
     * @param Components In declared order: 2 for a Vector2D, 3 for a
     *        Vector3D or Euler (X, Y, Z), 4 for a Quaternion (X, Y, Z,
     *        W) or Color (R, G, B, A), 9 for a Transform (position,
     *        rotation in Euler degrees, scale -- three rows of three,
     *        built as rows here so Arm[1][2] is a tree walk).
     * @note No clamping, wrapping or rounding here.  The DLL wraps an
     *       Euler to its canonical range, refuses a Color component past
     *       1.0, a non-unit Quaternion and any NaN, and rounds to the
     *       declared precision, exactly as it does for Flow code.
     * @return The typed value.
     */
    public static FlowValue FromComponents(FlowType Type, params double[] Components)
    {
        int Wanted = FlatComponentCount(Type);
        if (Wanted == 0)
            throw new ArgumentException(Type + " is not a numeric compound. Use its own From* factory.");
        if (Components == null || Components.Length != Wanted)
            throw new ArgumentException("A " + Type + " holds " + Wanted + " components, not "
                + (Components == null ? 0 : Components.Length) + ".");
        FlowType Child = ComponentType(Type);
        FlowValue Made = Blank(Type);
        if (Type >= FlowType.Transform16 && Type <= FlowType.Transform128)
        {
            FlowType[] Rows = new FlowType[]
            {
                (FlowType)((int)FlowType.Vector3D16 + ((int)Type - (int)FlowType.Transform16)),
                (FlowType)((int)FlowType.EulerD16 + ((int)Type - (int)FlowType.Transform16)),
                (FlowType)((int)FlowType.Vector3D16 + ((int)Type - (int)FlowType.Transform16))
            };
            Made.Items = new FlowValue[3];
            for (int Row = 0; Row < 3; Row++)
            {
                FlowValue One = Blank(Rows[Row]);
                One.Items = new FlowValue[3];
                for (int Cell = 0; Cell < 3; Cell++)
                {
                    One.Items[Cell] = Blank(Child);
                    One.Items[Cell].Real = Components[Row * 3 + Cell];
                }
                Made.Items[Row] = One;
            }
        }
        else
        {
            Made.Items = new FlowValue[Wanted];
            for (int Index = 0; Index < Wanted; Index++)
            {
                Made.Items[Index] = Blank(Child);
                Made.Items[Index].Real = Components[Index];
            }
        }
        return Made;
    }

    /** @brief A Color8, bytes 0 to 255. @param R Red. @param G Green. @param B Blue. @param A Alpha. @return The typed value. */
    public static FlowValue FromColor8(byte R, byte G, byte B, byte A)
    {
        FlowValue Made = Blank(FlowType.Color8);
        Made.Items = new FlowValue[] { FromUInt8(R), FromUInt8(G), FromUInt8(B), FromUInt8(A) };
        return Made;
    }

    /** @brief The Unity-precision vector, in so many words. @param X X. @param Y Y. @param Z Z. @return A Vector3D32. */
    public static FlowValue FromVector3D32(double X, double Y, double Z) { return FromComponents(FlowType.Vector3D32, X, Y, Z); }

    /** @brief Euler degrees at Unity precision; the DLL wraps each angle. @param X X. @param Y Y. @param Z Z. @return An EulerD32. */
    public static FlowValue FromEulerD32(double X, double Y, double Z) { return FromComponents(FlowType.EulerD32, X, Y, Z); }

    /** @brief A Color32, components 0.0 to 1.0, never clamped. @param R Red. @param G Green. @param B Blue. @param A Alpha. @return The typed value. */
    public static FlowValue FromColor32(double R, double G, double B, double A) { return FromComponents(FlowType.Color32, R, G, B, A); }

    /** @brief A unit Quaternion32, X Y Z W; a non-unit one is refused, not normalised. @param X X. @param Y Y. @param Z Z. @param W W. @return The typed value. */
    public static FlowValue FromQuaternion32(double X, double Y, double Z, double W) { return FromComponents(FlowType.Quaternion32, X, Y, Z, W); }

    /**
     * @brief A Transform32 from its nine numbers.
     * @param Components Position X Y Z, rotation Euler degrees X Y Z,
     *        scale X Y Z.  Other precisions are FromComponents.
     * @return The typed value, three rows of three.
     */
    public static FlowValue FromTransform32(params double[] Components) { return FromComponents(FlowType.Transform32, Components); }

    /**
     * @brief A Transform64 from its nine numbers.
     * @param Components Position X Y Z, rotation Euler degrees X Y Z,
     *        scale X Y Z.  This is the precision a value-returning
     *        Flow.Place call hands back through LibraryCall.SetResult,
     *        so the pose crosses whole and the DLL narrows it to
     *        whatever variable receives it.
     * @return The typed value, three rows of three.
     */
    public static FlowValue FromTransform64(params double[] Components) { return FromComponents(FlowType.Transform64, Components); }

    /**
     * @brief A Date: fields, not a calendar.
     * @param Year The year, negative allowed. @param Month 1 to 12.
     * @param Day 1 to 31.  Real-calendar validity (February 31) is the
     *        application's, exactly as the draft says; field ranges are
     *        the DLL's, and it refuses a month 13.
     * @return The typed value.
     */
    public static FlowValue FromDate(int Year, int Month, int Day)
    {
        FlowValue Made = Blank(FlowType.Date);
        Made.Items = new FlowValue[] { FromInt32(Year), UnsignedField(FlowType.UInt8, Month), UnsignedField(FlowType.UInt8, Day) };
        return Made;
    }

    /**
     * @brief A Time of day, UTC fields.
     * @param Hour 0 to 23. @param Minute 0 to 59. @param Second 0 to 60,
     *        the leap second included. @param Millisecond 0 to 999.
     * @return The typed value.
     */
    public static FlowValue FromTime(int Hour, int Minute, int Second, int Millisecond)
    {
        FlowValue Made = Blank(FlowType.Time);
        Made.Items = TimeFields(Hour, Minute, Second, Millisecond);
        return Made;
    }

    /** @brief A DateTime, UTC, the Date fields then the Time fields. @param Year Year. @param Month Month. @param Day Day. @param Hour Hour. @param Minute Minute. @param Second Second. @param Millisecond Millisecond. @return The typed value. */
    public static FlowValue FromDateTime(int Year, int Month, int Day, int Hour, int Minute, int Second, int Millisecond)
    {
        FlowValue Made = Blank(FlowType.DateTime);
        List<FlowValue> Fields = new List<FlowValue>(FromDate(Year, Month, Day).Items);
        Fields.AddRange(TimeFields(Hour, Minute, Second, Millisecond));
        Made.Items = Fields.ToArray();
        return Made;
    }

    /**
     * @brief A Duration: the draft's eight fields, as written (Section 6.12).
     * @param Years Years, Int16. @param Months Months, Int16.
     * @param Weeks Weeks, Int16. @param Days Days, Int16.
     * @param Hours Hours, Int16. @param Minutes Minutes, Int16, 90 stays 90.
     * @param Seconds Seconds, Int16.
     * @param Milliseconds Milliseconds, Int64 -- not 0..999: that range
     *        in the wire draft belongs to DateTime, not Duration.
     * @return The typed value.
     * @note Nothing is normalised, clamped or wrapped here, and a
     * negative field is kept as given: a whole negative value is eight
     * negative fields (FromDuration(-1, -2, 0, 0, 0, 0, 0, 0) is -P1Y2M),
     * and mixed signs are carried as written.  Equality in the DLL is
     * field-wise, so PT90M is not PT1H30M.  A field past Int16 is handed
     * to the DLL as written and refused there, as a Date's Month 13 is.
     */
    public static FlowValue FromDuration(int Years, int Months, int Weeks, int Days, int Hours, int Minutes,
                                         int Seconds, long Milliseconds)
    {
        FlowValue Made = Blank(FlowType.Duration);
        Made.Items = new FlowValue[]
        {
            SignedField(FlowType.Int16, Years), SignedField(FlowType.Int16, Months),
            SignedField(FlowType.Int16, Weeks), SignedField(FlowType.Int16, Days),
            SignedField(FlowType.Int16, Hours), SignedField(FlowType.Int16, Minutes),
            SignedField(FlowType.Int16, Seconds), FromInt64(Milliseconds)
        };
        return Made;
    }

    /**
     * @brief No value: what SetVariable is given to remove a variable.
     * @note Removing needs no type of its own, and the DLL still refuses
     *       it for a NonNull variable.  This is Null, not Missing.
     * @return A value with Presence Null.
     */
    public static FlowValue NullValue()
    {
        FlowValue Made = new FlowValue();
        Made.Type = FlowType.None;
        Made.Presence = FlowPresence.Null;
        Made.Text = "";
        return Made;
    }

    /** @brief The Bool, or an exception naming what this actually is. */
    public bool BoolValue { get { Expect(FlowType.Bool); return Signed != 0; } }

    /** @brief The Int32, or an exception naming what this actually is. */
    public int Int32Value { get { Expect(FlowType.Int32); return (int)Signed; } }

    /** @brief The Int64, or an exception naming what this actually is. */
    public long Int64Value { get { Expect(FlowType.Int64); return Signed; } }

    /** @brief The UInt32, or an exception naming what this actually is. */
    public uint UInt32Value { get { Expect(FlowType.UInt32); return (uint)Unsigned; } }

    /** @brief The UInt64, or an exception naming what this actually is. */
    public ulong UInt64Value { get { Expect(FlowType.UInt64); return Unsigned; } }

    /** @brief The Float32, or an exception naming what this actually is. */
    public float Float32Value { get { Expect(FlowType.Float32); return (float)Real; } }

    /** @brief The Float64, or an exception naming what this actually is. */
    public double Float64Value { get { Expect(FlowType.Float64); return Real; } }

    /** @brief The String, or an exception naming what this actually is. */
    public string StringValue { get { Expect(FlowType.String); return Text ?? ""; } }


    /** @brief The Int8, or an exception naming what this actually is. */
    public sbyte Int8Value { get { Expect(FlowType.Int8); return (sbyte)Signed; } }

    /** @brief The Int16. */
    public short Int16Value { get { Expect(FlowType.Int16); return (short)Signed; } }

    /** @brief The Int128 as a long: carried 64-bit, tag kept. */
    public long Int128Value { get { Expect(FlowType.Int128); return Signed; } }

    /** @brief The UInt8. */
    public byte UInt8Value { get { Expect(FlowType.UInt8); return (byte)Unsigned; } }

    /** @brief The UInt16. */
    public ushort UInt16Value { get { Expect(FlowType.UInt16); return (ushort)Unsigned; } }

    /** @brief The UInt128 as a ulong: carried 64-bit, tag kept. */
    public ulong UInt128Value { get { Expect(FlowType.UInt128); return Unsigned; } }

    /** @brief The Float16 as a double, already binary16-rounded by the DLL. */
    public double Float16Value { get { Expect(FlowType.Float16); return Real; } }

    /** @brief The Float128 as a double: carried 64-bit, tag kept. */
    public double Float128Value { get { Expect(FlowType.Float128); return Real; } }

    /** @brief The Bits as a number, whole. */
    public ulong BitsValue { get { Expect(FlowType.Bits); return Unsigned; } }

    /** @brief A Bits value's declared width. */
    public int BitsWidth { get { Expect(FlowType.Bits); return (int)Aux; } }

    /** @brief The Char as a string, one code point, "\0" for NUL. */
    public string CharValue { get { Expect(FlowType.Char); return Text ?? ""; } }

    /** @brief An Enum's member name; TypeName is the Enum (or its Typedef). */
    public string EnumMember { get { Expect(FlowType.Enum); return Text ?? ""; } }

    /** @brief An ObjectRef's opaque host id, "" when it is empty. */
    public string ObjectRefId
    {
        get
        {
            Expect(FlowType.ObjectRef);
            return Items != null && Items.Length == 5
                ? Items[0].Text ?? "" : Text ?? "";
        }
    }

    /**
     * @brief True when an ObjectRef refers to an object.
     * @note The snapshot Exists child: false for the empty
     *       ObjectRef.  An object destroyed after Find still reads
     *       true here -- the snapshot is not re-read.
     */
    public bool ObjectRefExists
    {
        get
        {
            Expect(FlowType.ObjectRef);
            return Items != null && Items.Length == 5
                ? Items[1].Signed != 0 : !string.IsNullOrEmpty(Text);
        }
    }

    /** @brief An ObjectRef's snapshot Name, "" when it is empty. */
    public string ObjectRefName
    {
        get
        {
            Expect(FlowType.ObjectRef);
            return Items != null && Items.Length == 5
                ? Items[2].Text ?? "" : "";
        }
    }

    /** @brief An ObjectRef's snapshot Path, "" when it is empty. */
    public string ObjectRefPath
    {
        get
        {
            Expect(FlowType.ObjectRef);
            return Items != null && Items.Length == 5
                ? Items[3].Text ?? "" : "";
        }
    }

    /**
     * @brief An ObjectRef's snapshot Transform child.
     * @return The Transform64 pose from Find/GetChildren time, or
     *         a Transform64 holding no value for the empty
     *         ObjectRef (reading it in Flow is Error NoValue).
     */
    public FlowValue ObjectRefTransform
    {
        get
        {
            Expect(FlowType.ObjectRef);
            if (Items != null && Items.Length == 5)
                return Items[4];
            FlowValue None = Blank(FlowType.Transform64);
            None.Presence = FlowPresence.Null;
            return None;
        }
    }

    /** @brief A Blob's octets, a copy the caller may mutate freely. */
    public byte[] BlobValue { get { Expect(FlowType.Blob); return Bytes == null ? new byte[0] : (byte[])Bytes.Clone(); } }

    /** @brief A Record's name; TypeName is the Record's name for a Record value. */
    public string RecordName { get { Expect(FlowType.Record); return TypeName ?? ""; } }

    /** @brief A Record instance's key, when this value came back through an instance path; 0 otherwise. */
    public long InstanceKey { get { return Type == FlowType.Record || Type == FlowType.Mime ? Aux : 0; } }

    /** @brief An Array's element type, empty Array included. */
    public FlowType ElementType { get { Expect(FlowType.Array); return (FlowType)Aux; } }

    /**
     * @brief How many children or octets this holds.
     * @note An Array's elements, a compound's children (a Transform
     *       answers 3, its rows), a Blob's octets.  0 for a scalar.
     */
    public int ItemCount
    {
        get { return Items != null ? Items.Length : Bytes != null ? Bytes.Length : 0; }
    }

    /**
     * @brief One child by index: an element, a component, a row, a field.
     * @param Index 0-based, declared order.
     * @return The child, itself a whole FlowValue with its exact tag.
     */
    public FlowValue Item(int Index)
    {
        if (Presence != FlowPresence.Value || Items == null || Index < 0 || Index >= Items.Length)
            throw new InvalidOperationException("FlowValue is " + ToString() + "; it has no child " + Index + ".");
        return Items[Index];
    }

    /**
     * @brief One child by its declared name, the way Flow code spells it.
     * @param Name "X", "Y", "Z", "W"; a Color's "R", "G", "B", "A"; a
     *        Transform's "Position", "Rotation", "Scale"; an
     *        ObjectRef's "Id", "Exists", "Name", "Path", "Transform";
     *        a calendar
     *        field, "Year" through "Millisecond", a Duration's "Weeks"
     *        through "Milliseconds"; a Record member's name, "Score" or
     *        "Pos" (Layer 3a).
     * @return The child.  An unknown name throws in words, naming the
     *        type, rather than handing back a plausible wrong field.
     * @note A Record's member names are not in the value tree -- the
     *       tree carries values in declared order only -- so Field on a
     *       Record reads the per-record-name cache below, filled by
     *       RiverFlowFdl whenever it hands a Record value out or is
     *       asked for the names.  Positional Item(i) works without the
     *       names, and always did.  The cache is per record name, not
     *       per instance: two instances defining the same record name
     *       with different members would share the first shape cached,
     *       which no file in this layer does.
     */
    public FlowValue Field(string Name)
    {
        if (Type == FlowType.Record)
        {
            string[] Names;
            if (Presence == FlowPresence.Value && Items != null
                && _RecordMemberNames.TryGetValue(TypeName ?? "", out Names) && Names != null)
                for (int Index = 0; Index < Names.Length && Index < Items.Length; Index++)
                    if (Names[Index] == Name)
                        return Items[Index];
            throw new InvalidOperationException("A record \"" + (TypeName ?? "")
                + "\" has no known field \"" + Name + "\" here: read it through RiverFlowFdl.GetVariable "
                + "or call RiverFlowFdl.RecordMemberNames first, so the member names are known.");
        }
        string[] Fixed = FieldNames(Type);
        if (Presence == FlowPresence.Value && Items != null && Fixed != null)
            for (int Index = 0; Index < Fixed.Length && Index < Items.Length; Index++)
                if (Fixed[Index] == Name)
                    return Items[Index];
        throw new InvalidOperationException("A " + Type + " has no field \"" + Name + "\".");
    }

    /**
     * @brief A Record's member names, in declared order, by record name.
     * @note Filled by RiverFlowFdl.RecordMemberNames (which asks the DLL)
     *       and by GetVariable's walk over a Record value it hands out.
     *       Read by Field, above.  One cache for the process, keyed by
     *       record name alone.
     */
    internal static Dictionary<string, string[]> _RecordMemberNames =
        new Dictionary<string, string[]>();

    /**
     * @brief Remember one Record's member names for Field.
     * @param RecordName The Record, as declared.
     * @param Names The member names, in declared order, or null to
     *        forget what was known (an unknown Record answers null from
     *        the DLL, and forgetting keeps a later load's shape honest).
     */
    internal static void NoteRecordMembers(string RecordName, string[] Names)
    {
        if (RecordName == null)
            return;
        if (Names == null)
            _RecordMemberNames.Remove(RecordName);
        else
            _RecordMemberNames[RecordName] = Names;
    }

    /**
     * @brief A numeric compound's flat components.
     * @return 2, 3, 4 or 9 numbers in declared order (a Transform's rows
     *         flattened position, rotation, scale; a Color8's bytes as
     *         numbers), ready for a Unity Vector3, Color or Quaternion
     *         the caller builds -- this shim has no UnityEngine reference,
     *         on purpose, so it hands out numbers, not engine types.
     */
    public double[] Components()
    {
        if (Presence != FlowPresence.Value || Items == null
            || (FlatComponentCount(Type) == 0 && Type != FlowType.Color8))
            throw new InvalidOperationException("FlowValue is " + ToString() + ", not a numeric compound.");
        List<double> Flat = new List<double>();
        FlattenInto(Flat);
        return Flat.ToArray();
    }

    /**
     * @brief One flat component of a numeric compound, by index (Layer 4a).
     * @param Index 0-based, declared order: a Vector3D32 or EulerD32 is
     *        X, Y, Z; a Transform32 is position X Y Z, rotation Euler
     *        degrees X Y Z, scale X Y Z.  The host reads a Place Param
     *        this way, one number at a time, without building the array
     *        Components() hands out.
     * @return The component.  An index past the compound throws in words,
     *         naming the type and its component count, as Item does.
     */
    public double ComponentAt(int Index)
    {
        double[] Flat = Components();
        if (Index < 0 || Index >= Flat.Length)
            throw new InvalidOperationException("FlowValue is " + ToString() + "; it has no component "
                + Index + " of " + Flat.Length + ".");
        return Flat[Index];
    }

    void FlattenInto(List<double> Flat)
    {
        if (Items == null)
        {
            Flat.Add(Type == FlowType.UInt8 ? Unsigned : Real);
            return;
        }
        foreach (FlowValue One in Items)
            One.FlattenInto(Flat);
    }

    static FlowValue[] TimeFields(int Hour, int Minute, int Second, int Millisecond)
    {
        return new FlowValue[]
        {
            UnsignedField(FlowType.UInt8, Hour), UnsignedField(FlowType.UInt8, Minute),
            UnsignedField(FlowType.UInt8, Second), UnsignedField(FlowType.UInt16, Millisecond)
        };
    }

    /** @brief One signed field, as written; the DLL refuses a value past its type. */
    static FlowValue SignedField(FlowType Type, int Value)
    {
        FlowValue Made = Blank(Type);
        Made.Signed = Value;
        return Made;
    }

    static FlowValue UnsignedField(FlowType Type, int Value)
    {
        if (Value < 0)
            throw new ArgumentException("A " + Type + " field is never negative; " + Value + " was given.");
        FlowValue Made = Blank(Type);
        Made.Unsigned = (ulong)Value;
        return Made;
    }

    /** @brief Flat numbers a numeric compound holds, 0 for anything else. Color8 is bytes, so 0 here. */
    static int FlatComponentCount(FlowType Type)
    {
        if (Type >= FlowType.Transform16 && Type <= FlowType.Transform128) return 9;
        if (Type >= FlowType.Vector2D16 && Type <= FlowType.Vector2D128) return 2;
        if ((Type >= FlowType.Color16 && Type <= FlowType.Color64)
            || (Type >= FlowType.Quaternion16 && Type <= FlowType.Quaternion128)) return 4;
        if ((Type >= FlowType.EulerD16 && Type <= FlowType.EulerR128)
            || (Type >= FlowType.Vector3D16 && Type <= FlowType.Vector3D128)) return 3;
        return 0;
    }

    /** @brief The float tag a compound's components carry, the DLL's own table. */
    static FlowType ComponentType(FlowType Type)
    {
        string Name = Type.ToString();
        if (Name.EndsWith("128")) return FlowType.Float128;
        if (Name.EndsWith("16")) return FlowType.Float16;
        if (Name.EndsWith("32")) return FlowType.Float32;
        return FlowType.Float64;
    }

    static string[] FieldNames(FlowType Type)
    {
        if (Type == FlowType.Date) return new string[] { "Year", "Month", "Day" };
        if (Type == FlowType.Time) return new string[] { "Hour", "Minute", "Second", "Millisecond" };
        if (Type == FlowType.DateTime)
            return new string[] { "Year", "Month", "Day", "Hour", "Minute", "Second", "Millisecond" };
        if (Type == FlowType.Duration)
            return new string[] { "Years", "Months", "Weeks", "Days", "Hours", "Minutes", "Seconds", "Milliseconds" };
        if (Type >= FlowType.Color8 && Type <= FlowType.Color64) return new string[] { "R", "G", "B", "A" };
        if (Type == FlowType.ObjectRef)
            return new string[] { "Id", "Exists", "Name", "Path", "Transform" };
        if (Type >= FlowType.Transform16 && Type <= FlowType.Transform128)
            return new string[] { "Position", "Rotation", "Scale" };
        if (Type >= FlowType.Vector2D16 && Type <= FlowType.Vector2D128) return new string[] { "X", "Y" };
        if (Type >= FlowType.Quaternion16 && Type <= FlowType.Quaternion128)
            return new string[] { "X", "Y", "Z", "W" };
        if (FlatComponentCount(Type) == 3) return new string[] { "X", "Y", "Z" };
        return null;
    }

    /**
     * @brief The value in words, with its exact type, for a log line.
     * @note Invariant culture, so 72.5 never logs as 72,5 on a machine
     *       set to a comma decimal.  Round-trip formatting for the floats.
     * @return For example "42 (Int32)", "72.5 (Float64)", "Null (Int32)",
     *         "Rain (Weather)", "(1, 2, 3) (Vector3D32)",
     *         "2026-12-11T13:45:00.000Z (DateTime)", a Blob as its octet
     *         count and first bytes in hex, an Array with its element type.
     */
    public override string ToString()
    {
        if (Presence != FlowPresence.Value)
            return Presence + " (" + Type + ")";
        if (Type == FlowType.Enum)
            return (Text ?? "") + " (" + (string.IsNullOrEmpty(TypeName) ? "Enum" : TypeName) + ")";
        if (Type == FlowType.Array)
            return Plain() + " (Array of " + (FlowType)Aux
                + (string.IsNullOrEmpty(TypeName) ? "" : ", " + TypeName) + ")";
        if (Type == FlowType.Bits)
            return Plain() + " (Bits Width " + Aux + ")";
        return Plain() + " (" + (string.IsNullOrEmpty(TypeName) ? Type.ToString() : TypeName + " as " + Type) + ")";
    }

    /** @brief The value with no type tag, for a child inside a larger line. */
    string Plain()
    {
        switch (Type)
        {
            case FlowType.Bool:
                return Signed != 0 ? "true" : "false";
            case FlowType.Int8:
            case FlowType.Int16:
            case FlowType.Int32:
            case FlowType.Int64:
            case FlowType.Int128:
                return Signed.ToString(CultureInfo.InvariantCulture);
            case FlowType.UInt8:
            case FlowType.UInt16:
            case FlowType.UInt32:
            case FlowType.UInt64:
            case FlowType.UInt128:
                return Unsigned.ToString(CultureInfo.InvariantCulture);
            case FlowType.Bits:
                return Convert.ToString((long)Unsigned, 2).PadLeft((int)Math.Max(1, Math.Min(Aux, 128)), '0') + "b";
            case FlowType.Float32:
                return ((float)Real).ToString("R", CultureInfo.InvariantCulture);
            case FlowType.Float16:
            case FlowType.Float64:
            case FlowType.Float128:
                return Real.ToString("R", CultureInfo.InvariantCulture);
            case FlowType.String:
                return "\"" + (Text ?? "") + "\"";
            case FlowType.Char:
                return Text == "\0" ? "NUL" : "'" + (Text ?? "") + "'";
            case FlowType.Enum:
                return Text ?? "";
            case FlowType.ObjectRef:
                return string.IsNullOrEmpty(ObjectRefId) ? "empty"
                    : ObjectRefPath.Length != 0 ? ObjectRefPath : ObjectRefId;
            case FlowType.Blob:
            {
                byte[] Octets = Bytes ?? new byte[0];
                StringBuilder Shown = new StringBuilder();
                Shown.Append(Octets.Length).Append(" octets");
                if (Octets.Length > 0)
                {
                    Shown.Append(" [");
                    for (int Index = 0; Index < Octets.Length && Index < 16; Index++)
                    {
                        if (Index > 0) Shown.Append(' ');
                        Shown.Append(Octets[Index].ToString("X2", CultureInfo.InvariantCulture));
                    }
                    if (Octets.Length > 16) Shown.Append(" ...");
                    Shown.Append(']');
                }
                return Shown.ToString();
            }
            case FlowType.Date:
                return DateText(0);
            case FlowType.Time:
                return TimeText(0);
            case FlowType.DateTime:
                return DateText(0) + "T" + TimeText(3) + "Z";
            case FlowType.Duration:
                return DurationText();
            case FlowType.Array:
                return "[" + JoinPlain() + "]";
            default:
                return Items != null ? "(" + JoinPlain() + ")" : Type.ToString();
        }
    }

    string JoinPlain()
    {
        if (Items == null)
            return "";
        string[] Shown = new string[Items.Length];
        for (int Index = 0; Index < Items.Length; Index++)
            Shown[Index] = Items[Index].Presence == FlowPresence.Value
                ? Items[Index].Plain() : Items[Index].ToString();
        return string.Join(", ", Shown);
    }

    string DateText(int First)
    {
        return Items[First].Signed.ToString("0000", CultureInfo.InvariantCulture) + "-"
            + Items[First + 1].Unsigned.ToString("00", CultureInfo.InvariantCulture) + "-"
            + Items[First + 2].Unsigned.ToString("00", CultureInfo.InvariantCulture);
    }

    string TimeText(int First)
    {
        return Items[First].Unsigned.ToString("00", CultureInfo.InvariantCulture) + ":"
            + Items[First + 1].Unsigned.ToString("00", CultureInfo.InvariantCulture) + ":"
            + Items[First + 2].Unsigned.ToString("00", CultureInfo.InvariantCulture) + "."
            + Items[First + 3].Unsigned.ToString("000", CultureInfo.InvariantCulture);
    }

    /**
     * @brief A Duration in its literal form, field for field.
     * @return For example "P1Y2M3W4DT5H6M7.008S", "-P1Y2M", "PT90M",
     *         "PT1500MS", "P1Y-2M", "PT0S" for all zero.
     * @note The DLL's own text, mirrored: a uniform sign rides in front,
     * mixed signs ride on their components, Milliseconds inside 0..999
     * of Seconds' sign is the fraction, any other Milliseconds is the
     * MS component, and nothing is normalised -- so this text, given
     * back as a Duration literal, is the same eight fields.
     */
    string DurationText()
    {
        long[] Fields = new long[8];
        bool Positive = false;
        bool Negative = false;
        for (int Index = 0; Index < 8; Index++)
        {
            Fields[Index] = Items[Index].Signed;
            Positive = Positive || Fields[Index] > 0;
            Negative = Negative || Fields[Index] < 0;
        }
        if (!Positive && !Negative)
            return "PT0S";
        bool Mixed = Positive && Negative;
        StringBuilder Shown = new StringBuilder((!Mixed && Negative) ? "-P" : "P");
        string[] DateMarks = new string[] { "Y", "M", "W", "D" };
        for (int Index = 0; Index < 4; Index++)
            AppendDurationField(Shown, Fields[Index], DateMarks[Index], Mixed);
        if (Fields[4] != 0 || Fields[5] != 0 || Fields[6] != 0 || Fields[7] != 0)
        {
            Shown.Append('T');
            AppendDurationField(Shown, Fields[4], "H", Mixed);
            AppendDurationField(Shown, Fields[5], "M", Mixed);
            bool Fraction = Fields[7] != 0 && DurationMagnitude(Fields[7]) < 1000
                && (Fields[6] == 0 || (Fields[6] < 0) == (Fields[7] < 0));
            if (Fraction)
            {
                if (Mixed && (Fields[6] < 0 || Fields[7] < 0))
                    Shown.Append('-');
                Shown.Append(DurationMagnitude(Fields[6]).ToString(CultureInfo.InvariantCulture));
                Shown.Append('.').Append(DurationMagnitude(Fields[7]).ToString("000", CultureInfo.InvariantCulture));
                Shown.Append('S');
            }
            else
            {
                AppendDurationField(Shown, Fields[6], "S", Mixed);
                if (Fields[7] != 0)
                {
                    if (Mixed && Fields[7] < 0)
                        Shown.Append('-');
                    Shown.Append(DurationMagnitude(Fields[7]).ToString(CultureInfo.InvariantCulture)).Append("MS");
                }
            }
        }
        return Shown.ToString();
    }

    /** @brief One Duration component, omitted when zero, signed when mixed. */
    static void AppendDurationField(StringBuilder Shown, long Value, string Mark, bool Mixed)
    {
        if (Value == 0)
            return;
        if (Mixed && Value < 0)
            Shown.Append('-');
        Shown.Append(DurationMagnitude(Value).ToString(CultureInfo.InvariantCulture)).Append(Mark);
    }

    /** @brief A field's magnitude, exact even for Int64's minimum. */
    static ulong DurationMagnitude(long Value)
    {
        return Value < 0 ? (ulong)(-(Value + 1)) + 1 : (ulong)Value;
    }

    static FlowValue Blank(FlowType Type)
    {
        FlowValue Made = new FlowValue();
        Made.Type = Type;
        Made.Presence = FlowPresence.Value;
        Made.Text = "";
        Made.TypeName = "";
        return Made;
    }

    void Expect(FlowType Wanted)
    {
        if (Presence != FlowPresence.Value || Type != Wanted)
            throw new InvalidOperationException(
                "FlowValue is " + ToString() + ", not a " + Wanted + " holding a value.");
    }
}

/** @brief One named typed value: an Event or Callable parameter. */
public struct FlowNamedValue
{
    public string Name;
    public FlowValue Value;

    /**
     * @brief One named typed value.
     * @param Name The declared Param name.
     * @param Value Its typed value.
     */
    public FlowNamedValue(string Name, FlowValue Value)
    {
        this.Name = Name;
        this.Value = Value;
    }
}

/**
 * @brief One Event delivered to the application.
 * @note Every Event that fires is delivered, waited for or not:
 *       Broadcasts, VariableChanged:{Name} with its typed Value Param,
 *       and Error with Kind (a real ErrorKind Enum), KindCode (UInt32),
 *       Message, Task and Target.  Params are in declared order, and a
 *       Param may be a compound, an Array, a Blob or an Enum whole.
 */
public class FlowEvent
{
    public string Name;
    public FlowNamedValue[] Params;

    /**
     * @brief One Param by name.
     * @param ParamName The declared Param name.
     * @return Its value, or a Missing value when the Event carries no
     *         such Param, so a caller can test Presence instead of
     *         catching anything.
     */
    public FlowValue Param(string ParamName)
    {
        if (Params != null)
            foreach (FlowNamedValue One in Params)
                if (One.Name == ParamName)
                    return One.Value;
        FlowValue Gone = new FlowValue();
        Gone.Type = FlowType.None;
        Gone.Presence = FlowPresence.Missing;
        Gone.Text = "";
        return Gone;
    }

    /**
     * @brief The Event in words, for a log line.
     * @return For example: DoorOpened(DoorID=7 (UInt32))
     */
    public override string ToString()
    {
        StringBuilder Shown = new StringBuilder();
        Shown.Append(Name).Append('(');
        if (Params != null)
            for (int Index = 0; Index < Params.Length; Index++)
            {
                if (Index > 0)
                    Shown.Append(", ");
                Shown.Append(Params[Index].Name).Append('=').Append(Params[Index].Value.ToString());
            }
        Shown.Append(')');
        return Shown.ToString();
    }
}

/** @brief What the loaded file holds, for a log line. */
public struct FlowCounts
{
    public int Variables;
    public int Events;
    public int Callables;
    public int Tasks;

    /** @brief The counts in words. @return One readable line. */
    public override string ToString()
    {
        return Variables + " variables, " + Events + " events, "
            + Callables + " callables, " + Tasks + " tasks";
    }
}

/**
 * @brief What kind of definition a dictionary entry names (Layer 3a).
 * @note The FDL_DictionaryKind numbers in FdlCApi.hpp.  A Dictid
 *       identifies a definition, never an instance and never a Typedef
 *       or a Switch Case V.
 */
public enum FlowDictionaryKind
{
    Record = 0,
    Enum = 1,
    Member = 2,
    Variable = 3,
    Namespace = 4,
    Version = 5
}

/**
 * @brief One dictionary entry: a definition's name and Dictid (Layer 3a).
 * @note Name is the derived qualified name, for example "Player" or
 *       "Player.Score".  Dictid 0 never occurs: 0 means "no such name"
 *       from FindDictid, never an assigned number.
 */
public struct FlowDictionaryEntry
{
    public string Name;
    public ulong Dictid;
    public FlowDictionaryKind Kind;

    /**
     * @brief One dictionary entry.
     * @param Name The derived qualified name.
     * @param Dictid The entry's Dictid.
     * @param Kind What kind of definition it names.
     */
    public FlowDictionaryEntry(string Name, ulong Dictid, FlowDictionaryKind Kind)
    {
        this.Name = Name;
        this.Dictid = Dictid;
        this.Kind = Kind;
    }

    /** @brief The entry in words, for a log line. @return For example "Player.Score=102 (Variable)". */
    public override string ToString()
    {
        return (Name ?? "") + "=" + Dictid + " (" + Kind + ")";
    }
}

/**
 * @brief A native Callable the application provides.
 * @param CallableName The Callable's Name, so one handler can serve several.
 * @param Params Its parameters in declared order, with names, whatever
 *        order the Call wrote them in.  Already copied into C#, so the
 *        handler may keep them.
 * @note It runs on the Task that called it, inside Step, and that Task
 *       waits until it returns.  Keep it short; a slow native Callable
 *       is a slow frame.  Events pending when it was called have already
 *       been delivered to OnEvent before it runs.
 */
public delegate void FlowNativeCallable(string CallableName, FlowNamedValue[] Params);

/**
 * @brief A library handler's deliberate refusal, with its Error Kind (Layer 4a).
 * @note The host throws this, and only this, for a refusal Flow should
 *       hear about as a named Error: Kind is one of the draft Section
 *       15.6 names -- "NoValue" for an object or variable that is not
 *       there, "Ambiguous" for a name or path matching more than
 *       one object, "OutOfRange" for a value outside its declared set,
 *       "LoadFailed" for a resource that would not load,
 *       "LibraryUnavailable" for a library that cannot run here.  The
 *       trampoline turns it into the pending Call's completion with
 *       that Kind and this Message, the calling Task continues, and
 *       nothing is logged as a handler fault: a deliberate refusal is
 *       not a bug.  Any other exception escaping a handler is a bug in
 *       the host: it completes the Call as "NoImplementation", is kept
 *       in RiverFlowFdl.LastLibraryException, and is raised through
 *       RiverFlowFdl.LibraryHandlerError for the host to log.
 */
public sealed class FlowLibraryException : Exception
{
    /** @brief The Error Kind name, for example "NoValue". */
    public string Kind;

    /**
     * @brief One deliberate library refusal.
     * @param Kind The Error Kind name; null or empty reads as "NoValue",
     *        so a refusal always carries a Kind Flow can name.
     * @param Message What refused, in words a world builder can act on.
     */
    public FlowLibraryException(string Kind, string Message)
        : base(Message ?? "")
    {
        this.Kind = string.IsNullOrEmpty(Kind) ? "NoValue" : Kind;
    }
}

/**
 * @brief One library Callable on its way into the host (Layer 4a).
 * @note Params are copied whole into C# before the handler runs, so the
 *       handler may keep this object past the call -- which is the
 *       point: a Wait="true" move keeps its LibraryCall and completes
 *       it when the object arrives, frames later, on the main thread.
 *       Complete is one-shot: the first call is the answer, later calls
 *       do nothing and answer false.  A handler that returns true from
 *       LibraryHandler without calling Complete has answered "done, no
 *       error" synchronously, and this object reads completed from
 *       then on; a handler that returns false owes a Complete later,
 *       success or refusal, or the calling Task waits forever -- no
 *       timeout is invented here.  A value-returning Callable --
 *       Flow.Place.TransformOf, Flow.Place.GetTransform -- is answered
 *       the other way round: the handler calls SetResult with the
 *       value while it still runs, then returns true, and the DLL
 *       hands that value to the expression or the VarRef that asked.
 */
public sealed class LibraryCall
{
    /** @brief The qualified Callable name, for example "Flow.Place.SetPosition". */
    public string Name;

    /** @brief The DLL's number for this call; Complete names it back. */
    public ulong CallId;

    /** @brief Its parameters in declared order, copied; the handler may keep them. */
    public FlowNamedValue[] Params;

    RiverFlowFdl _Owner;
    bool _Completed;
    bool _CompletedOk;
    bool _ResultSet;

    /**
     * @brief One library call, made by the trampoline alone.
     * @param Owner The instance whose DLL made the call.
     * @param Name The qualified Callable name.
     * @param CallId The DLL's number for this call.
     * @param Params The copied parameters, declared order.
     */
    internal LibraryCall(RiverFlowFdl Owner, string Name, ulong CallId, FlowNamedValue[] Params)
    {
        _Owner = Owner;
        this.Name = Name;
        this.CallId = CallId;
        this.Params = Params ?? new FlowNamedValue[0];
    }

    /** @brief True once this call has its answer, synchronous or later. */
    public bool IsCompleted { get { return _Completed; } }

    /**
     * @brief One Param by name.
     * @param ParamName The declared Param name.
     * @return Its value, or a Missing value when the Call carries no
     *         such Param, so a handler can test Presence and supply its
     *         own default instead of catching anything.
     */
    public FlowValue Param(string ParamName)
    {
        foreach (FlowNamedValue One in Params)
            if (One.Name == ParamName)
                return One.Value;
        FlowValue Gone = new FlowValue();
        Gone.Type = FlowType.None;
        Gone.Presence = FlowPresence.Missing;
        Gone.Text = "";
        return Gone;
    }

    /**
     * @brief Hand this call's result value to the DLL, inside the handler.
     * @param Value The typed value the Callable returns, a whole
     *        compound included: Flow.Place.TransformOf and
     *        Flow.Place.GetTransform hand back a Transform64 built
     *        with FlowValue.FromTransform64, position, rotation Euler
     *        degrees and scale, and the DLL assigns it -- to the
     *        expression that called TransformOf, or to the VarRef
     *        GetTransform named, taking the position three out of it
     *        when that variable is a Vector3D.
     * @return True the DLL took the value.  False when this call is
     *         already completed, when a result was already set (the
     *         first value stands, as with Complete), or when the DLL
     *         refused it -- no such call, or a call that returns no
     *         value -- with RiverFlowFdl.LastErrorText saying why.
     * @note Synchronous, and only synchronous: call this while the
     *       handler still runs, before returning true.  It is not a
     *       completion -- the handler still answers the call itself
     *       by returning true, or by Complete, exactly as a call with
     *       no result does.  A handler that returns true without
     *       setting a result on a value-returning call has answered
     *       "done" with nothing to hand back, and what Flow hears
     *       then is the DLL's to say; set the result, or throw
     *       FlowLibraryException with its Kind, never neither.
     */
    public bool SetResult(FlowValue Value)
    {
        if (_Completed || _ResultSet)
            return false;
        bool Took = _Owner != null && _Owner.SetCallResult(CallId, Value);
        if (Took)
            _ResultSet = true;
        return Took;
    }

    /** @brief True once SetResult has handed a value to the DLL. */
    public bool IsResultSet { get { return _ResultSet; } }

    /**
     * @brief Answer this call, now or frames later, on the main thread.
     * @param Ok True done; false refused, and Flow fires Error with
     *        ErrorKind and Message and the calling Task continues.
     * @param ErrorKind The Error Kind name when Ok is false, for
     *        example "NoValue"; ignored when Ok is true.
     * @param Message What happened, in words; may be empty on success.
     * @return True the DLL took the completion.  False when this call
     *         was already completed (the first answer stands), or when
     *         the DLL no longer holds the call -- its Task was stopped,
     *         paused out of existence, or its Local part unloaded while
     *         the host worked -- in which case the completion is
     *         dropped, no Error fires, and the host simply stops.
     * @note Either way this object reads completed after the first
     *       call: a dropped completion is still the end of the call
     *       from the host's side, and retrying it could only answer a
     *       call nobody is waiting on.
     */
    public bool Complete(bool Ok, string ErrorKind, string Message)
    {
        if (_Completed)
            return false;
        _Completed = true;
        _CompletedOk = Ok;
        return _Owner != null && _Owner.CompleteCall(CallId, Ok, ErrorKind, Message);
    }

    /**
     * @brief Mark a synchronous answer the trampoline is about to return.
     * @param Ok The answer the handler gave by returning, or by
     *        completing inside the handler.
     * @note Internal: the trampoline returns 1 or -1 to the DLL for a
     *       synchronous answer and must not also send a completion for
     *       a success, so this only settles this object's own state.
     */
    internal void NoteSynchronousAnswer(bool Ok)
    {
        _Completed = true;
        _CompletedOk = Ok;
    }

    /** @brief Whether the answer this call got was success; meaningful once completed. */
    internal bool CompletedOk { get { return _CompletedOk; } }
}

/**
 * @brief The host function for one library's Callables (Layer 4a).
 * @param Call The call: qualified Name, copied Params, and the
 *        Complete that answers it later when it cannot answer now.
 * @return True done synchronously, no error -- the calling Task goes
 *         on in this Step.  A value-returning Callable
 *         (Flow.Place.TransformOf, Flow.Place.GetTransform) is
 *         answered this way too, with Call.SetResult handing the
 *         value over before the handler returns true.  False
 *         pending: the Task suspends until
 *         Call.Complete is called, which is how Wait="true" waits for
 *         a move, a fade or a load to finish.  Refuse by throwing
 *         FlowLibraryException with its Kind, synchronously or not at
 *         all: a refusal discovered later goes through
 *         Call.Complete(false, Kind, Message), never a throw across
 *         frames.
 * @note It runs on the Task that called it, inside Step, on the main
 *       thread.  GetVariable, SetVariable and FireLibraryEvent are
 *       allowed inside it -- a Bind handler pushes the object's pose
 *       at once, a finished move fires its Event before completing --
 *       and Events pending when it was called have already been
 *       delivered to OnEvent before it runs, as with a native
 *       Callable.  Step, load and Dispose are not allowed inside it,
 *       the standing handler rule.  No exception crosses back into
 *       the DLL: the trampoline catches everything.
 */
public delegate bool LibraryHandler(LibraryCall Call);

/**
 * @brief The operating system values FDL_SetSystemInfo accepts.
 * @note The same members, in the same order, as FDL_OSKind in the C
 *       API header, so a spelling variant cannot compile.
 */
public enum FlowOSKind
{
    Windows,
    Linux,
    MacOS,
    Android,
    IOS,
    Other
}

/**
 * @brief The engine values FDL_SetSystemInfo accepts.
 * @note The same members, in the same order, as FDL_EngineKind in
 *       the C API header.
 */
public enum FlowEngineKind
{
    None,
    Unreal,
    Unity,
    Godot,
    Other
}

/**
 * @brief One FDL Flow instance in the DLL.
 * @note All state is per instance, so two of these are two independent
 *       Flows in one DLL.  Dispose it: the instance is rooted for the
 *       native callbacks, so the garbage collector will not collect it
 *       for you, and there is deliberately no finalizer pretending it
 *       might.
 */
#if UNITY_6000_5_OR_NEWER
[NoAutoStaticsCleanup]
#endif
public class RiverFlowFdl : IDisposable
{
    /** @brief The DLL, the same one the legacy GC_ shim loads. */
    public const string LibraryName = "RiverFlowControl";

    /** @brief The ABI this shim speaks: the 64-byte recursive value tree. */
    public const int ExpectedAbiVersion = 4;

    /**
     * @brief Every Event the DLL delivers, in the order it fired.
     * @note Subscribe to this OR call PollEvents, not both: with a
     *       subscriber, Step delivers each Event here as it comes (and a
     *       native Callable's pending Events arrive just before that
     *       Callable's handler); with none, Events wait for PollEvents.
     */
    public event Action<FlowEvent> OnEvent;

    /**
     * @brief A library handler threw something that was not a refusal (Layer 4a).
     * @note The two arguments are the qualified Callable name and the
     *       exception itself.  The Call has already been completed as
     *       Error NoImplementation with the exception's Message, so
     *       Flow has heard; this event is for the host's log -- the
     *       Unity host writes it to the Console with Debug.LogError,
     *       because this shim has no UnityEngine reference and no
     *       Console of its own.  A deliberate FlowLibraryException
     *       refusal never raises it.  A subscriber that throws is
     *       caught and dropped: reporting a fault must not become one,
     *       and nothing thrown here may cross into the DLL.
     */
    public event Action<string, Exception> LibraryHandlerError;

    /**
     * @brief The last non-refusal exception a library handler threw, or null.
     * @note Kept beside LibraryHandlerError for a host with no
     *       subscriber, and for a test that wants the fault in words
     *       after the Step that contained it.  A later fault replaces
     *       it; a deliberate FlowLibraryException refusal does not.
     */
    public Exception LastLibraryException { get; private set; }

    IntPtr _Runtime;
    GCHandle _SelfHandle;
    readonly Dictionary<string, FlowNativeCallable> _Handlers =
        new Dictionary<string, FlowNativeCallable>();
    readonly Dictionary<string, LibraryHandler> _LibraryHandlers =
        new Dictionary<string, LibraryHandler>();
    readonly Queue<FlowEvent> _Delivered = new Queue<FlowEvent>();
    bool _Dispatching;
    bool _Disposed;
    Exception _CallbackError;

    const int ErrorBufferBytes = 4096;
    const int FirstNameBufferBytes = 256;
    const int FirstParamRoom = 16;
    const int LargestNameBufferBytes = 1024 * 1024;

    /**
     * @brief Make a Flow instance.
     * @note This first call is also the DLL load test: a missing or
     *       unloadable RiverFlowControl.dll throws DllNotFoundException
     *       here, and a DLL with no FDL_ exports throws
     *       EntryPointNotFoundException.  Both are worth catching and
     *       logging in words, as the test script does.
     */
    public RiverFlowFdl()
    {
        CheckAbi();
        _Runtime = FDL_Create();
        if (_Runtime == IntPtr.Zero)
            throw new InvalidOperationException("FDL_Create returned nothing: the DLL ran out of memory.");
        // Strong handle, handed to the DLL as the Callable user pointer.
        // It roots this object until Dispose, which is the point: a
        // native callback must never find its instance collected.
        _SelfHandle = GCHandle.Alloc(this);
    }

    /**
     * @brief Refuse a DLL or a layout this shim was not built for.
     * @note FDL_AbiVersion first, before any struct crosses: an old
     *       Layer 1 DLL has no such export, so EntryPointNotFoundException
     *       here is itself the mismatch, said in words by the caller.
     *       Then this side's own sizes and offsets, the mirror of the
     *       C++ static_asserts, so a packing surprise stops at start-up
     *       instead of corrupting a session.
     */
    static void CheckAbi()
    {
        int Found = FDL_AbiVersion();
        if (Found != ExpectedAbiVersion)
            throw new InvalidOperationException(
                "RiverFlowControl.dll speaks FDL ABI " + Found + " and this shim speaks ABI " +
                ExpectedAbiVersion + ". Replace the DLL and RiverFlowFdl.cs together; they are one contract.");
        if (Marshal.SizeOf(typeof(NativeValue)) != 64 || Marshal.SizeOf(typeof(NativeNamedValue)) != 72 ||
            Marshal.OffsetOf(typeof(NativeValue), "Data").ToInt64() != 32 ||
            Marshal.OffsetOf(typeof(NativeValue), "Length").ToInt64() != 40 ||
            Marshal.OffsetOf(typeof(NativeValue), "TypeName").ToInt64() != 48 ||
            Marshal.OffsetOf(typeof(NativeValue), "Aux").ToInt64() != 56 ||
            Marshal.OffsetOf(typeof(NativeNamedValue), "Value").ToInt64() != 8)
            throw new InvalidOperationException(
                "The FDL value layout on this platform is not the 64-byte ABI 4 layout. Nothing was called.");
    }

    /** @brief True after Dispose. */
    public bool IsDisposed { get { return _Disposed; } }

    /** @brief The Flow clock in seconds.  Only Step moves it. */
    public double Clock { get { CheckAlive(); return FDL_Clock(_Runtime); } }

    /**
     * @brief How many delivered Events are still waiting.
     * @note The DLL's queue plus any already copied into C# and not yet
     *       polled.  With an OnEvent subscriber this reads 0 after a Step.
     */
    public int PendingEvents
    {
        get { CheckAlive(); return FDL_PendingEvents(_Runtime) + _Delivered.Count; }
    }

    /**
     * @brief Load one Flow file from its text, all or nothing.
     * @param Text The whole file.  Encoded to UTF-8 here.
     * @param UniqueID The developer-created name of this part, shown in errors; loading the same UniqueID again replaces that part.
     * @return True loaded; false refused, with LastError saying why and on
     *         which line.  A refused file brings nothing into scope and
     *         leaves what was loaded before it in place.  Load runs no
     *         statements: AutoStart Tasks run on the first Step.
     */
    public bool LoadText(string FlowText, string UniqueID, out int WarningCount)
    {
        CheckAlive();
        if (FlowText == null)
            throw new ArgumentNullException("FlowText");
        return FDL_LoadText(_Runtime, Utf8(FlowText),
            UniqueID == null ? null : Utf8(UniqueID), out WarningCount) == 1;
    }

    /**
     * @brief Load one Flow file from a path, all or nothing.
     * @param Path The file path.  Encoded to UTF-8 here.
     * @return As LoadText.
     */
    public bool LoadFile(string Path, out int WarningCount)
    {
        CheckAlive();
        if (Path == null)
            throw new ArgumentNullException("Path");
        return FDL_LoadFile(_Runtime, Utf8(Path), out WarningCount) == 1;
    }

    /**
     * @brief Load one Flow file from its text, beside what is loaded (2c).
     * @param Text The whole file.  Encoded to UTF-8 here.
     * @param UniqueID The developer-created name of this part, shown in errors; loading the same UniqueID again replaces that part.

     * @return True loaded; false refused, with LastError saying why.
     * A refused file brings nothing into scope and leaves what was
     * loaded before it in place.  Loading a Global part whose id is
     * already loaded replaces it, unless another part still uses it;
     * loading a file with a Local half replaces the resident Local part.
     */
    public bool LoadTextAs(string FlowText, string UniqueID, out int WarningCount)
    {
        CheckAlive();
        if (FlowText == null)
            throw new ArgumentNullException("FlowText");
        return FDL_LoadTextAs(_Runtime, Utf8(FlowText),
            UniqueID == null ? null : Utf8(UniqueID), out WarningCount) == 1;
    }

    /**
     * @brief Load one Flow file from a path, beside what is loaded (2c).
     * @param Path The file path.  Encoded to UTF-8 here.
     * @param UniqueID The developer-created name of this part, or null/empty for Path.
     * @return As LoadTextAs.
     */
    public bool LoadFileAs(string Path, string UniqueID, out int WarningCount)
    {
        CheckAlive();
        if (Path == null)
            throw new ArgumentNullException("Path");
        return FDL_LoadFileAs(_Runtime, Utf8(Path),
            UniqueID == null ? null : Utf8(UniqueID), out WarningCount) == 1;
    }

    /**
     * @brief Take one Global part out of scope (2c).
     * @param UniqueID The name it was loaded with.
     * @return True gone; false refused, with LastError saying why (no
     * such part, another part still uses it, or a Task of another part
     * is still inside its code or waiting on it).  Its Tasks stop, its
     * sticky Events reset, its variables go.
     */
    public bool UnloadGlobal(string UniqueID)
    {
        CheckAlive();
        if (UniqueID == null)
            throw new ArgumentNullException("UniqueID");
        return FDL_UnloadGlobal(_Runtime, Utf8(UniqueID)) == 1;
    }

    /**
     * @brief Take the Local part out of scope (2c).
     * @return True gone; false refused, with LastError saying why (no
     * Local part is loaded).  Its Tasks stop, its sticky Events reset,
     * its variables go.
     */
    public bool UnloadLocal()
    {
        CheckAlive();
        return FDL_UnloadLocal(_Runtime) == 1;
    }

    /**
     * @brief Name one file's text for <Include> to find (2c).
     * @param Name The name an <Include File="..."> gives, as written.
     * @param Text The file's whole text, UTF-8.
     * @return True stored; false refused, with LastError saying why (an
     * empty name).  AddSource is searched before the disk, so a named
     * file always wins over a disk file of the same name.  Re-adding a
     * name replaces its text for the next load.
     */
    public bool AddSource(string Name, string Text)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        if (Text == null)
            throw new ArgumentNullException("Text");
        return FDL_AddSource(_Runtime, Utf8(Name), Utf8(Text)) == 1;
    }

    /** @brief Forget every AddSource file (2c). */
    public void ClearSources()
    {
        CheckAlive();
        FDL_ClearSources(_Runtime);
    }

    /**
     * @brief Add one directory to the disk search for <Include> (2c).
     * @param Path The directory, as the application gives it.
     * @return True stored; false refused, with LastError saying why (an
     * empty path).  Searched after the including file's own directory,
     * in the order added, first match wins.
     */
    public bool AddIncludeDirectory(string Path)
    {
        CheckAlive();
        if (Path == null)
            throw new ArgumentNullException("Path");
        return FDL_AddIncludeDirectory(_Runtime, Utf8(Path)) == 1;
    }

    /** @brief Forget every include directory (2c). */
    public void ClearIncludeDirectories()
    {
        CheckAlive();
        FDL_ClearIncludeDirectories(_Runtime);
    }

    /**
     * @brief Name the directory and application the Persist values live under (2c).
     * @param Directory The directory holding User.xml.  The caller passes
     *       its persistent data path; the directory is created if needed.
     * @param GameName The application name, written into the file so one
     *       store is never read as another application's.
     * @return 1 the store loaded, or there was none yet (a fresh first
     *       run); 0 a file was there but could not be used (wrong game,
     *       corrupt, or stale), so this run starts on Defaults and the
     *       file was set aside as User.xml.bad; -1 a bad call, with
     *       LastError saying why.  Call before loading.
     */
    public int SetPersistStore(string Directory, string GameName)
    {
        CheckAlive();
        if (Directory == null)
            throw new ArgumentNullException("Directory");
        if (GameName == null)
            throw new ArgumentNullException("GameName");
        return FDL_SetPersistStore(_Runtime, Utf8(Directory), Utf8(GameName));
    }

    /**
     * @brief Wait until every Persist value written so far is on disk (2c).
     * @return True saved, or no store was named; false the save failed,
     *       with LastError saying where.  Dispose calls this before it
     *       destroys the instance, so a normal end of play saves.
     */
    public bool FlushPersist()
    {
        CheckAlive();
        return FDL_FlushPersist(_Runtime) == 1;
    }

    /**
     * @brief Where the Persist values live (2c).
     * @return The store path (the directory plus User.xml), or "" when no
     *       store was named.
     */
    public string PersistStorePath()
    {
        CheckAlive();
        byte[] Buffer = new byte[4096];
        return FDL_PersistStorePath(_Runtime, Buffer, Buffer.Length) == 1 ? FromUtf8Buffer(Buffer) : "";
    }

    /**
     * @brief Tell Flow what system it is running on (2c, Section 29).
     * @param OS One of the FlowOSKind members.
     *       Android, IOS, Other.
     * @param Engine The engine, bare name only: None, Unreal, Unity,
     *       Godot, Other.  The version is separate, in Version.
     * @param EngineVersion The engine version as a string, for example
     *       "6000.6.3f1"; empty when Engine is None.
     * @return True applied; false refused, with LastError saying why (a
     *       name that is not a member).  Nothing is half-applied: both
     *       names are checked before either is written.  Callable before
     *       or after loading, and more than once.  Flow can read the
     *       values as Flow.System.OS, Flow.System.Engine, and
     *       Flow.System.EngineVersion; Flow can never set them.
     */
    public bool SetSystemInfo(FlowOSKind OS, FlowEngineKind Engine, string EngineVersion)
    {
        CheckAlive();
        return FDL_SetSystemInfo(_Runtime, (int)OS, (int)Engine,
            EngineVersion == null ? null : Utf8(EngineVersion)) == 1;
    }

    /**
     * @brief Supply one Base entry's catalog locally (Section 17.7, 7a).
     * @param BaseName The <Base> Name.
     * @param Engine The entry's EngineKind member ("Unity", "Unreal",
     *        "Godot", "Other"), or "" / null for the fallback entry.
     * @param Text The catalog XML: Chunks, each with Prefix,
     *        Dependencies and Containers (Location, Size, Digest,
     *        Engine), as a GameConfiguration Chunks element holds them.
     * @return True stored; false refused, with LastError saying why
     *         (a bad catalog, a name that is no EngineKind member).
     *         Callable before or after loading.  Slice 7a fetches
     *         nothing: a later slice downloads the Base's Catalog
     *         file and supplies its text here.
     */
    public bool SetDownloadCatalog(string BaseName, string Engine, string Text)
    {
        CheckAlive();
        if (BaseName == null)
            throw new ArgumentNullException("BaseName");
        if (Text == null)
            throw new ArgumentNullException("Text");
        return FDL_SetDownloadCatalog(_Runtime, Utf8(BaseName),
            Utf8(Engine ?? ""), Utf8(Text)) == 1;
    }

    /**
     * @brief Name the download cache (Section 17.7, slice 7a).
     * @param Directory The cache directory, made when absent.  A
     *        container's cache path is Directory joined with its
     *        Location.  The caller passes a subfolder of its
     *        persistent data path.
     * @param SizeBytes The cache size budget; 0 for no budget named.
     *        Slice 7a stores it and evicts nothing.
     * @return True named; false refused, with LastError saying why.
     *         Callable before or after loading.
     */
    public bool SetDownloadCache(string Directory, ulong SizeBytes)
    {
        CheckAlive();
        if (Directory == null)
            throw new ArgumentNullException("Directory");
        return FDL_SetDownloadCache(_Runtime, Utf8(Directory), SizeBytes) == 1;
    }

    /** @brief Name the download cache with no size budget stated (7a). */
    public bool SetDownloadCache(string Directory)
    {
        return SetDownloadCache(Directory, 0);
    }

    /**
     * @brief How many queued prefetches one Step answers (Section 17.7).
     * @param Limit At least 1; the default is 2.  A needed Load is
     *        never held by it: it promotes its Loadable and answers
     *        at once.
     * @return True set; false refused, with LastError saying why.
     */
    public bool SetPrefetchLimit(int Limit)
    {
        CheckAlive();
        return FDL_SetPrefetchLimit(_Runtime, Limit) == 1;
    }

    /** @brief The prefetch limit now in force (Section 17.7). */
    public int PrefetchLimit
    {
        get { CheckAlive(); return FDL_PrefetchLimit(_Runtime); }
    }

    /**
     * @brief Headers sent to one download host (Section 17.7, slice 7b).
     * @param ServerHostName The download server host name, matched case-insensitively.
     * @param Headers "Name: Value" lines, newline-separated; empty
     *        clears the host's headers.  Credentials ride here, never
     *        the Flow file, and never follow a redirect to another host.
     * @return True set; false refused, with LastError saying why.
     */
    public bool SetDownloadHostHeaders(string ServerHostName, string Headers)
    {
        CheckAlive();
        if (ServerHostName == null)
            throw new ArgumentNullException("ServerHostName");
        if (Headers == null)
            throw new ArgumentNullException("Headers");
        return FDL_SetDownloadHostHeaders(_Runtime, Utf8(ServerHostName), Utf8(Headers)) == 1;
    }

    /**
     * @brief Allow http to 127.0.0.1/localhost, for tests (slice 7b).
     * @param Allow True only in a test, so a local test server can
     *        serve the catalog and containers.  A Base is https; this
     *        never allows http off the loopback.
     * @return True set.
     */
    public bool SetDownloadAllowHttpForTest(bool Allow)
    {
        CheckAlive();
        return FDL_SetDownloadAllowHttpForTest(_Runtime, Allow ? 1 : 0) == 1;
    }

    /** @brief Bytes the download cache holds now (Section 17.7, 7b). */
    public ulong DownloadCacheBytes
    {
        get { CheckAlive(); return FDL_DownloadCacheBytes(_Runtime); }
    }

    /**
     * @brief Offload downloads to dtspcd when one is present (7c).
     * @note Returns at once: discovery and connection run on a
     *       background thread, and no Step ever blocks on dtspcd --
     *       the old client's 15-second startup freeze on a stale
     *       session file cannot come back.  With offload off, or no
     *       daemon reachable, Flow downloads itself exactly as in
     *       7b.  A daemon killed or failing mid-download falls back
     *       to direct download of the same container, resuming from
     *       the partial file it left, and a handed-over container
     *       is re-verified (size and digest) before Downloaded ever
     *       fires.  A container whose effective headers are
     *       non-empty always downloads in Flow: credentials do not
     *       cross to dtspcd in 7c.  Jobs queued while the first
     *       discovery is still looking are held up to GraceMs, then
     *       offload or download direct.  The daemon must download
     *       into the very cache SetDownloadCache named; one writing
     *       elsewhere is not offloaded to, and DtspcdStatus says so.
     * @param Enabled True to offload when a daemon is present.
     * @param SessionFile The daemon session file to read as a
     *        bootstrap hint, or null/"" for the default location.
     *        The hint is proved by liveness before it is trusted.
     * @param Host A daemon host to connect to directly, or
     *        null/"" to discover.  A host needs CommandPort beside it.
     * @param CommandPort The daemon command port, or 0 to discover.
     * @param Token The session token, or null/"" to take it from
     *        the session file.  It never crosses the wire: only a
     *        proof made from it and the daemon's nonce does.
     * @param PairingCode A one-time code the daemon shows, or
     *        null/"" for none.  Used only when no token is held;
     *        the issued token comes back in DtspcdStatus.
     * @param DiscoveryPort The UDP discovery port, or 0 for 6112.
     * @param GraceMs How long a job waits for first discovery
     *        before downloading direct; 0 never holds.  1000 is
     *        the standing choice.
     * @return True taken; false refused, with LastError saying why.
     */
    public bool SetDtspcdOffload(bool Enabled, string SessionFile, string Host,
        int CommandPort, string Token, string PairingCode, int DiscoveryPort,
        int GraceMs)
    {
        CheckAlive();
        return FDL_SetDtspcdOffload(_Runtime, Enabled ? 1 : 0,
            string.IsNullOrEmpty(SessionFile) ? null : Utf8(SessionFile),
            string.IsNullOrEmpty(Host) ? null : Utf8(Host), CommandPort,
            string.IsNullOrEmpty(Token) ? null : Utf8(Token),
            string.IsNullOrEmpty(PairingCode) ? null : Utf8(PairingCode),
            DiscoveryPort, GraceMs) == 1;
    }

    /**
     * @brief Offload to a discovered dtspcd, the standing shape (7c).
     * @param Enabled True to offload when a daemon is present.
     * @return True taken; false refused, with LastError saying why.
     *         Discovery reads the default session file, then queries
     *         the discovery group; the grace is 1000 ms.
     */
    public bool SetDtspcdOffload(bool Enabled)
    {
        return SetDtspcdOffload(Enabled, null, null, 0, null, null, 0, 1000);
    }

    /**
     * @brief Offload to dtspcd, pinning a LAN daemon by fingerprint (7e).
     * @note The SetDtspcdOffload call plus the certificate
     *       fingerprint the daemon operator showed beside the
     *       pairing code.  A daemon on another machine (LAN) is
     *       used only over TLS whose certificate matches this
     *       fingerprint, checked before the pairing code or the
     *       token proof is sent, so a wrong fingerprint sends
     *       nothing secret and does not consume the code.  Its
     *       containers then transfer over that TLS into this
     *       Flow's own cache, resumable and verified by size and
     *       sha256, instead of through a shared cache folder.
     *       Loopback needs no fingerprint and stays plain, exactly
     *       as slice 7c.  With no fingerprint, a LAN daemon is
     *       refused and Flow downloads directly; DtspcdStatus
     *       says so in words.  After pairing, store
     *       DtspcdStatus.IssuedToken together with this fingerprint
     *       in the application's protected storage and pass both
     *       back on later runs; the code is single-use.
     * @param Fingerprint 64 hex digits, colons/spaces optional,
     *        or null/"" for loopback only.
     * @return True taken; false refused, with LastError saying why
     *         (a fingerprint that is not 64 hex digits is refused
     *         here, before anything connects).
     */
    public bool SetDtspcdOffload(bool Enabled, string SessionFile, string Host,
        int CommandPort, string Token, string PairingCode, string Fingerprint,
        int DiscoveryPort, int GraceMs)
    {
        CheckAlive();
        return FDL_SetDtspcdOffloadTls(_Runtime, Enabled ? 1 : 0,
            string.IsNullOrEmpty(SessionFile) ? null : Utf8(SessionFile),
            string.IsNullOrEmpty(Host) ? null : Utf8(Host), CommandPort,
            string.IsNullOrEmpty(Token) ? null : Utf8(Token),
            string.IsNullOrEmpty(PairingCode) ? null : Utf8(PairingCode),
            string.IsNullOrEmpty(Fingerprint) ? null : Utf8(Fingerprint),
            DiscoveryPort, GraceMs) == 1;
    }

    /**
     * @brief The pinned fingerprint of the live TLS connection (7e).
     * @return 64 lowercase hex digits, or "" when not connected
     *         over TLS (loopback, discovering, or off).
     */
    public string DtspcdFingerprint
    {
        get
        {
            CheckAlive();
            return FromUtf8Pointer(FDL_DtspcdFingerprint(_Runtime), -1) ?? "";
        }
    }

    /**
     * @brief A fingerprint as the DLL holds it, or "" if it is not one.
     * @note For a pairing screen: the operator's fingerprint may
     *       be pasted with colons, spaces, or capitals; this
     *       answers the 64 lowercase hex digits, and "" for
     *       anything else, so the screen can refuse before the
     *       pairing code is spent.  Same rule as the DLL's.
     * @param Text What the person typed or pasted, or null.
     * @return The normalized fingerprint, or "".
     */
    public static string NormalizeDtspcdFingerprint(string Text)
    {
        if (Text == null)
            return "";
        System.Text.StringBuilder Made = new System.Text.StringBuilder(64);
        foreach (char One in Text)
        {
            if (One == ':' || One == ' ' || One == '\t' || One == '\r'
                    || One == '\n' || One == '-')
                continue;
            bool Hex = (One >= '0' && One <= '9')
                || (One >= 'a' && One <= 'f') || (One >= 'A' && One <= 'F');
            if (!Hex)
                return "";
            Made.Append(One >= 'A' && One <= 'F'
                ? (char)(One - 'A' + 'a') : One);
        }
        return Made.Length == 64 ? Made.ToString() : "";
    }

    /** @brief Where dtspcd offload stands, copied into C# (7c). */
    public FlowDtspcdStatus DtspcdStatus
    {
        get
        {
            CheckAlive();
            NativeDtspcdStatusInfo Native;
            FlowDtspcdStatus Made = new FlowDtspcdStatus();
            if (FDL_DtspcdStatus(_Runtime, out Native) != 1)
            {
                Made.Detail = LastErrorText();
                return Made;
            }
            Made.State = (FlowDtspcdState)Native.State;
            Made.Enabled = Native.Enabled != 0;
            Made.Connected = Native.Connected != 0;
            Made.Detail = FromUtf8Pointer(Native.Detail, -1);
            Made.Host = FromUtf8Pointer(Native.Host, -1);
            Made.CommandPort = Native.CommandPort;
            Made.Pid = Native.Pid;
            Made.Instance = FromUtf8Pointer(Native.Instance, -1);
            Made.DaemonCacheDirectory = FromUtf8Pointer(Native.DaemonCacheDirectory, -1);
            Made.IssuedToken = FromUtf8Pointer(Native.IssuedToken, -1);
            Made.Offloaded = Native.Offloaded;
            Made.Handovers = Native.Handovers;
            Made.Fallbacks = Native.Fallbacks;
            Made.InFlight = Native.InFlight;
            Made.DaemonRunning = Native.DaemonRunning;
            Made.DaemonCacheBytes = Native.DaemonCacheBytes;
            Made.Tls = Native.Tls != 0;
            Made.Fingerprint = Made.Tls
                ? (FromUtf8Pointer(FDL_DtspcdFingerprint(_Runtime), -1) ?? "")
                : "";
            return Made;
        }
    }

    /**
     * @brief Queue one Loadable's containers for download (Section 17.7).
     * @param Name The <Loadable> Name.  An ordinary (non-download)
     *        Loadable answers true and queues nothing.
     * @return True queued; false refused, with LastError saying why
     *        (no such Loadable).  Downloaded:{Name} or Error fires
     *        in a later Step; nothing is loaded into the
     *        application, and DownloadProgress:{Name} reports
     *        Received and Total on the way.
     */
    public bool Prefetch(string Name, string Headers)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        return FDL_Prefetch(_Runtime, Utf8(Name), Headers == null ? null : Utf8(Headers)) == 1;
    }

    /**
     * @brief Queue one LoadGroup's members for prefetch (Section 17.7).
     * @param Name The <LoadGroup> Name.
     * @return True queued; false refused, with LastError saying why.
     */
    public bool PrefetchGroup(string Name, string Headers)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        return FDL_PrefetchGroup(_Runtime, Utf8(Name), Headers == null ? null : Utf8(Headers)) == 1;
    }

    /**
     * @brief Load one Loadable from the application (Sections 17.6, 17.7).
     * @param Name The <Loadable> Name.
     * @param Activate Passed to Flow.Resources.Load as Activate.
     * @return True taken; false refused, with LastError saying why
     *         (no such Loadable).  A download Loadable is verified
     *         whole in the cache first and Downloaded:{Name} queues
     *         before the dispatch; a failure queues Error
     *         (DownloadFailed, IntegrityFailed, LoadFailed or
     *         NoValue) and dispatches nothing.
     */
    public bool LoadResource(string Name, bool Activate, string Headers)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        return FDL_LoadResource(_Runtime, Utf8(Name), Activate ? 1 : 0,
            Headers == null ? null : Utf8(Headers)) == 1;
    }

    /** @brief Load one Loadable, activated (Sections 17.6, 17.7). */
    public bool LoadResource(string Name)
    {
        return LoadResource(Name, true, null);
    }

    /**
     * @brief Unload one Loadable from the application (Sections 17.6, 17.7).
     * @param Name The <Loadable> Name.
     * @return True taken; false refused, with LastError saying why.
     *         AllowUnMount="false" never unloads: no dispatch, no
     *         Unloaded:{Name}.  A queued prefetch of it is cancelled.
     */
    public bool UnloadResource(string Name)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        return FDL_UnloadResource(_Runtime, Utf8(Name)) == 1;
    }

    /**
     * @brief Request a resource by Loadable name or asset path (17.7).
     * @param NameOrPath A <Loadable> Name, or a download Loadable's
     *        asset path with its leading slash insignificant.
     * @return True taken, loaded with Activate; false refused, with
     *         LastError saying why.
     */
    public bool RequestResource(string NameOrPath, string Headers)
    {
        CheckAlive();
        if (NameOrPath == null)
            throw new ArgumentNullException("NameOrPath");
        return FDL_RequestResource(_Runtime, Utf8(NameOrPath),
            Headers == null ? null : Utf8(Headers)) == 1;
    }

    /**
     * @brief How many containers one download Loadable resolves to (7a).
     * @param Name The <Loadable> Name.
     * @return The count, dependencies first; -1 refused, with
     *         LastError saying why (not a download Loadable, no Base
     *         entry applies, no catalog supplied, not in the
     *         catalog).  Asking resolves only: nothing is verified
     *         or downloaded.
     */
    public int DownloadContainerCount(string Name)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        return FDL_DownloadContainerCount(_Runtime, Utf8(Name));
    }

    /**
     * @brief One resolved container of a download Loadable (Section 17.7).
     * @param Name The <Loadable> Name.
     * @param Index 0-based, dependencies first, the matched Chunk last.
     * @param Container The container, copied into C#; its strings
     *        are this call's own, never borrowed.
     * @return True filled; false refused, with LastError saying why.
     */
    public bool DownloadContainer(string Name, int Index,
        out FlowDownloadContainer Container)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        NativeDownloadContainerInfo Native;
        int Answer = FDL_DownloadContainer(_Runtime, Utf8(Name), Index, out Native);
        Container = new FlowDownloadContainer();
        if (Answer != 1)
            return false;
        Container.Location = FromUtf8Pointer(Native.Location, -1);
        Container.CachePath = FromUtf8Pointer(Native.CachePath, -1);
        Container.Digest = FromUtf8Pointer(Native.Digest, -1);
        Container.Engine = FromUtf8Pointer(Native.Engine, -1);
        Container.ChunkId = FromUtf8Pointer(Native.ChunkId, -1);
        Container.Size = Native.Size;
        Container.HasSize = Native.HasSize != 0;
        return true;
    }

    /**
     * @brief Every container one download Loadable resolves to (7a).
     * @param Name The <Loadable> Name.
     * @return The containers, dependencies first; null refused, with
     *         LastError saying why, as DownloadContainerCount.
     */
    public FlowDownloadContainer[] DownloadContainers(string Name)
    {
        int Count = DownloadContainerCount(Name);
        if (Count < 0)
            return null;
        FlowDownloadContainer[] Made = new FlowDownloadContainer[Count];
        for (int Index = 0; Index < Count; Index++)
        {
            FlowDownloadContainer One;
            if (!DownloadContainer(Name, Index, out One))
                return null;
            Made[Index] = One;
        }
        return Made;
    }

    /**
     * @brief The last refusal, in words a world builder can act on.
     * @param Line The file line, or 0 when no line applies.
     * @return The message, or "" when there is no error to read.
     */
    public string LastError(out int Line)
    {
        CheckAlive();
        byte[] Buffer = new byte[ErrorBufferBytes];
        int Found = FDL_LastError(_Runtime, Buffer, Buffer.Length, out Line);
        return Found == 1 ? FromUtf8Buffer(Buffer) : "";
    }

    /**
     * @brief The last refusal as one log line, with its line when it has one.
     * @return For example "line 12: ..." or the bare message, or "".
     */
    public string LastErrorText()
    {
        int Line;
        string Message = LastError(out Line);
        if (Message.Length == 0)
            return "";
        return Line > 0 ? "line " + Line + ": " + Message : Message;
    }

    /**
     * @brief How many warnings the most recent load attempt produced.
     * @note 0 for every Layer 1 file.  A warning is a file that loaded
     *       with something said out loud -- a 128-bit type carried
     *       64-bit, per Doug, 2026-12-11 -- so log these after a load;
     *       a hard-coded value that does not fit is a load error instead.
     */

    /**
     * @brief One load warning, with its source file in front of it.
     * @param Index 0 to the load call's WarningCount - 1, in file order.
     * @param Line The file line, or 0.
     * @return The message, or "" when there is no such warning.
     */
    public string LoadWarning(int Index, out int Line)
    {
        CheckAlive();
        byte[] Buffer = new byte[ErrorBufferBytes];
        int Found = FDL_LoadWarning(_Runtime, Index, Buffer, Buffer.Length, out Line);
        return Found == 1 ? FromUtf8Buffer(Buffer) : "";
    }

    /**
     * @brief Every load warning as a log line, line number included.
     * @return One string per warning, empty when the load was clean.
     */
    public string[] LoadWarnings(int WarningCount)
    {
        List<string> Lines = new List<string>();
        for (int Index = 0; Index < WarningCount; Index++)
        {
            int Line;
            string Message = LoadWarning(Index, out Line);
            Lines.Add(Line > 0 ? "line " + Line + ": " + Message : Message);
        }
        return Lines.ToArray();
    }

    /**
     * @brief Advance the Flow clock and run what can run.
     * @param Seconds How far.  Zero is legal and meaningful.  Unity callers
     *        pass Time.deltaTime.
     * @return 1 every Task is waiting, ended or stopped; 2 a Task used its
     *         statement budget for this Step and keeps its place for the
     *         next one, which is what a Loop with no Wait in it does
     *         instead of hanging the game; 0 refused (negative or NaN
     *         seconds, or a Step from inside a Step), with the clock
     *         unchanged.
     * @note Delivered Events go to OnEvent before this returns, in firing
     *       order, with a native Callable's pending Events delivered just
     *       before that Callable's handler runs.  An exception thrown by
     *       a handler inside a native callback never crosses into the DLL:
     *       it is remembered and rethrown here, after the native Step has
     *       returned, with the original as the inner exception.
     */
    public int Step(double Seconds)
    {
        CheckAlive();
        int Result = FDL_Step(_Runtime, Seconds);
        DrainNativeEvents();
        if (_CallbackError != null)
        {
            Exception Caught = _CallbackError;
            _CallbackError = null;
            throw new InvalidOperationException(
                "A Flow Event or Callable handler threw inside Step: " + Caught.Message, Caught);
        }
        DispatchEvents();
        return Result;
    }

    /**
     * @brief How many statements one Task may run in one Step.
     * @param Budget The count, at least 1.  The DLL default is 10000, per
     *        Task, so one spinning Task never starves the others.
     */
    public void SetStatementBudget(int Budget)
    {
        CheckAlive();
        FDL_SetStatementBudget(_Runtime, Budget);
    }

    /**
     * @brief Fire a declared Event from the application.
     * @param Name The Event name.
     * @param Params A value for every declared Param, by name, any order.
     * @return True queued, to fire at the next Step in queue order; false
     *         refused, which does not fire it and fires Error BadEvent
     *         instead, queued the same way, with LastError saying why at
     *         once.
     */
    public bool FireEvent(string Name, params FlowNamedValue[] Params)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        List<GCHandle> Pins = new List<GCHandle>();
        try
        {
            NativeNamedValue[] Given = ToNativeParams(Params, Pins);
            return FDL_FireEvent(_Runtime, Utf8(Name), Given, Given == null ? 0 : Given.Length) == 1;
        }
        finally
        {
            Unpin(Pins);
        }
    }

    /**
     * @brief Take every Event delivered so far, oldest first.
     * @return The Events, possibly none.  For a caller with no OnEvent
     *         subscriber; with one, Step has already delivered them.
     */
    public FlowEvent[] PollEvents()
    {
        CheckAlive();
        DrainNativeEvents();
        FlowEvent[] Taken = _Delivered.ToArray();
        _Delivered.Clear();
        return Taken;
    }

    /**
     * @brief Read a variable by name, Local first, then Global.
     * @param Name The variable name, or a path into it with literal
     *        indexes: "Camp.X", "Stops[1]", "Arm.Rotation.Z",
     *        "Departure.Hour", "Stops.Count".  Computed indexes are Flow
     *        code's business; from C#, write the number you mean.
     * @return Its exact typed value; Presence Null for a declared variable
     *         holding no value, Missing for a name nothing declares.  The
     *         two are never confused.
     */
    public FlowValue GetVariable(string Name)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        NativeValue Out;
        FDL_GetVariable(_Runtime, Utf8(Name), out Out);
        // Copied at once: the DLL's text is good only until the next Get.
        FlowValue Got = FromNative(Out);
        NoteRecordMembersIn(Got);
        return Got;
    }

    /**
     * @brief Remember the member names of every Record in a value just handed out.
     * @param Value The value, whole: a Record node, a nested Record, or
     *        an Array of Records, each gets its names cached, so Field
     *        works on the value without another call.  Unknown Record
     *        names are left uncached, and Field says so in words.
     */
    void NoteRecordMembersIn(FlowValue Value)
    {
        if (Value.Type == FlowType.Record && !string.IsNullOrEmpty(Value.TypeName))
            RecordMemberNames(Value.TypeName);
        if (Value.Items != null)
            foreach (FlowValue Child in Value.Items)
                NoteRecordMembersIn(Child);
    }

    /**
     * @brief Give a variable a new value, as a Set statement would.
     * @param Name The variable name or a literal-index path into it, as
     *        GetVariable takes, Local first, then Global.
     * @param Value The typed value, a whole compound or Array included.  FlowValue.NullValue() removes the
     *        variable, subject to NonNull.  A numeric value of another
     *        numeric type is converted with the checked rules Flow code
     *        gets, so a UInt32 that fits an Int32 is taken and one that
     *        does not is refused; a floating-point value never fits an
     *        integer.
     * @return True taken; false refused, changing nothing, with LastError
     *         saying why.  The value changes at once, so a Get sees it;
     *         its VariableChanged Event, or the Error OutOfRange for a
     *         value outside the declared range, is queued to the next Step
     *         because the application caused it.
     */
    public bool SetVariable(string Name, FlowValue Value)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        List<GCHandle> Pins = new List<GCHandle>();
        try
        {
            NativeValue Given = ToNative(Value, Pins);
            return FDL_SetVariable(_Runtime, Utf8(Name), ref Given) == 1;
        }
        finally
        {
            Unpin(Pins);
        }
    }

    /**
     * @brief The other spelling of a Global Callable's name, or null.
     * @param Name "Report" or "Global.Report".
     * @return "Global.Report" for the bare spelling, "Report" for
     *         the qualified one, null for any other dotted name:
     *         Ship.Report is Ship's own and has no other spelling.
     * @note The Global part is also the reserved Global namespace
     *       (Doug, 2026-12-20), so a Callable declared directly in
     *       Global is Global.<Name>, the DLL delivers that
     *       canonical name to the trampoline, and a handler
     *       registered under the old bare spelling still answers
     *       it.  The registry here must meet the two spellings or
     *       the delivered call finds no handler and is dropped.
     */
    static string GlobalAliasOf(string Name)
    {
        if (Name == null || Name.Length == 0)
            return null;
        if (Name.StartsWith("Global.", StringComparison.Ordinal))
        {
            string Rest = Name.Substring("Global.".Length);
            return Rest.Length > 0 && Rest.IndexOf('.') < 0 ? Rest : null;
        }
        return Name.IndexOf('.') < 0 ? "Global." + Name : null;
    }

    /**
     * @brief Supply the native function for a body-less Callable.
     * @param Name The Callable's Name.  Before or after loading, either
     *        works, as long as it is before the Call runs.  A Global
     *        Callable may be named bare ("Report") or canonical
     *        ("Global.Report"); both spellings register the same
     *        handler, and the handler is called with the canonical
     *        name the DLL delivers.
     * @param Handler The handler, or null to unregister.  Kept referenced
     *        here for as long as it is registered, so it cannot be
     *        collected out from under the DLL.  Unregistering by
     *        either spelling removes both.
     * @return True registered.  A Call with no function provided does
     *         nothing and fires Error NoImplementation; it is not a load
     *         error, so a file loads before its natives exist.
     */
    public bool RegisterCallable(string Name, FlowNativeCallable Handler)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        string Alias = GlobalAliasOf(Name);
        if (Handler == null)
        {
            _Handlers.Remove(Name);
            if (Alias != null)
                _Handlers.Remove(Alias);
            return FDL_RegisterCallable(_Runtime, Utf8(Name), null, IntPtr.Zero) == 1;
        }
        if (Alias != null)
            _Handlers.Remove(Alias);
        _Handlers[Name] = Handler;
        return FDL_RegisterCallable(_Runtime, Utf8(Name), Trampoline,
            GCHandle.ToIntPtr(_SelfHandle)) == 1;
    }

    /**
     * @brief Supply the host function for one library's Callables (Layer 4a).
     * @param Library The canonical library name, "Flow.Place" or
     *        "Flow.Resources": the name a Require gives, never an As
     *        alias, because the DLL hands the handler qualified names
     *        ("Flow.Place.SetPosition") whatever alias the file used.
     * @param Handler The handler for every Callable of that library, or
     *        null to unregister.  Kept referenced here for as long as
     *        it is registered, so it cannot be collected out from
     *        under the DLL.  Registering again replaces the handler.
     * @return True registered.  False refused, with LastError saying
     *         why (a library name the DLL does not declare).  A Call
     *         into a library with no handler completes as Error
     *         NoImplementation and the Task continues; it is not a
     *         load error, so a file loads before its host exists.
     * @note Before or after loading, either works, as long as it is
     *       before the Call runs.  Unregistering while a Call is
     *       pending does not answer that Call: the host that took it
     *       still owes its Complete, or the Task waits.
     */
    public bool RegisterLibraryHandler(string Library, LibraryHandler Handler)
    {
        CheckAlive();
        if (Library == null)
            throw new ArgumentNullException("Library");
        if (Handler == null)
        {
            _LibraryHandlers.Remove(Library);
            return FDL_RegisterLibraryHandler(_Runtime, Utf8(Library), null, IntPtr.Zero) == 1;
        }
        _LibraryHandlers[Library] = Handler;
        return FDL_RegisterLibraryHandler(_Runtime, Utf8(Library), LibraryTrampoline,
            GCHandle.ToIntPtr(_SelfHandle)) == 1;
    }

    /**
     * @brief Answer one pending library Call by its number (Layer 4a).
     * @param CallId The number the LibraryCall carried.
     * @param Ok True done; false refused with ErrorKind and Message.
     * @param ErrorKind The Error Kind name when Ok is false.
     * @param Message What happened, in words; may be empty on success.
     * @return True the DLL took the completion and the suspended Task
     *         resumes at the next Step; false the DLL no longer holds
     *         that call (stopped, unloaded, or already answered) and
     *         the completion was dropped without an Error.
     * @note LibraryCall.Complete is the way a host answers: it knows
     *       its own number and is one-shot.  This raw form exists for
     *       the trampoline's refusal path and for a host that kept
     *       only the number; calling it twice for one call answers
     *       false the second time and changes nothing.
     */
    public bool CompleteCall(ulong CallId, bool Ok, string ErrorKind, string Message)
    {
        CheckAlive();
        return FDL_CompleteCall(_Runtime, CallId, Ok ? 1 : 0,
            Utf8(ErrorKind ?? ""), Utf8(Message ?? "")) == 1;
    }

    /**
     * @brief Hand one running library Call its result value, by number.
     * @param CallId The number the LibraryCall carried.
     * @param Value The typed value, a whole compound or Array
     *        included, marshalled exactly as a SetVariable value is:
     *        the DLL copies it before this returns, so the caller
     *        keeps nothing pinned past the call.
     * @return True the DLL took the value for that call; false
     *         refused -- no such call running, or a call that returns
     *         no value -- with LastError saying why, and nothing
     *         handed over.
     * @note LibraryCall.SetResult is the way a host answers: it knows
     *       its own number and is one-shot.  This raw form exists
     *       beside CompleteCall for a host that kept only the number.
     *       Either way it belongs inside the handler, before the
     *       handler returns true: the DLL dispatches a
     *       value-returning call synchronously and reads the result
     *       as the handler returns, so a result set frames later
     *       answers a call nobody is waiting on.
     */
    public bool SetCallResult(ulong CallId, FlowValue Value)
    {
        CheckAlive();
        List<GCHandle> Pins = new List<GCHandle>();
        try
        {
            NativeValue Given = ToNative(Value, Pins);
            return FDL_SetCallResult(_Runtime, CallId, ref Given) == 1;
        }
        finally
        {
            Unpin(Pins);
        }
    }

    /**
     * @brief Fire a declared library Event from the host (Layer 4a).
     * @param Name The qualified Event name, for example
     *        "Flow.Place.Moved".
     * @param Params A value for every declared Param, by name, any order.
     * @return True queued, to fire at the next Step in queue order,
     *         delivered to waiting Tasks and to OnEvent alike; false
     *         refused -- no such library Event, or Params that do not
     *         match its declaration -- with LastError saying why, and
     *         nothing queued.
     * @note Order against a completion is the host's to make and is
     *       preserved: fire the Event first, then Complete the Call,
     *       and Flow hears the Event before the Task that waited on
     *       the Call resumes, both at the next Step.  Allowed inside
     *       a library handler, and from the host's frame update
     *       between Steps; never from another thread.
     */
    public bool FireLibraryEvent(string Name, params FlowNamedValue[] Params)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        List<GCHandle> Pins = new List<GCHandle>();
        try
        {
            NativeNamedValue[] Given = ToNativeParams(Params, Pins);
            return FDL_FireLibraryEvent(_Runtime, Utf8(Name), Given,
                Given == null ? 0 : Given.Length) == 1;
        }
        finally
        {
            Unpin(Pins);
        }
    }

    /**
     * @brief The wall clock Flow's now reads.
     * @param IsoUtc As "2026-12-11T13:45:00.123Z", or null or empty for
     *        the operating system's UTC clock, which is the default.
     *        Distinct from the Step clock on purpose: Step never moves
     *        this one, so a game may run its own calendar, and a test may
     *        fix now and tell the same story twice.  Set it before
     *        loading a file whose Default is now.
     * @return True taken; false refused, with LastError saying why.
     */
    public bool SetWallClockUtc(string IsoUtc)
    {
        CheckAlive();
        return FDL_SetWallClockUtc(_Runtime, string.IsNullOrEmpty(IsoUtc) ? null : Utf8(IsoUtc)) == 1;
    }

    /**
     * @brief Seed RandomSeconds (Layer 2b, additive).
     * @param Seed Any 64-bit seed, 0 included.
     * @return True taken.
     * @note Per instance, and loading a file does not reseed.  Unseeded,
     *        the first draw seeds from the operating system.  The DLL's
     *        generator is its own integer work, never a C library's
     *        distribution, so one seed gives one sequence under MinGW
     *        and MSVC alike: a test may seed it and tell the same story
     *        twice.  A testing promise only, never a networking one.
     */
    public bool SetRandomSeed(ulong Seed)
    {
        CheckAlive();
        return FDL_SetRandomSeed(_Runtime, Seed) == 1;
    }

    /**
     * @brief Create one Object Record instance (Layer 3a, Section 16).
     * @param RecordName The Record, as declared (an Object Record).
     * @param Key The instance key, chosen by the caller: the per-creator
     *        instance number, Creator being Self, so the Flow spelling
     *        is Record[Key].  The key is the handle, and it never
     *        changes, not even when ownership transfers.
     * @return True created; false refused, with LastError saying why (no
     *         such Record, not an Object Record, or the key already
     *         exists).  Client instances are never created here: one
     *         exists per participant, keyed by client-id.
     */
    public bool CreateInstance(string RecordName, ulong Key, string Constructor)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_CreateInstance(_Runtime, Utf8(RecordName), Key,
            Constructor == null ? null : Utf8(Constructor)) == 1;
    }

    /**
     * @brief Destroy one Object Record instance (Layer 3a, Section 16).
     * @param RecordName The Record, as declared.
     * @param Key The instance key, as created.
     * @return True destroyed; false refused, with LastError saying why
     *         (no such Record or instance).  A name that used the
     *         instance afterwards fires Error NoValue in Flow, and
     *         IsDefined on it answers false without an Error.
     */
    public bool DestroyInstance(string RecordName, ulong Key, string Destructor)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_DestroyInstance(_Runtime, Utf8(RecordName), Key,
            Destructor == null ? null : Utf8(Destructor)) == 1;
    }

    /**
     * @brief Destroy one Object instance by pair (Layer 6b).
     * @param RecordName The Record. @param Creator The pair.
     * @param Instance The pair.
     * @return True destroyed; in a live session it tombstones.
     */
    public bool DestroyInstancePair(string RecordName, ulong Creator, ulong Instance)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_DestroyInstancePair(_Runtime, Utf8(RecordName), Creator, Instance) == 1;
    }

    /**
     * @brief Every instance key one Record has (Layer 3a, Section 16).
     * @param RecordName The Record, as declared.
     * @return The keys, in creation order; null when there is no such
     *         Record, with LastError saying so.  For a Client Record the
     *         keys are the participant client-ids; for a Host Record the
     *         one key is 0.
     */
    public ulong[] ListInstances(string RecordName)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        int Room = 16;
        while (true)
        {
            ulong[] Keys = new ulong[Room];
            int Count;
            int Result = FDL_ListInstances(_Runtime, Utf8(RecordName), Keys, Keys.Length, out Count);
            if (Result == 1)
            {
                if (Count < Keys.Length)
                    Array.Resize(ref Keys, Count);
                return Keys;
            }
            if (Result == -2)
            {
                Room = Count > Room ? Count : Room * 2;
                continue;
            }
            return null;
        }
    }

    /**
     * @brief How many instances one Record has (Layer 3a, Section 16).
     * @param RecordName The Record, as declared.
     * @return The count, 0 when it has none; -1 when there is no such
     *         Record, with LastError saying so.
     */
    public int InstanceCount(string RecordName)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_InstanceCount(_Runtime, Utf8(RecordName));
    }

    /**
     * @brief Whether one Record instance exists (Layer 3a, Section 16).
     * @param RecordName The Record, as declared.
     * @param Key The instance key.
     * @return True it exists; false it does not, or there is no such
     *         Record (LastError tells the two apart).  This is the C#
     *         side of Flow's IsDefined on an instance, which likewise
     *         tests existence without an Error.
     */
    public bool InstanceExists(string RecordName, ulong Key)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_InstanceExists(_Runtime, Utf8(RecordName), Key) == 1;
    }

    /**
     * @brief Give one Object Record instance a new owner (Layer 3a).
     * @param RecordName The Record, as declared.
     * @param Key The instance key, as created.
     * @param NewOwner The owning client-id.
     * @return True the OwnerID is now NewOwner, the key unchanged; false
     *         refused, with LastError saying why.  Local only in 3a.
     */
    public bool TransferOwnership(string RecordName, ulong Key, ulong NewOwner)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_TransferOwnership(_Runtime, Utf8(RecordName), Key, NewOwner) == 1;
    }

    /**
     * @brief Read one member of one Record instance (Layer 3a).
     * @param RecordName The Record, as declared.
     * @param Key The instance key.  The key is the handle: this builds
     *        the path Record[Key].Member and reads it, nothing more.
     * @param Member The member name, for example "Pos".
     * @return Its exact typed value; Presence Null for a member holding
     *         no value, Missing for a name nothing declares.  The whole
     *         instance is GetVariable("Record[Key]").
     */
    public FlowValue GetInstance(string RecordName, ulong Key, string Member)
    {
        return GetVariable(InstancePath(RecordName, Key, Member));
    }

    /**
     * @brief Give one member of one Record instance a new value (Layer 3a).
     * @param RecordName The Record, as declared.
     * @param Key The instance key.  The key is the handle: this builds
     *        the path Record[Key].Member and sets it, nothing more.
     * @param Member The member name, for example "Pos".
     * @param Value The typed value, a whole compound included.
     * @return True taken; false refused, changing nothing, with
     *         LastError saying why.  A non-existent instance is refused
     *         and fires Error NoValue in Flow.
     */
    public bool SetInstance(string RecordName, ulong Key, string Member, FlowValue Value)
    {
        return SetVariable(InstancePath(RecordName, Key, Member), Value);
    }

    /** @brief The path GetInstance/SetInstance build: Record[Key].Member. */
    static string InstancePath(string RecordName, ulong Key, string Member)
    {
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        if (Member == null)
            throw new ArgumentNullException("Member");
        return RecordName + "[" + Key.ToString(CultureInfo.InvariantCulture) + "]." + Member;
    }

    /**
     * @brief How many dictionary entries the loaded files hold (Layer 3a).
     * @return The count, 0 when nothing is loaded.  Only definitions
     *         that carry a Dictid in the file appear; the dictionary is
     *         stored read-only from the file, never assigned.
     */
    public int DictionaryCount()
    {
        CheckAlive();
        return FDL_DictionaryCount(_Runtime);
    }

    /**
     * @brief Every dictionary entry, in load order (Layer 3a).
     * @return The entries: derived qualified name, Dictid, and kind.
     *         For the Console print the test wants, not for logic: a
     *         Dictid identifies a definition and nothing in Flow reads
     *         it.  Empty when nothing is loaded.
     */
    public FlowDictionaryEntry[] DictionaryEntries()
    {
        CheckAlive();
        int Count = FDL_DictionaryCount(_Runtime);
        List<FlowDictionaryEntry> Entries = new List<FlowDictionaryEntry>();
        for (int Index = 0; Index < Count; Index++)
        {
            byte[] NameBuffer = new byte[FirstNameBufferBytes];
            ulong Dictid;
            int Kind;
            int Result = FDL_DictionaryEntry(_Runtime, Index, NameBuffer, NameBuffer.Length,
                out Dictid, out Kind);
            while (Result == -2)
            {
                NameBuffer = new byte[NameBuffer.Length * 2];
                Result = FDL_DictionaryEntry(_Runtime, Index, NameBuffer, NameBuffer.Length,
                    out Dictid, out Kind);
            }
            if (Result != 1)
                break;
            Entries.Add(new FlowDictionaryEntry(FromUtf8Buffer(NameBuffer), Dictid,
                (FlowDictionaryKind)Kind));
        }
        return Entries.ToArray();
    }

    /**
     * @brief A definition's Dictid, by its derived qualified name (Layer 3a).
     * @param Name The qualified name, for example "Player.Score".
     * @return The Dictid, or 0 when no such name carries one (0 is never
     *         an assigned Dictid).  LastError tells a bad call from a
     *         name that is simply not there.
     */
    public ulong FindDictid(string Name)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        ulong Dictid;
        return FDL_FindDictid(_Runtime, Utf8(Name), out Dictid) == 1 ? Dictid : 0;
    }

    /**
     * @brief How many members one Record declares (Layer 3a).
     * @param RecordName The Record, as declared.
     * @return The member count, in declared order; -1 when there is no
     *         such Record, with LastError saying so.  The implied ID
     *         and OwnerID members are not counted.
     */
    public int RecordMemberCount(string RecordName)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_RecordMemberCount(_Runtime, Utf8(RecordName));
    }

    /**
     * @brief One Record member's name, by index (Layer 3a).
     * @param RecordName The Record, as declared.
     * @param Index 0 to RecordMemberCount() - 1, in declared order.
     * @return The member name, or null when there is no such Record or
     *         member.  A name longer than the first buffer grows it and
     *         asks again, so a long name is never truncated.
     */
    public string RecordMemberName(string RecordName, int Index)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        byte[] Buffer = new byte[FirstNameBufferBytes];
        int Result = FDL_RecordMemberName(_Runtime, Utf8(RecordName), Index, Buffer, Buffer.Length);
        while (Result == -2)
        {
            Buffer = new byte[Buffer.Length * 2];
            Result = FDL_RecordMemberName(_Runtime, Utf8(RecordName), Index, Buffer, Buffer.Length);
        }
        return Result == 1 ? FromUtf8Buffer(Buffer) : null;
    }

    /**
     * @brief One Record's member names, in declared order (Layer 3a).
     * @param RecordName The Record, as declared.
     * @return The names, cached per record name, so FlowValue.Field
     *         works on a Record value read back; null when there is no
     *         such Record.  Positional Item(i) works without these.
     */
    public string[] RecordMemberNames(string RecordName)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        string[] Cached;
        if (FlowValue._RecordMemberNames.TryGetValue(RecordName, out Cached))
            return Cached;
        int Count = FDL_RecordMemberCount(_Runtime, Utf8(RecordName));
        if (Count < 0)
            return null;
        string[] Names = new string[Count];
        for (int Index = 0; Index < Count; Index++)
        {
            string One = RecordMemberName(RecordName, Index);
            if (One == null)
                return null;
            Names[Index] = One;
        }
        FlowValue.NoteRecordMembers(RecordName, Names);
        return Names;
    }

    /**
     * @brief Tell Flow who this participant is (Layer 3a, Section 16.4).
     * @param Self This participant's client-id, read as Flow.Session.Self.
     * @param Host The host's client-id, read as Flow.Session.Host.
     * @param Participants How many participants there are, read as
     *        Flow.Session.Participants.  No network is needed to test a
     *        Client Record: the defaults are Self 0, Host 0,
     *        Participants 1.
     * @return True applied; false refused, with LastError saying why.
     *         Callable before or after loading, and more than once.
     *         Flow.Session is read-only -- read it with GetVariable,
     *         there is no shim code for it -- and this is the only way in.
     */
    public bool SetSessionInfo(ulong Self, ulong Host, uint Participants)
    {
        CheckAlive();
        return FDL_SetSessionInfo(_Runtime, Self, Host, Participants) == 1;
    }

    /**
     * @brief Give a Secret variable its value, the only way in (Layer 3a).
     * @param Name The Secret variable, as declared (Secret="true").
     * @param Value The typed value, of the declared type.
     * @return True taken; false refused, with LastError saying why (no
     *         such variable, not a Secret, or a value that does not fit).
     *         A Secret is always NoSync, is never sent, never appears in
     *         an Event or a log, and GetVariable on one is refused.
     */
    public bool SetSecret(string Name, FlowValue Value)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        List<GCHandle> Pins = new List<GCHandle>();
        try
        {
            NativeValue Given = ToNative(Value, Pins);
            return FDL_SetSecret(_Runtime, Utf8(Name), ref Given) == 1;
        }
        finally
        {
            Unpin(Pins);
        }
    }

    /**
     * @brief A device connected (Layer 3b, Section 29.3-29.5).
     * @param Kind Which kind of device it is.
     * @param Name The device name as the operating system reports
     *        it; empty is allowed.
     * @param Instance The Instance number the DLL gave this device,
     *        counting from 0 within the Kind; -1 when refused.  Keep
     *        it: SetDeviceDisconnected names the device by it.
     * @return True connected; false refused, with LastError saying
     *         why, nothing half-applied.  The DLL enumerates
     *         nothing: the caller supplies devices, in Unity from
     *         InputSystem's onDeviceChange in the test or game
     *         script, never in this shim.  Callable before or after
     *         loading.  The Instance is the lowest free number for
     *         the Kind, except a device reconnecting with the same
     *         Kind and Name gets its previous Instance back when
     *         free.  Flow reads the count as
     *         Flow.System.Connected.<Kind>, for example
     *         GetVariable("Flow.System.Connected.Gamepad"), and a
     *         DeviceConnected Event (Params Kind, Instance, Name)
     *         fires for the Tasks already waiting -- except before
     *         Flow has started running, when it is held for the
     *         startup burst in the first Step, after the AutoStart
     *         Tasks have reached their Waits, in connect order.
     */
    public bool SetDeviceConnected(FlowDeviceKind Kind, string Name, out int Instance)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        return FDL_SetDeviceConnected(_Runtime, (int)Kind, Utf8(Name), out Instance) == 1;
    }

    /**
     * @brief A device disconnected (Layer 3b, Section 29.3-29.5).
     * @param Kind Which kind of device it is.
     * @param Instance The Instance number SetDeviceConnected gave it.
     * @param Reason Why it disconnected.
     * @return True disconnected; false refused, with LastError
     *         saying why (no such device connected), nothing
     *         half-applied.  The other devices of the Kind keep
     *         their Instance numbers, the Connected count drops at
     *         once, and a DeviceDisconnected Event (Params Kind,
     *         Instance, Name, Reason) fires for the Tasks already
     *         waiting.
     */
    public bool SetDeviceDisconnected(FlowDeviceKind Kind, int Instance, FlowDisconnectReason Reason)
    {
        CheckAlive();
        return FDL_SetDeviceDisconnected(_Runtime, (int)Kind, Instance, (int)Reason) == 1;
    }

    /**
     * @brief Encode one Record instance to its wire record (Layer 5a).
     * @param RecordName The Record, as declared.
     * @param Creator The creator client-id of the instance pair.
     * @param Instance The instance number of the pair.
     * @return The record octets, Length first, ready to send; null
     *         when refused, with LastError saying why in words (the
     *         Record or a member has no Dictid yet, a Secret member
     *         would be sent, a required member holds no value).
     *         NoSync and Stream members are not in the record.
     */
    public byte[] EncodeInstance(string RecordName, ulong Creator, ulong Instance)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        int Room = 256;
        while (true)
        {
            byte[] Buffer = new byte[Room];
            int Length;
            int Result = FDL_EncodeInstance(_Runtime, Utf8(RecordName), Creator, Instance,
                Buffer, Buffer.Length, out Length);
            if (Result == 1)
            {
                if (Length < Buffer.Length)
                    Array.Resize(ref Buffer, Length);
                return Buffer;
            }
            if (Result == -2)
            {
                Room = Length > Room ? Length : Room * 2;
                continue;
            }
            return null;
        }
    }

    /**
     * @brief Decode one wire record into this Flow (Layer 5a).
     * @param Bytes The record octets, exactly one record.
     * @param Creator Out: the creator client-id of the pair.
     * @param Instance Out: the instance number of the pair.
     * @return Applied: the instance was created or updated whole.
     *         SkippedUnknown: the Record Dictid is not in this
     *         dictionary, so the record was skipped by its Length
     *         and nothing changed; the session goes on.  Refused:
     *         LastError says why, with the byte offset, and nothing
     *         changed -- a record is never half-applied.
     */
    public FlowDecodeOutcome DecodeInstance(byte[] Bytes, out ulong Creator, out ulong Instance)
    {
        CheckAlive();
        if (Bytes == null)
            throw new ArgumentNullException("Bytes");
        int Result = FDL_DecodeInstance(_Runtime, Bytes, Bytes.Length, out Creator, out Instance);
        if (Result == 1)
            return FlowDecodeOutcome.Applied;
        if (Result == 2)
            return FlowDecodeOutcome.SkippedUnknown;
        return FlowDecodeOutcome.Refused;
    }

    /**
     * @brief Encode one variable's whole value (Layer 5a).
     * @param Name The variable name, as GetVariable spells it.
     * @return The value octets; null when refused, with LastError
     *         saying why.  A Secret variable is refused by name.
     */
    public byte[] EncodeValue(string Name)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        int Room = 256;
        while (true)
        {
            byte[] Buffer = new byte[Room];
            int Length;
            int Result = FDL_EncodeValue(_Runtime, Utf8(Name), Buffer, Buffer.Length, out Length);
            if (Result == 1)
            {
                if (Length < Buffer.Length)
                    Array.Resize(ref Buffer, Length);
                return Buffer;
            }
            if (Result == -2)
            {
                Room = Length > Room ? Length : Room * 2;
                continue;
            }
            return null;
        }
    }

    /**
     * @brief Decode one whole value into a variable (Layer 5a).
     * @param Name The variable name, as SetVariable spells it.
     * @param Bytes The value octets, exactly one value.
     * @return True stored; false refused, with LastError saying why
     *         and the variable unchanged.
     */
    public bool DecodeValue(string Name, byte[] Bytes)
    {
        CheckAlive();
        if (Name == null)
            throw new ArgumentNullException("Name");
        if (Bytes == null)
            throw new ArgumentNullException("Bytes");
        return FDL_DecodeValue(_Runtime, Utf8(Name), Bytes, Bytes.Length) == 1;
    }

    /**
     * @brief Encode the delta between two instances of one Record (Layer 5b).
     * @param RecordName The Record, as declared.
     * @param PreviousCreator The previous instance's creator client-id.
     * @param PreviousInstance The previous instance's number.
     * @param Creator The current instance's creator client-id.
     * @param Instance The current instance's number.
     * @return The delta record octets, Length first; null when
     *         refused, with LastError saying why.  A pure diff of
     *         the two whole values: no last-sent state is kept, so
     *         the previous instance is whatever snapshot the game
     *         holds.  Unchanged Optional members are absent,
     *         changed present, cleared present with null.
     */
    public byte[] EncodeDeltaInstance(string RecordName, ulong PreviousCreator,
        ulong PreviousInstance, ulong Creator, ulong Instance)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        int Room = 256;
        while (true)
        {
            byte[] Buffer = new byte[Room];
            int Length;
            int Result = FDL_EncodeDeltaInstance(_Runtime, Utf8(RecordName), PreviousCreator,
                PreviousInstance, Creator, Instance, Buffer, Buffer.Length, out Length);
            if (Result == 1)
            {
                if (Length < Buffer.Length)
                    Array.Resize(ref Buffer, Length);
                return Buffer;
            }
            if (Result == -2)
            {
                Room = Length > Room ? Length : Room * 2;
                continue;
            }
            return null;
        }
    }

    /**
     * @brief Apply one wire record, delta or full, with a skip report (Layer 5b).
     * @param Bytes The record octets, exactly one record.
     * @param Creator Out: the creator client-id of the pair.
     * @param Instance Out: the instance number of the pair.
     * @param Report Out: what was skipped as unknown.
     * @return Applied: absent members kept their value, present
     *         members landed, removed members cleared, unknown
     *         trailing members and unknown Enum members skipped
     *         and reported.  SkippedUnknown: the Record Dictid is
     *         not in this dictionary.  Refused: LastError says
     *         why, with the byte offset, and nothing changed.
     */
    public FlowDecodeOutcome ApplyDeltaInstance(byte[] Bytes, out ulong Creator,
        out ulong Instance, out FlowSkipReport Report)
    {
        CheckAlive();
        if (Bytes == null)
            throw new ArgumentNullException("Bytes");
        NativeSkipReport Native;
        int Result = FDL_ApplyDeltaInstance(_Runtime, Bytes, Bytes.Length, out Creator,
            out Instance, out Native);
        Report = Native.ToReport();
        if (Result == 1)
            return FlowDecodeOutcome.Applied;
        if (Result == 2)
            return FlowDecodeOutcome.SkippedUnknown;
        return FlowDecodeOutcome.Refused;
    }

    /**
     * @brief What the last decode or delta apply skipped (Layer 5b).
     * @return The report, all zero when nothing was skipped.
     */
    public FlowSkipReport LastSkipReport()
    {
        CheckAlive();
        NativeSkipReport Native;
        FDL_LastSkipReport(_Runtime, out Native);
        return Native.ToReport();
    }

    /**
     * @brief Make the CO-OP session for this runtime (Layer 6a).
     * @return The session; Dispose it before this runtime.
     */
    public FlowSession CreateSession()
    {
        CheckAlive();
        return new FlowSession(this, _Runtime);
    }

    /**
     * @brief One Record's instance pairs, Creator and Instance (Layer 6a).
     * @param RecordName The Record, as declared.
     * @param Creators Out: the Creator ids, creation order.
     * @param Instances Out: the Instance ids beside them.
     * @return True listed; false when there is no such Record.  The
     *         single-Key list cannot name a remote creator's instance.
     */
    public bool ListInstancePairs(string RecordName, out ulong[] Creators, out ulong[] Instances)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        int Room = 16;
        while (true)
        {
            Creators = new ulong[Room];
            Instances = new ulong[Room];
            int Count;
            int Result = FDL_ListInstancePairs(_Runtime, Utf8(RecordName), Creators, Instances,
                Room, out Count);
            if (Result == 1)
            {
                Array.Resize(ref Creators, Count);
                Array.Resize(ref Instances, Count);
                return true;
            }
            if (Result == -2)
            {
                Room = Count > Room ? Count : Room * 2;
                continue;
            }
            Creators = new ulong[0];
            Instances = new ulong[0];
            return false;
        }
    }

    /**
     * @brief What the loaded file holds, for a log line.
     * @return The variable, Event, Callable and Task counts.  The four
     *         built-in Flow.Tolerance variables are not counted: they are
     *         the runtime's, not the file's.
     */
    public FlowCounts Counts()
    {
        CheckAlive();
        FlowCounts Found;
        FDL_GetCounts(_Runtime, out Found.Variables, out Found.Events,
            out Found.Callables, out Found.Tasks);
        return Found;
    }

    /**
     * @brief End the Flow instance and free everything it holds.
     * @note Safe to call twice, and safe from OnDestroy whether or not a
     *       file ever loaded.  Never call it from inside a handler: the
     *       DLL is in the middle of a Step on this instance.
     */
    public void Dispose()
    {
        if (_Disposed)
            return;
        _Disposed = true;
        _Handlers.Clear();
        _LibraryHandlers.Clear();
        _Delivered.Clear();
        OnEvent = null;
        LibraryHandlerError = null;
        if (_Runtime != IntPtr.Zero)
        {
            // Best effort: a failed save has nowhere to go at this point,
            // and the destructor flushes again.  No store named, no work.
            FDL_FlushPersist(_Runtime);
            FDL_Destroy(_Runtime);
            _Runtime = IntPtr.Zero;
        }
        if (_SelfHandle.IsAllocated)
            _SelfHandle.Free();
    }

    void CheckAlive()
    {
        if (_Disposed || _Runtime == IntPtr.Zero)
            throw new ObjectDisposedException("RiverFlowFdl",
                "This Flow instance has been disposed.  Make a new RiverFlowFdl.");
    }

    /**
     * @brief Move every Event the DLL is holding into C#.
     * @note FDL_PollEvent answering -2 means the buffers were too small and
     *       the Event was NOT taken, with the Param count it needs; the
     *       room grows and the same Event is asked for again, so a long
     *       name or a many-Param Event is never truncated or lost.  Every
     *       string is copied before the next poll, which is when the DLL's
     *       copies stop being good.
     */
    void DrainNativeEvents()
    {
        int NameBytes = FirstNameBufferBytes;
        int ParamRoom = FirstParamRoom;
        while (true)
        {
            byte[] NameBuffer = new byte[NameBytes];
            NativeNamedValue[] Params = new NativeNamedValue[ParamRoom];
            int ParamCount;
            int Result = FDL_PollEvent(_Runtime, NameBuffer, NameBuffer.Length,
                Params, Params.Length, out ParamCount);
            if (Result == 0)
                return;
            if (Result == -2)
            {
                if (ParamCount > ParamRoom)
                    ParamRoom = ParamCount;
                else if (NameBytes < LargestNameBufferBytes)
                    NameBytes *= 2;
                else
                    throw new InvalidOperationException(
                        "A Flow Event name would not fit " + LargestNameBufferBytes + " bytes.");
                continue;
            }
            if (Result != 1)
                throw new InvalidOperationException("FDL_PollEvent refused the call (" + Result + ").");
            FlowEvent Taken = new FlowEvent();
            Taken.Name = FromUtf8Buffer(NameBuffer);
            Taken.Params = new FlowNamedValue[ParamCount];
            for (int Index = 0; Index < ParamCount; Index++)
                Taken.Params[Index] = new FlowNamedValue(
                    FromUtf8Pointer(Params[Index].Name, -1), FromNative(Params[Index].Value));
            for (int Index = 0; Index < ParamCount; Index++)
                NoteRecordMembersIn(Taken.Params[Index].Value);
            _Delivered.Enqueue(Taken);
        }
    }

    void DispatchEvents()
    {
        if (OnEvent == null || _Dispatching)
            return;
        _Dispatching = true;
        try
        {
            while (_Delivered.Count > 0 && OnEvent != null)
                OnEvent(_Delivered.Dequeue());
        }
        finally
        {
            _Dispatching = false;
        }
    }

    /**
     * @brief The one static function the DLL calls for every native Callable.
     * @note Static, with the instance found through the user pointer.
     *       Under Unity the MonoPInvokeCallback attribute below is
     *       what lets IL2CPP (Quest) call back into this method at
     *       all; the AOT namespace is Unity's, so the attribute is
     *       compiled only where UNITY_5_3_OR_NEWER is defined and
     *       the headless harness still builds this file with no
     *       UnityEngine reference.  PC Mono needs neither.  The
     *       delegate itself is rooted in a static field, so
     *       the function pointer the DLL holds stays good for the life of
     *       the process.
     *
     *       Order inside, and it matters: copy the Callable's name and
     *       parameters into C# first (the DLL's copies are good only during
     *       the call), then drain and deliver every pending Event, then run
     *       the handler.  That is what puts VariableChanged 40 and 42 in
     *       the Console before the Report they led to, instead of after it.
     *       Nothing thrown in here is allowed back into the DLL.
     */
#if UNITY_5_3_OR_NEWER
    [AOT.MonoPInvokeCallback(typeof(NativeCallableFn))]
#endif
    static void NativeTrampoline(IntPtr User, IntPtr CallableName, IntPtr Params, int ParamCount)
    {
        RiverFlowFdl Self = null;
        try
        {
            if (User == IntPtr.Zero)
                return;
            Self = GCHandle.FromIntPtr(User).Target as RiverFlowFdl;
            if (Self == null || Self._Disposed)
                return;
            string Name = FromUtf8Pointer(CallableName, -1);
            FlowNamedValue[] Copied = new FlowNamedValue[ParamCount < 0 ? 0 : ParamCount];
            int Stride = Marshal.SizeOf(typeof(NativeNamedValue));
            for (int Index = 0; Index < Copied.Length; Index++)
            {
                NativeNamedValue One = (NativeNamedValue)Marshal.PtrToStructure(
                    new IntPtr(Params.ToInt64() + (long)Index * Stride), typeof(NativeNamedValue));
                Copied[Index] = new FlowNamedValue(
                    FromUtf8Pointer(One.Name, -1), FromNative(One.Value));
            }
            for (int Index = 0; Index < Copied.Length; Index++)
                Self.NoteRecordMembersIn(Copied[Index].Value);
            Self.DrainNativeEvents();
            Self.DispatchEvents();
            FlowNativeCallable Handler;
            // The DLL delivers the canonical name (Global.Report);
            // a handler registered bare (Report) answers it.  The
            // exact spelling wins, so a Local Report and a Global
            // Report registered apart each hear their own calls.
            if (!Self._Handlers.TryGetValue(Name, out Handler) || Handler == null)
            {
                // Only the canonical delivered spelling falls back
                // to the bare registration; a bare delivered name
                // is a Local Callable and never hears a handler
                // registered for the Global one.
                string Alias = Name != null
                    && Name.StartsWith("Global.", StringComparison.Ordinal)
                    ? GlobalAliasOf(Name) : null;
                if (Alias == null
                    || !Self._Handlers.TryGetValue(Alias, out Handler))
                    Handler = null;
            }
            if (Handler != null)
                Handler(Name, Copied);
        }
        catch (Exception Caught)
        {
            if (Self != null && Self._CallbackError == null)
                Self._CallbackError = Caught;
        }
    }

    static readonly NativeCallableFn Trampoline = NativeTrampoline;

    /**
     * @brief The one static function the DLL calls for every library Callable (Layer 4a).
     * @param User The GCHandle to this instance, as the native Callable
     *        trampoline takes it.
     * @param CallableName The qualified name, "Flow.Place.SetPosition".
     * @param CallId The DLL's number for this call, named back by a
     *        later completion.
     * @param Params The declared Params, borrowed for this call only.
     * @param ParamCount How many.
     * @return 1 done synchronously; 0 pending, the Task suspends until
     *         LibraryCall.Complete answers it; -1 failed, with the
     *         Error Kind and Message already recorded through
     *         FDL_CompleteCall before this returns, which is the
     *         contract's failure shape.
     * @note The native Callable trampoline's discipline, whole: copy the
     *       name and parameters into C# first, drain and deliver every
     *       pending Event, then run the handler, so the Console reads
     *       in the order things happened.  The handler is found by the
     *       longest registered library name the qualified name starts
     *       with, so "Flow.Place" serves "Flow.Place.SetPosition" and
     *       an alias in the file changes nothing here.  Nothing thrown
     *       in here is allowed back into the DLL: a FlowLibraryException
     *       is the host's deliberate refusal and completes the Call
     *       with its Kind; anything else is a host bug, completes the
     *       Call as NoImplementation, is kept in LastLibraryException,
     *       and is raised through LibraryHandlerError for the host to
     *       log.  A handler that completed its Call inside the handler
     *       and then returns either way has still answered exactly
     *       once: its completion stands and this returns its result.
     */
#if UNITY_5_3_OR_NEWER
    [AOT.MonoPInvokeCallback(typeof(NativeLibraryFn))]
#endif
    static int NativeLibraryTrampoline(IntPtr User, IntPtr CallableName, ulong CallId,
        IntPtr Params, int ParamCount)
    {
        RiverFlowFdl Self = null;
        string Name = "";
        LibraryCall Call = null;
        try
        {
            if (User == IntPtr.Zero)
                return -1;
            Self = GCHandle.FromIntPtr(User).Target as RiverFlowFdl;
            if (Self == null || Self._Disposed)
                return -1;
            Name = FromUtf8Pointer(CallableName, -1);
            FlowNamedValue[] Copied = new FlowNamedValue[ParamCount < 0 ? 0 : ParamCount];
            int Stride = Marshal.SizeOf(typeof(NativeNamedValue));
            for (int Index = 0; Index < Copied.Length; Index++)
            {
                NativeNamedValue One = (NativeNamedValue)Marshal.PtrToStructure(
                    new IntPtr(Params.ToInt64() + (long)Index * Stride), typeof(NativeNamedValue));
                Copied[Index] = new FlowNamedValue(
                    FromUtf8Pointer(One.Name, -1), FromNative(One.Value));
            }
            for (int Index = 0; Index < Copied.Length; Index++)
                Self.NoteRecordMembersIn(Copied[Index].Value);
            Call = new LibraryCall(Self, Name, CallId, Copied);
            Self.DrainNativeEvents();
            Self.DispatchEvents();
            LibraryHandler Handler = Self.FindLibraryHandler(Name);
            if (Handler == null)
            {
                Call.Complete(false, "NoImplementation",
                    "No host handler is registered for " + Name + ".");
                return -1;
            }
            bool Done = Handler(Call);
            if (Call.IsCompleted)
                return Call.CompletedOk ? 1 : -1;
            if (Done)
            {
                Call.NoteSynchronousAnswer(true);
                return 1;
            }
            return 0;
        }
        catch (FlowLibraryException Refused)
        {
            if (Call != null && Call.IsCompleted)
                return Call.CompletedOk ? 1 : -1;
            if (Call != null)
                Call.Complete(false, Refused.Kind, Refused.Message);
            return -1;
        }
        catch (Exception Caught)
        {
            if (Self != null)
            {
                Self.LastLibraryException = Caught;
                try
                {
                    if (Self.LibraryHandlerError != null)
                        Self.LibraryHandlerError(Name, Caught);
                }
                catch (Exception)
                {
                    // Reporting a fault must not become one: a throwing
                    // subscriber is dropped, the completion below is
                    // still owed to the waiting Task.
                }
            }
            if (Call != null && Call.IsCompleted)
                return Call.CompletedOk ? 1 : -1;
            if (Call != null)
            {
                try { Call.Complete(false, "NoImplementation", Caught.Message); }
                catch (Exception) { }
            }
            return -1;
        }
    }

    static readonly NativeLibraryFn LibraryTrampoline = NativeLibraryTrampoline;

    /**
     * @brief The handler for one qualified library Callable name.
     * @param CallableName For example "Flow.Place.SetPosition".
     * @return The handler registered for the longest library name this
     *         name starts with, or null when none is registered.
     */
    LibraryHandler FindLibraryHandler(string CallableName)
    {
        LibraryHandler Best = null;
        int BestLength = -1;
        foreach (KeyValuePair<string, LibraryHandler> One in _LibraryHandlers)
        {
            if (One.Value != null && One.Key.Length > BestLength
                && CallableName.StartsWith(One.Key + ".", StringComparison.Ordinal))
            {
                Best = One.Value;
                BestLength = One.Key.Length;
            }
        }
        return Best;
    }

    /** @brief UTF-8 bytes with the NUL the C API reads to. */
    static byte[] Utf8(string Text)
    {
        byte[] Body = Encoding.UTF8.GetBytes(Text);
        byte[] Terminated = new byte[Body.Length + 1];
        Array.Copy(Body, Terminated, Body.Length);
        return Terminated;
    }

    static string FromUtf8Buffer(byte[] Buffer)
    {
        int Length = 0;
        while (Length < Buffer.Length && Buffer[Length] != 0)
            Length++;
        return Encoding.UTF8.GetString(Buffer, 0, Length);
    }

    /**
     * @brief Copy UTF-8 text out of the DLL into a C# string.
     * @param Text The bytes, or zero for none.
     * @param ByteCount How many bytes, or -1 to read to the NUL.  A String
     *        value always arrives with its count, so an embedded NUL in
     *        one survives the trip.
     * @return The copied string.
     */
    static string FromUtf8Pointer(IntPtr Text, int ByteCount)
    {
        if (Text == IntPtr.Zero)
            return "";
        if (ByteCount < 0)
        {
            ByteCount = 0;
            while (Marshal.ReadByte(Text, ByteCount) != 0)
                ByteCount++;
        }
        if (ByteCount == 0)
            return "";
        byte[] Bytes = new byte[ByteCount];
        Marshal.Copy(Text, Bytes, 0, ByteCount);
        return Encoding.UTF8.GetString(Bytes, 0, ByteCount);
    }

    static bool IsTextType(FlowType Type)
    {
        // ObjectRef is not text: it crosses as five children, Id,
        // Exists, Name, Path and Transform, as FdlCApi.hpp says.  A
        // text-only ObjectRef is refused by the DLL.
        return Type == FlowType.String || Type == FlowType.Char || Type == FlowType.Enum;
    }

    /** @brief Whether Data is child values, exactly as FdlCApi.hpp says. */
    static bool IsCompoundType(FlowType Type)
    {
        int Number = (int)Type;
        return (Number >= (int)FlowType.Color8 && Number <= (int)FlowType.EulerR128) ||
               (Number >= (int)FlowType.Quaternion16 && Number <= (int)FlowType.Transform128) ||
               (Number >= (int)FlowType.Vector2D16 && Number <= (int)FlowType.Array) ||
               Type == FlowType.Record || Type == FlowType.Mime ||
               Type == FlowType.ObjectRef;
    }

    static FlowValue FromNative(NativeValue Given)
    {
        return FromNativeTree(Given, 1);
    }

    /**
     * @brief Copy one borrowed snapshot tree whole into C#.
     * @note Defensive on purpose: the DLL's caps are checked again here,
     *       so a bad tree is an exception in words, never a wild read
     *       the caps could have seen.  The copy is deep -- Items, Bytes
     *       and text are this value's own, and the next Get, Poll or
     *       Callable cannot change them.
     */
    static FlowValue FromNativeTree(NativeValue Given, int Depth)
    {
        if (Depth > 32 || Given.Length < 0 || Given.Length > 67108864)
            throw new InvalidOperationException("The DLL handed out a value tree past the ABI caps.");
        FlowValue Made = new FlowValue();
        Made.Type = (FlowType)Given.Type;
        Made.Presence = (FlowPresence)Given.Presence;
        Made.Signed = Given.Signed;
        Made.Unsigned = Given.Unsigned;
        Made.Real = Given.Real;
        Made.Text = "";
        Made.TypeName = FromUtf8Pointer(Given.TypeName, -1);
        Made.Aux = Given.Aux;
        if (Made.Presence != FlowPresence.Value)
            return Made;
        if (IsTextType(Made.Type))
            Made.Text = FromUtf8Pointer(Given.Data, (int)Given.Length);
        else if (Made.Type == FlowType.Blob)
        {
            Made.Bytes = new byte[(int)Given.Length];
            if (Given.Length > 0)
            {
                if (Given.Data == IntPtr.Zero)
                    throw new InvalidOperationException("A Blob arrived with a Length and no Data.");
                Marshal.Copy(Given.Data, Made.Bytes, 0, (int)Given.Length);
            }
        }
        else if (IsCompoundType(Made.Type))
        {
            if (Given.Length > 1000000 || (Given.Length > 0 && Given.Data == IntPtr.Zero))
                throw new InvalidOperationException("A compound value arrived with a child count the ABI cannot hold.");
            Made.Items = new FlowValue[(int)Given.Length];
            int ChildBytes = Marshal.SizeOf(typeof(NativeValue));
            for (int Index = 0; Index < Made.Items.Length; Index++)
            {
                NativeValue Child = (NativeValue)Marshal.PtrToStructure(
                    IntPtr.Add(Given.Data, Index * ChildBytes), typeof(NativeValue));
                Made.Items[Index] = FromNativeTree(Child, Depth + 1);
            }
            if (Made.Type == FlowType.ObjectRef)
            {
                // Five children arrived; Text mirrors the Id child
                // so ObjectRefId and older readers of Text agree.
                if (Made.Items.Length != 5)
                    throw new InvalidOperationException(
                        "An ObjectRef arrived with " + Made.Items.Length
                        + " children; the ABI carries five: Id, Exists, "
                        + "Name, Path and Transform.");
                Made.Text = Made.Items[0].Text ?? "";
            }
        }
        return Made;
    }

    /**
     * @brief A C# value as the recursive C tree, everything pinned.
     * @param Value The value.
     * @param Pins Where the pins go; the caller unpins after the native
     *        call, never before it.  The DLL deep-copies on the way in,
     *        so nothing pinned here is read after that call returns.
     * @return The native root.  Text carries its UTF-8 byte count as
     *         well as a NUL; a Blob's octets are copied before pinning,
     *         so a caller mutating its array mid-call changes nothing.
     */
    static NativeValue ToNative(FlowValue Value, List<GCHandle> Pins)
    {
        return ToNativeTree(Value, Pins, 1);
    }

    static NativeValue ToNativeTree(FlowValue Value, List<GCHandle> Pins, int Depth)
    {
        if (Depth > 32)
            throw new InvalidOperationException("This FlowValue tree is deeper than the ABI cap of 32.");
        NativeValue Made = new NativeValue();
        Made.Type = (int)Value.Type;
        Made.Presence = (int)Value.Presence;
        Made.Signed = Value.Signed;
        Made.Unsigned = Value.Unsigned;
        Made.Real = Value.Real;
        Made.Data = IntPtr.Zero;
        Made.Length = 0;
        Made.TypeName = IntPtr.Zero;
        Made.Aux = Value.Aux;
        if (!string.IsNullOrEmpty(Value.TypeName))
        {
            GCHandle Pin = GCHandle.Alloc(Utf8(Value.TypeName), GCHandleType.Pinned);
            Pins.Add(Pin);
            Made.TypeName = Pin.AddrOfPinnedObject();
        }
        if (Value.Presence != FlowPresence.Value)
            return Made;
        if (IsTextType(Value.Type))
        {
            byte[] Bytes = Utf8(Value.Text ?? "");
            GCHandle Pin = GCHandle.Alloc(Bytes, GCHandleType.Pinned);
            Pins.Add(Pin);
            Made.Data = Pin.AddrOfPinnedObject();
            Made.Length = Bytes.Length - 1;
        }
        else if (Value.Type == FlowType.Blob)
        {
            byte[] Bytes = Value.Bytes == null ? new byte[0] : (byte[])Value.Bytes.Clone();
            Made.Length = Bytes.Length;
            if (Bytes.Length > 0)
            {
                GCHandle Pin = GCHandle.Alloc(Bytes, GCHandleType.Pinned);
                Pins.Add(Pin);
                Made.Data = Pin.AddrOfPinnedObject();
            }
        }
        else if (IsCompoundType(Value.Type))
        {
            FlowValue[] Items = Value.Items ?? new FlowValue[0];
            if (Value.Type == FlowType.ObjectRef && Items.Length != 5)
                // A hand-built ObjectRef holding only an id in Text
                // still crosses whole: five children, the snapshot
                // members empty.  Text-only is not an ABI shape.
                Items = FlowValue.FromObjectRef(Value.Text ?? "").Items;
            Made.Length = Items.Length;
            if (Items.Length > 0)
            {
                NativeValue[] Children = new NativeValue[Items.Length];
                for (int Index = 0; Index < Items.Length; Index++)
                    Children[Index] = ToNativeTree(Items[Index], Pins, Depth + 1);
                GCHandle Pin = GCHandle.Alloc(Children, GCHandleType.Pinned);
                Pins.Add(Pin);
                Made.Data = Pin.AddrOfPinnedObject();
            }
        }
        return Made;
    }

    static NativeNamedValue[] ToNativeParams(FlowNamedValue[] Params, List<GCHandle> Pins)
    {
        if (Params == null || Params.Length == 0)
            return null;
        NativeNamedValue[] Made = new NativeNamedValue[Params.Length];
        for (int Index = 0; Index < Params.Length; Index++)
        {
            byte[] NameBytes = Utf8(Params[Index].Name ?? "");
            GCHandle Pin = GCHandle.Alloc(NameBytes, GCHandleType.Pinned);
            Pins.Add(Pin);
            Made[Index].Name = Pin.AddrOfPinnedObject();
            Made[Index].Value = ToNative(Params[Index].Value, Pins);
        }
        return Made;
    }

    static void Unpin(List<GCHandle> Pins)
    {
        foreach (GCHandle Pin in Pins)
            if (Pin.IsAllocated)
                Pin.Free();
        Pins.Clear();
    }

    #region C API (FdlCApi.hpp, Layer 4a library seam included)

    /**
     * @brief FDL_Value, the 64-byte recursive tree, no union.
     * @note Layout asserted in C++ and checked again in CheckAbi: Type 0,
     *       Presence 4, Signed 8, Unsigned 16, Real 24, Data 32,
     *       Length 40, TypeName 48, Aux 56, size 64, alignment 8.
     *       Sequential marshaling of these field types gives exactly
     *       that, with no packing on either side.
     */
    /**
     * @brief FDL_DownloadContainerInfo (Section 17.7, slice 7a).
     * @note Layout: five borrowed string pointers, Size, HasSize,
     *       Reserved; size 64, alignment 8.  The strings hold until
     *       the next FDL_DownloadContainer call, so DownloadContainer
     *       copies them into C# before returning.
     */
    [StructLayout(LayoutKind.Sequential)]
    struct NativeDownloadContainerInfo
    {
        public IntPtr Location;
        public IntPtr CachePath;
        public IntPtr Digest;
        public IntPtr Engine;
        public IntPtr ChunkId;
        public ulong Size;
        public int HasSize;
        public int Reserved;
    }

    /**
     * @brief FDL_DtspcdStatusInfo (Section 17.7, slice 7c).
     * @note Layout: five borrowed string pointers, four UInt64
     *       counts, six Int32, Pid, Tls (the old Reserved field,
     *       slice 7e); size 96, alignment 8, unchanged.
     *       The strings hold until the next FDL_DtspcdStatus call,
     *       so DtspcdStatus copies them into C# before returning.
     */
    [StructLayout(LayoutKind.Sequential)]
    struct NativeDtspcdStatusInfo
    {
        public IntPtr Detail;
        public IntPtr Host;
        public IntPtr Instance;
        public IntPtr DaemonCacheDirectory;
        public IntPtr IssuedToken;
        public ulong Offloaded;
        public ulong Handovers;
        public ulong Fallbacks;
        public ulong DaemonCacheBytes;
        public int State;
        public int Enabled;
        public int Connected;
        public int CommandPort;
        public int DaemonRunning;
        public int InFlight;
        public uint Pid;
        public int Tls;
    }

    /** @brief FDL_SkipReport: five UInt64, size 40, alignment 8. */
    [StructLayout(LayoutKind.Sequential)]
    struct NativeSkipReport
    {
        public ulong UnknownRecordDictid;
        public ulong UnknownMembers;
        public ulong UnknownEnumMembers;
        public ulong SkippedItems;
        public ulong SkippedBytes;

        /** @return The same report in the public shape. */
        public FlowSkipReport ToReport()
        {
            FlowSkipReport Made;
            Made.UnknownRecordDictid = UnknownRecordDictid;
            Made.UnknownMembers = UnknownMembers;
            Made.UnknownEnumMembers = UnknownEnumMembers;
            Made.SkippedItems = SkippedItems;
            Made.SkippedBytes = SkippedBytes;
            return Made;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeValue
    {
        public int Type;
        public int Presence;
        public long Signed;
        public ulong Unsigned;
        public double Real;
        public IntPtr Data;
        public long Length;
        public IntPtr TypeName;
        public long Aux;
    }

    /**
     * @brief FDL_NamedValue.
     * @note Layout: Name 0, Value 8, size 72, alignment 8.
     */
    [StructLayout(LayoutKind.Sequential)]
    struct NativeNamedValue
    {
        public IntPtr Name;
        public NativeValue Value;
    }

    /** @brief FDL_NativeCallableFn.  Cdecl, as every function here is. */
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate void NativeCallableFn(IntPtr User, IntPtr CallableName, IntPtr Params, int ParamCount);

    /**
     * @brief FDL_LibraryHandlerFn (Layer 4a).  Cdecl, as every function here is.
     * @note Answers 1 done synchronously, 0 pending until a completion
     *       names the CallId, -1 failed with the error already recorded
     *       through FDL_CompleteCall.
     */
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NativeLibraryFn(IntPtr User, IntPtr CallableName, ulong CallId,
        IntPtr Params, int ParamCount);

    // Cdecl throughout: FdlCApi.hpp declares plain extern "C" functions
    // with no calling-convention decoration, which is Cdecl on Windows,
    // and the legacy GC_ shim imports the same DLL the same way.  Every
    // text parameter is a byte array this file encoded as UTF-8, never a
    // marshaled C# string.

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_AbiVersion();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern IntPtr FDL_Create();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern void FDL_Destroy(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LoadFile(IntPtr Runtime, byte[] Path, out int WarningCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LoadText(IntPtr Runtime, byte[] FlowText, byte[] UniqueID, out int WarningCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LoadTextAs(IntPtr Runtime, byte[] FlowText, byte[] UniqueID, out int WarningCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LoadFileAs(IntPtr Runtime, byte[] Path, byte[] UniqueID, out int WarningCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_UnloadGlobal(IntPtr Runtime, byte[] UniqueID);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_UnloadLocal(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_AddSource(IntPtr Runtime, byte[] Name, byte[] Text);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_ClearSources(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_AddIncludeDirectory(IntPtr Runtime, byte[] Path);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_ClearIncludeDirectories(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetPersistStore(IntPtr Runtime, byte[] Directory, byte[] GameName);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_FlushPersist(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_PersistStorePath(IntPtr Runtime, [Out] byte[] Buffer, int Capacity);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetSystemInfo(IntPtr Runtime, int OS, int Engine, byte[] EngineVersion);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LastError(IntPtr Runtime, [Out] byte[] Buffer, int Capacity, out int Line);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LoadWarning(IntPtr Runtime, int Index, [Out] byte[] Buffer, int Capacity, out int Line);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_Step(IntPtr Runtime, double Seconds);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern void FDL_SetStatementBudget(IntPtr Runtime, int Budget);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern double FDL_Clock(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_FireEvent(IntPtr Runtime, byte[] Name, NativeNamedValue[] Params, int ParamCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_PollEvent(IntPtr Runtime, [Out] byte[] NameBuffer, int NameCapacity,
        [In, Out] NativeNamedValue[] Params, int MaxParams, out int ParamCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_PendingEvents(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_GetVariable(IntPtr Runtime, byte[] Name, out NativeValue Out);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetVariable(IntPtr Runtime, byte[] Name, ref NativeValue Value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_RegisterCallable(IntPtr Runtime, byte[] Name, NativeCallableFn Function, IntPtr User);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetWallClockUtc(IntPtr Runtime, byte[] IsoUtc);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern void FDL_GetCounts(IntPtr Runtime, out int Variables, out int Events,
        out int Callables, out int Tasks);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetRandomSeed(IntPtr Runtime, ulong Seed);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_CreateInstance(IntPtr Runtime, byte[] RecordName, ulong Key, byte[] Constructor);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DestroyInstance(IntPtr Runtime, byte[] RecordName, ulong Key, byte[] Destructor);
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DestroyInstancePair(IntPtr Runtime, byte[] RecordName, ulong Creator,
        ulong Instance);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_ListInstances(IntPtr Runtime, byte[] RecordName, [In, Out] ulong[] Keys,
        int MaxInstances, out int Count);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_InstanceCount(IntPtr Runtime, byte[] RecordName);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_InstanceExists(IntPtr Runtime, byte[] RecordName, ulong Key);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_TransferOwnership(IntPtr Runtime, byte[] RecordName, ulong Key, ulong NewOwner);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DictionaryCount(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DictionaryEntry(IntPtr Runtime, int Index, [Out] byte[] NameBuffer, int NameCapacity,
        out ulong Dictid, out int Kind);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_FindDictid(IntPtr Runtime, byte[] Name, out ulong Dictid);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_RecordMemberCount(IntPtr Runtime, byte[] RecordName);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_RecordMemberName(IntPtr Runtime, byte[] RecordName, int Index,
        [Out] byte[] Buffer, int Capacity);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetSessionInfo(IntPtr Runtime, ulong Self, ulong Host, uint Participants);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetSecret(IntPtr Runtime, byte[] Name, ref NativeValue Value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDeviceConnected(IntPtr Runtime, int Kind, byte[] Name, out int Instance);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDeviceDisconnected(IntPtr Runtime, int Kind, int Instance, int Reason);

    // Layer 4a, additive on ABI 3: the library seam.  A null handler
    // unregisters, exactly as FDL_RegisterCallable's null does.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_RegisterLibraryHandler(IntPtr Runtime, byte[] Library,
        NativeLibraryFn Function, IntPtr User);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_CompleteCall(IntPtr Runtime, ulong CallId, int Ok,
        byte[] ErrorKind, byte[] Message);

    // The value-returning half of the library seam, additive on ABI 4:
    // Flow.Place.TransformOf and Flow.Place.GetTransform dispatch
    // synchronously, and the handler hands the Transform64 back
    // through here before it returns true.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetCallResult(IntPtr Runtime, ulong CallId, ref NativeValue Value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_FireLibraryEvent(IntPtr Runtime, byte[] Name,
        NativeNamedValue[] Params, int ParamCount);


    // Layer 5a, additive on ABI 3: the CBOR record codec.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_EncodeInstance(IntPtr Runtime, byte[] RecordName, ulong Creator,
        ulong Instance, [Out] byte[] Buffer, int Capacity, out int Length);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DecodeInstance(IntPtr Runtime, byte[] Bytes, int Length,
        out ulong Creator, out ulong Instance);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_EncodeValue(IntPtr Runtime, byte[] Name,
        [Out] byte[] Buffer, int Capacity, out int Length);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DecodeValue(IntPtr Runtime, byte[] Name, byte[] Bytes, int Length);

    // Layer 5b, additive on ABI 3: deltas and unknown-Dictid skipping.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_EncodeDeltaInstance(IntPtr Runtime, byte[] RecordName,
        ulong PreviousCreator, ulong PreviousInstance, ulong Creator, ulong Instance,
        [Out] byte[] Buffer, int Capacity, out int Length);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_ApplyDeltaInstance(IntPtr Runtime, byte[] Bytes, int Length,
        out ulong Creator, out ulong Instance, out NativeSkipReport Report);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LastSkipReport(IntPtr Runtime, out NativeSkipReport Report);

    // Layer 6a, additive on ABI 3: pair-addressed instance list.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_ListInstancePairs(IntPtr Runtime, byte[] RecordName,
        [Out] ulong[] Creators, [Out] ulong[] Instances, int MaxInstances, out int Count);

    // Section 17.7 slice 7a, additive on ABI 3: download catalog,
    // cache, prefetch, application resource entry points.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDownloadCatalog(IntPtr Runtime, byte[] BaseName, byte[] Engine,
        byte[] Text);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDownloadCache(IntPtr Runtime, byte[] Directory, ulong SizeBytes);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetPrefetchLimit(IntPtr Runtime, int Limit);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_PrefetchLimit(IntPtr Runtime);

    // Section 17.7 slice 7b, additive on ABI 3: download core
    // headers, loopback test http, cache bytes.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDownloadHostHeaders(IntPtr Runtime, byte[] ServerHostName, byte[] Headers);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDownloadAllowHttpForTest(IntPtr Runtime, int Allow);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern ulong FDL_DownloadCacheBytes(IntPtr Runtime);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_Prefetch(IntPtr Runtime, byte[] Name, byte[] Headers);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_PrefetchGroup(IntPtr Runtime, byte[] Name, byte[] Headers);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_LoadResource(IntPtr Runtime, byte[] Name, int Activate, byte[] Headers);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_UnloadResource(IntPtr Runtime, byte[] Name);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_RequestResource(IntPtr Runtime, byte[] NameOrPath, byte[] Headers);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DownloadContainerCount(IntPtr Runtime, byte[] Name);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DownloadContainer(IntPtr Runtime, byte[] Name, int Index,
        out NativeDownloadContainerInfo Out);

    // Section 17.7 slice 7c part B, additive on ABI 4: dtspcd
    // offload config and status.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDtspcdOffload(IntPtr Runtime, int Enabled, byte[] SessionFile,
        byte[] Host, int CommandPort, byte[] Token, byte[] PairingCode, int DiscoveryPort,
        int GraceMs);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_DtspcdStatus(IntPtr Runtime, out NativeDtspcdStatusInfo Out);

    // Section 17.7 slice 7e, additive on ABI 4: pinned-fingerprint
    // TLS for a LAN daemon, and the live connection's fingerprint.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern int FDL_SetDtspcdOffloadTls(IntPtr Runtime, int Enabled, byte[] SessionFile,
        byte[] Host, int CommandPort, byte[] Token, byte[] PairingCode, byte[] Fingerprint,
        int DiscoveryPort, int GraceMs);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    static extern IntPtr FDL_DtspcdFingerprint(IntPtr Runtime);

    #endregion
}


/** @brief What a session event says (Layer 6a).  Fixed numbers. */
public enum FlowSessionEventKind
{
    PeerJoined = 1,
    PeerLeft = 2,
    SnapshotComplete = 3,
    ProposalAccepted = 4,
    ProposalRejected = 5,
    OwnershipGranted = 6,
    OwnershipDenied = 7,
    SessionEnded = 8,
    Error = 9,
    UnknownDictid = 10,
    HostChanged = 11,
    TieDecided = 12,
    InstanceDestroyed = 13
}

/**
 * @brief The host proposal policy (Layer 6b).
 * @param RecordName The Record proposed on.
 * @param Creator The pair. @param Instance The pair.
 * @param Proposer Proposing participant.
 * @param BaseVersion Version the proposal was based on.
 * @param CurrentVersion Authority version now.
 * @return True accept, false reject.  Called only when the base
 * is current, inside Pump between Steps.  Throwing rejects the
 * proposal and queues an Error event in words; the exception is
 * kept on FlowSession.LastProposalPolicyError.  The policy must
 * not call back into the session or runtime.
 */
public delegate bool FlowProposalPolicy(string RecordName, ulong Creator, ulong Instance,
    ulong Proposer, ulong BaseVersion, ulong CurrentVersion);

/** @brief One session event, with its reason in words. */
public struct FlowSessionEvent
{
    public FlowSessionEventKind Kind;
    public ulong Peer;
    public ulong Creator;
    public ulong Instance;
    public ulong Dictid;
    public string Words;

    /** @return The event in words, for a log line. */
    public override string ToString()
    {
        return Kind + " peer=" + Peer + " instance=(" + Creator + "," + Instance + ")"
            + (string.IsNullOrEmpty(Words) ? "" : " " + Words);
    }
}

/** @brief One packet for the transport to carry, or one that arrived. */
public struct FlowSessionPacket
{
    /** @brief Opaque transport peer id: the destination out, the sender in. */
    public ulong Peer;
    /** @brief 0 reliable, 1 unreliable (Care 0). */
    public int Reliability;
    public byte[] Bytes;
}

/** @brief Session state and counters (Layer 6a). */
public struct FlowSessionInfo
{
    /** @brief 0 stopped, 1 host, 2 client waiting, 3 client active. */
    public int State;
    public uint Participants;
    public ulong Self;
    public ulong Host;
    public ulong Term;
    public ulong Malformed;
    public ulong Dropped;
    public ulong UnknownDictids;
    public ulong Fingerprint;
}

/**
 * @brief The CO-OP session shim (Layer 6a): engine-free, queued.
 * @note The DLL stays single-threaded.  A transport thread touches
 *       only QueueDeliver and QueuePeerLeft here; Pump, called on
 *       the Step thread before Step, delivers what queued, then
 *       hands back the outbound packets and session events.  In
 *       6a/6b the transport is in-process: the caller moves
 *       packets between FlowSessions by their opaque peer ids.
 *       Sender identity comes from that binding, never from a
 *       packet field.  Layer 6b: LinkPeer pre-links participants
 *       so a successor host is reachable, TransferHost hands the
 *       role over, and ProposalPolicy decides current proposals.
 *       Dispose the session before its RiverFlowFdl.
 */
#if UNITY_6000_5_OR_NEWER
[NoAutoStaticsCleanup]
#endif
public class FlowSession : IDisposable
{
    readonly RiverFlowFdl _Flow;
    IntPtr _Session;
    bool _Disposed;
    readonly ConcurrentQueue<FlowSessionPacket> _Inbound =
        new ConcurrentQueue<FlowSessionPacket>();
    readonly ConcurrentQueue<ulong> _PeerLeft = new ConcurrentQueue<ulong>();
    FlowProposalPolicy _ProposalPolicy;
    ProposalPolicyNative _ProposalPolicyNative;
    bool _InProposalPolicy;

    /** @brief The last proposal-policy exception, in words, or null. */
    public string LastProposalPolicyError { get; private set; }

    internal FlowSession(RiverFlowFdl Flow, IntPtr Runtime)
    {
        _Flow = Flow;
        _Session = FDL_SessionCreate(Runtime);
        if (_Session == IntPtr.Zero)
            throw new InvalidOperationException("FDL_SessionCreate returned nothing.");
    }

    /** @brief True after Dispose. */
    public bool IsDisposed { get { return _Disposed; } }

    /**
     * @brief Name the application HELLO carries, before starting.
     * @param AppIdentity Identity text.  Peers must match exactly.
     * @param AppProtocolVersion Highest application protocol version.
     * @param OwnershipAutoGrant True grant ownership requests at once.
     * @return True configured; false refused, LastError on the flow.
     * @note HELLO also carries the dictionary fingerprint, Care
     *       profile 1 (the River profile: Care 1-99 reliable
     *       coalesced latest-value at Care/5 sends per second) and
     *       the host participant id; a mismatch is GOODBYE with the
     *       reason in words.  A Layer 6a peer (profile 0) cannot
     *       join a 6b session, stated.
     */
    public bool Configure(string AppIdentity, ulong AppProtocolVersion, bool OwnershipAutoGrant)
    {
        CheckAlive();
        if (AppIdentity == null)
            throw new ArgumentNullException("AppIdentity");
        return FDL_SessionConfigure(_Session, Utf8(AppIdentity), AppProtocolVersion,
            OwnershipAutoGrant ? 1 : 0) == 1;
    }

    /** @brief Start as host, client id 0, term 1. @return True started. */
    public bool StartHost()
    {
        CheckAlive();
        return FDL_SessionStartHost(_Session) == 1;
    }

    /**
     * @brief Start as a client of one transport peer, the host.
     * @param HostPeer The host's opaque transport peer id.
     * @return True waiting for the host's HELLO (host first).
     */
    public bool StartClient(ulong HostPeer)
    {
        CheckAlive();
        return FDL_SessionStartClient(_Session, HostPeer) == 1;
    }

    /** @brief Leave with GOODBYE.  A host leaving sends TRANSFERHOST (term + 1) first. @param Reason Words, may be null. */
    public void Stop(string Reason)
    {
        CheckAlive();
        FDL_SessionStop(_Session, Reason == null ? null : Utf8(Reason));
    }

    /**
     * @brief The transport reports a peer joined (host assigns an id, sends HELLO).
     * @param Peer Opaque transport peer id. @return True taken.
     */
    public bool PeerJoined(ulong Peer)
    {
        CheckAlive();
        return FDL_SessionPeerJoined(_Session, Peer) == 1;
    }

    /** @brief The transport reports a peer left. @param Peer Transport peer id. */
    public void PeerLeft(ulong Peer)
    {
        CheckAlive();
        FDL_SessionPeerLeft(_Session, Peer);
    }

    /** @brief Queue an inbound packet from any thread; Pump delivers it. @param FromPeer The binding. @param Bytes The packet. */
    public void QueueDeliver(ulong FromPeer, byte[] Bytes)
    {
        if (Bytes == null)
            throw new ArgumentNullException("Bytes");
        FlowSessionPacket One;
        One.Peer = FromPeer;
        One.Reliability = 0;
        One.Bytes = Bytes;
        _Inbound.Enqueue(One);
    }

    /** @brief Queue a transport peer-left from any thread; Pump applies it. @param Peer Transport peer id. */
    public void QueuePeerLeft(ulong Peer)
    {
        _PeerLeft.Enqueue(Peer);
    }

    /**
     * @brief Deliver one inbound packet now, on the Step thread.
     * @param FromPeer The binding sender identity comes from.
     * @param Bytes The packet. @return 1 taken, 0 dropped malformed or forged.
     */
    public int Deliver(ulong FromPeer, byte[] Bytes)
    {
        CheckAlive();
        if (Bytes == null)
            throw new ArgumentNullException("Bytes");
        return FDL_SessionDeliver(_Session, FromPeer, Bytes, Bytes.Length);
    }

    /** @brief Every outbound packet waiting, oldest first. @return The packets. */
    public List<FlowSessionPacket> PollOutbound()
    {
        CheckAlive();
        List<FlowSessionPacket> Out = new List<FlowSessionPacket>();
        int Room = 1024;
        while (true)
        {
            byte[] Buffer = new byte[Room];
            ulong ToPeer;
            int Reliability;
            int Length;
            int Result = FDL_SessionPollOutbound(_Session, out ToPeer, out Reliability,
                Buffer, Buffer.Length, out Length);
            if (Result == 0)
                break;
            if (Result == -2)
            {
                Room = Length > Room ? Length : Room * 2;
                continue;
            }
            if (Result != 1)
                break;
            Array.Resize(ref Buffer, Length);
            FlowSessionPacket One;
            One.Peer = ToPeer;
            One.Reliability = Reliability;
            One.Bytes = Buffer;
            Out.Add(One);
        }
        return Out;
    }

    /** @brief Every session event waiting, oldest first. @return The events. */
    public List<FlowSessionEvent> PollEvents()
    {
        CheckAlive();
        List<FlowSessionEvent> Out = new List<FlowSessionEvent>();
        int Room = 1024;
        while (true)
        {
            NativeSessionEvent Native;
            byte[] Words = new byte[Room];
            int Result = FDL_SessionPollEvent(_Session, out Native, Words, Words.Length);
            if (Result == 0)
                break;
            if (Result == -2)
            {
                Room *= 2;
                continue;
            }
            if (Result != 1)
                break;
            FlowSessionEvent One;
            One.Kind = (FlowSessionEventKind)Native.Kind;
            One.Peer = Native.Peer;
            One.Creator = Native.Creator;
            One.Instance = Native.Instance;
            One.Dictid = Native.Dictid;
            One.Words = FromUtf8Buffer(Words);
            Out.Add(One);
        }
        return Out;
    }

    /**
     * @brief One pump on the Step thread, before Step.
     * @param Outbound Out: packets for the transport to carry.
     * @param Events Out: session events to log or act on.
     * @note Queued inbound delivers first, so a remote change lands
     *       queued and its VariableChanged fires in the Step after.
     */
    public void Pump(out List<FlowSessionPacket> Outbound, out List<FlowSessionEvent> Events)
    {
        CheckAlive();
        ulong Left;
        while (_PeerLeft.TryDequeue(out Left))
            FDL_SessionPeerLeft(_Session, Left);
        FlowSessionPacket One;
        while (_Inbound.TryDequeue(out One))
            FDL_SessionDeliver(_Session, One.Peer, One.Bytes, One.Bytes.Length);
        Outbound = PollOutbound();
        Events = PollEvents();
    }

    /**
     * @brief Ask the owner for one Object instance.
     * @param RecordName The Record. @param Creator The pair. @param Instance The pair.
     * @return True asked; the answer arrives as an event.
     */
    public bool RequestOwnership(string RecordName, ulong Creator, ulong Instance)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_SessionRequestOwnership(_Session, Utf8(RecordName), Creator, Instance) == 1;
    }

    /**
     * @brief Give one Object instance away (owner or host).
     * @param RecordName The Record. @param Creator The pair. @param Instance The pair.
     * @param NewOwner Receiving client id. @return True given.
     */
    public bool GiveOwnership(string RecordName, ulong Creator, ulong Instance, ulong NewOwner)
    {
        CheckAlive();
        if (RecordName == null)
            throw new ArgumentNullException("RecordName");
        return FDL_SessionGiveOwnership(_Session, Utf8(RecordName), Creator, Instance,
            NewOwner) == 1;
    }

    /**
     * @brief Name a transport link to a known participant (Layer 6b).
     * @param Peer Opaque transport peer id. @param ClientId Participant there.
     * @return True linked.  Pre-link participants so a successor
     * host is reachable when TRANSFERHOST names it.
     */
    public bool LinkPeer(ulong Peer, ulong ClientId)
    {
        CheckAlive();
        return FDL_SessionLinkPeer(_Session, Peer, ClientId) == 1;
    }

    /**
     * @brief Hand the host role to a participant, staying as a client.
     * @param NewHost Receiving participant. @return True sent.
     */
    public bool TransferHost(ulong NewHost)
    {
        CheckAlive();
        return FDL_SessionTransferHost(_Session, NewHost) == 1;
    }

    /**
     * @brief Set or clear the proposal policy (Layer 6b).
     * @param Policy The policy, or null for accept-if-current.
     */
    public void SetProposalPolicy(FlowProposalPolicy Policy)
    {
        CheckAlive();
        _ProposalPolicy = Policy;
        if (Policy == null)
        {
            _ProposalPolicyNative = null;
            FDL_SessionSetProposalPolicy(_Session, null, IntPtr.Zero);
            return;
        }
        _ProposalPolicyNative = OnProposalPolicy;
        FDL_SessionSetProposalPolicy(_Session, _ProposalPolicyNative, IntPtr.Zero);
    }

    int OnProposalPolicy(IntPtr User, IntPtr RecordName, ulong Creator, ulong Instance,
        ulong Proposer, ulong BaseVersion, ulong CurrentVersion)
    {
        if (_InProposalPolicy || _ProposalPolicy == null)
            return 2;
        _InProposalPolicy = true;
        try
        {
            string Name = Marshal.PtrToStringUTF8(RecordName);
            return _ProposalPolicy(Name, Creator, Instance, Proposer, BaseVersion,
                CurrentVersion) ? 1 : 0;
        }
        catch (Exception Caught)
        {
            LastProposalPolicyError = Caught.ToString();
            return 2;
        }
        finally
        {
            _InProposalPolicy = false;
        }
    }

    /** @brief Session state and counters. @return The info. */
    public FlowSessionInfo Info()
    {
        CheckAlive();
        NativeSessionInfo Native;
        FDL_SessionGetInfo(_Session, out Native);
        FlowSessionInfo One;
        One.State = Native.State;
        One.Participants = Native.Participants;
        One.Self = Native.Self;
        One.Host = Native.Host;
        One.Term = Native.Term;
        One.Malformed = Native.Malformed;
        One.Dropped = Native.Dropped;
        One.UnknownDictids = Native.UnknownDictids;
        One.Fingerprint = Native.Fingerprint;
        return One;
    }

    /** @brief End the session.  Dispose before the RiverFlowFdl. */
    public void Dispose()
    {
        if (_Disposed)
            return;
        _Disposed = true;
        if (_Session != IntPtr.Zero)
        {
            FDL_SessionDestroy(_Session);
            _Session = IntPtr.Zero;
        }
    }

    void CheckAlive()
    {
        if (_InProposalPolicy)
            throw new InvalidOperationException(
                "The proposal policy must not call back into the session.");
        if (_Disposed || _Session == IntPtr.Zero)
            throw new ObjectDisposedException("FlowSession");
        if (_Flow.IsDisposed)
            throw new ObjectDisposedException("RiverFlowFdl",
                "The runtime was disposed before its session.");
    }

    static byte[] Utf8(string Text)
    {
        byte[] Body = Encoding.UTF8.GetBytes(Text);
        byte[] Terminated = new byte[Body.Length + 1];
        Array.Copy(Body, Terminated, Body.Length);
        return Terminated;
    }

    static string FromUtf8Buffer(byte[] Buffer)
    {
        int Length = 0;
        while (Length < Buffer.Length && Buffer[Length] != 0)
            Length++;
        return Encoding.UTF8.GetString(Buffer, 0, Length);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeSessionEvent
    {
        public int Kind;
        public int Reserved;
        public ulong Peer;
        public ulong Creator;
        public ulong Instance;
        public ulong Dictid;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeSessionInfo
    {
        public int State;
        public uint Participants;
        public ulong Self;
        public ulong Host;
        public ulong Term;
        public ulong Malformed;
        public ulong Dropped;
        public ulong UnknownDictids;
        public ulong Fingerprint;
    }

    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern IntPtr FDL_SessionCreate(IntPtr Runtime);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern void FDL_SessionDestroy(IntPtr Session);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionConfigure(IntPtr Session, byte[] AppIdentity,
        ulong AppProtocolVersion, int OwnershipAutoGrant);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionStartHost(IntPtr Session);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionStartClient(IntPtr Session, ulong HostPeer);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionStop(IntPtr Session, byte[] Reason);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionPeerJoined(IntPtr Session, ulong Peer);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionPeerLeft(IntPtr Session, ulong Peer);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionDeliver(IntPtr Session, ulong FromPeer, byte[] Bytes, int Length);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionPollOutbound(IntPtr Session, out ulong ToPeer,
        out int Reliability, [Out] byte[] Buffer, int Capacity, out int Length);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionPollEvent(IntPtr Session, out NativeSessionEvent Event,
        [Out] byte[] WordsBuffer, int WordsCapacity);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionRequestOwnership(IntPtr Session, byte[] RecordName,
        ulong Creator, ulong Instance);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionGiveOwnership(IntPtr Session, byte[] RecordName,
        ulong Creator, ulong Instance, ulong NewOwner);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionGetInfo(IntPtr Session, out NativeSessionInfo Info);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionLinkPeer(IntPtr Session, ulong Peer, ulong ClientId);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionTransferHost(IntPtr Session, ulong NewHost);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int ProposalPolicyNative(IntPtr User, IntPtr RecordName, ulong Creator,
        ulong Instance, ulong Proposer, ulong BaseVersion, ulong CurrentVersion);
    [DllImport(RiverFlowFdl.LibraryName, CallingConvention = CallingConvention.Cdecl,
        ExactSpelling = true)]
    static extern int FDL_SessionSetProposalPolicy(IntPtr Session,
        ProposalPolicyNative Policy, IntPtr User);
}
