using System;
using BepInEx;
using BepInEx.Preloader.RuntimeFixes;

namespace BepInEx.Preloader
{
    public static class RuntimeInitializer
    {
        public static Exception Initialize()
        {
            global::BepInEx.Preloader.Preloader.InitializeHarmonyForAndroid();
            ConsoleManager.Initialize(false);
            global::BepInEx.Preloader.Preloader.AllocateConsole();
            if (!global::BepInEx.Preloader.Preloader.ConfigApplyRuntimePatches.Value)
            {
                return null;
            }
            Utility.TryDo(() => HarmonyInteropFix.Apply(), out Exception runtimePatchException);
            return runtimePatchException;
        }
    }
}
