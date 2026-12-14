using System;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RealFuels;

internal static class InstalledPatchProbe
{
    public static void Main(string[] arguments)
    {
        // Resolve game dependencies without placing Unity's mscorlib on the
        // host Mono search path. The probe must use the host's core library.
        var candidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in new[] { "KSP_x64_Data/Managed", "GameData" })
            foreach (var dllPath in Directory.GetFiles(Path.Combine(arguments[1], directory), "*.dll", SearchOption.AllDirectories))
                candidates[Path.GetFileNameWithoutExtension(dllPath)] = dllPath;
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            string resolvedPath;
            return candidates.TryGetValue(new AssemblyName(request.Name).Name, out resolvedPath)
                ? Assembly.LoadFrom(resolvedPath) : null;
        };
        RunProbe(arguments[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunProbe(string pluginPath)
    {
        var pluginAssembly = Assembly.LoadFrom(pluginPath);
        var fixType = pluginAssembly.GetType("RealFuelsSymmetryFix.SymmetryWindowFix", true);
        var harmony = new Harmony("belpyro.realfuels.symmetry-window.probe");
        var installMethod = fixType.GetMethod("Install", BindingFlags.NonPublic | BindingFlags.Static);
        try
        {
            installMethod.Invoke(null, new object[] { harmony });
            foreach (var methodName in new[] { "OnStartFinished", "OnGUI", "CloseWindow" })
            {
                var targetMethod = AccessTools.DeclaredMethod(typeof(ModuleEngineConfigsBase), methodName);
                var patchInfo = Harmony.GetPatchInfo(targetMethod);
                if (patchInfo == null || !patchInfo.Owners.Contains(harmony.Id))
                    throw new Exception("Patch not installed on actual RealFuels method: " + methodName);
            }
            Console.WriteLine("PASS: Harmony installed all hooks on the actual RealFuels DLL; no Unity objects instantiated.");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
        }
    }
}
