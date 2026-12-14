using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using RealFuels;
using UnityEngine;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]
[assembly: KSPAssembly("RealFuelsSymmetryFix", 1, 0)]
[assembly: KSPAssemblyDependency("HarmonyKSP", 1, 0)]
[assembly: KSPAssemblyDependency("RealFuels", 1, 0)]

namespace RealFuelsSymmetryFix
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class Bootstrap : MonoBehaviour
    {
        // Restrict this temporary fix to the binary inspected and tested locally.
        internal const string SupportedHash = "a994c36a8c20a59ef66c81a308ec2cd3c2d2d2b56ca3ad9721b76b25401d6556";

        private void Start()
        {
            var harmony = new Harmony(SymmetryWindowFix.HarmonyId);
            try
            {
                var assemblyPath = typeof(ModuleEngineConfigsBase).Assembly.Location;
                string actualHash;
                using (var stream = File.OpenRead(assemblyPath))
                using (var digest = SHA256.Create())
                    actualHash = BitConverter.ToString(digest.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                if (actualHash != SupportedHash)
                {
                    Debug.LogWarning("[RealFuelsSymmetryFix] Disabled: unsupported RealFuels binary (SHA-256 " + actualHash + ").");
                    return;
                }
                SymmetryWindowFix.Install(harmony);
                Debug.Log("[RealFuelsSymmetryFix] Enabled for RealFuels 15.16.1: one engine configuration window owner per symmetry group.");
            }
            catch (Exception exception)
            {
                harmony.UnpatchAll(SymmetryWindowFix.HarmonyId);
                Debug.LogError("[RealFuelsSymmetryFix] Disabled: " + exception);
            }
            finally
            {
                Destroy(this);
            }
        }
    }
}
