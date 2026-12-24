/**
 * @copyright (C) 2026 RiverExplorer® Games LLC
 *
 * RiverExplorer is a registered trademark of Douglas Mark Royer.
 *
 * @file AssemblyInfo.cs
 * @brief Identity and version of the UnitySupport DLL.
 *
 * The version is the Unity version this build targets,
 * 6000.7.1f1, spelled as an assembly version the way
 * .NET requires -- four numbers, so 6000.7.1.0 -- with
 * the exact Unity spelling kept in the informational
 * version and in the file name,
 * UnitySupport-6000.7.1f1.dll.  A build for a different
 * Unity version changes all three together, so the DLL
 * in a project says plainly which Unity it was built
 * against.
 */

using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("UnitySupport")]
[assembly: AssemblyDescription(
    "RiverFlow Unity support: the FDL shim, the Unity host, "
    + "and the generic Flow registration components.")]
[assembly: AssemblyCompany("RiverExplorer Games LLC")]
[assembly: AssemblyProduct("RiverFlow")]
[assembly: AssemblyCopyright(
    "Copyright (C) 2026 RiverExplorer Games LLC")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("6000.7.1.0")]
[assembly: AssemblyFileVersion("6000.7.1.0")]
[assembly: AssemblyInformationalVersion("6000.7.1f1")]
