using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RealFuels;

namespace RealFuelsSymmetryFix
{
    internal static class SymmetryWindowFix
    {
        internal const string HarmonyId = "belpyro.realfuels.symmetry-window";
        private static readonly ConditionalWeakTable<UI_Control, object> BoundControls =
            new ConditionalWeakTable<UI_Control, object>();
        private static readonly FieldInfo CurrentWindow = RequiredField("currentlyOpenGUI", typeof(ModuleEngineConfigsBase));
        private static readonly FieldInfo UserClosed = RequiredField("userClosedWindow", typeof(bool));
        private static readonly FieldInfo LastShow = RequiredField("lastShowRFGUI", typeof(bool));
        private static readonly FieldInfo GuiField = RequiredField("_gui", typeof(EngineConfigGUI));
        private static readonly MethodInfo Unlock = AccessTools.DeclaredMethod(typeof(EngineConfigGUI), "EditorUnlock", Type.EmptyTypes)
            ?? throw new MissingMethodException("EngineConfigGUI.EditorUnlock");

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(RequiredMethod("OnStartFinished", typeof(PartModule.StartState)),
                postfix: new HarmonyMethod(typeof(SymmetryWindowFix), nameof(BindControl)));
            harmony.Patch(RequiredMethod("OnGUI"),
                prefix: new HarmonyMethod(typeof(SymmetryWindowFix), nameof(BeforeGui)),
                postfix: new HarmonyMethod(typeof(SymmetryWindowFix), nameof(AfterGui)));
            harmony.Patch(RequiredMethod("CloseWindow"),
                postfix: new HarmonyMethod(typeof(SymmetryWindowFix), nameof(AfterClose)));
        }

        private static FieldInfo RequiredField(string fieldName, Type fieldType)
        {
            var field = AccessTools.DeclaredField(typeof(ModuleEngineConfigsBase), fieldName);
            if (field == null || field.FieldType != fieldType)
                throw new MissingFieldException("ModuleEngineConfigsBase." + fieldName);
            return field;
        }

        private static MethodInfo RequiredMethod(string methodName, params Type[] parameterTypes)
        {
            return AccessTools.DeclaredMethod(typeof(ModuleEngineConfigsBase), methodName, parameterTypes)
                ?? throw new MissingMethodException("ModuleEngineConfigsBase." + methodName);
        }

        // Match the module slot, not just the first engine on a multi-engine part.
        private static ModuleEngineConfigsBase Counterpart(ModuleEngineConfigsBase source, Part targetPart)
        {
            if (source == null || source.part == null || targetPart == null)
                return null;
            for (int slot = 0; slot < source.part.Modules.Count; ++slot)
            {
                if (!ReferenceEquals(source.part.Modules[slot], source))
                    continue;
                if (slot >= targetPart.Modules.Count)
                    return null;
                var candidate = targetPart.Modules[slot] as ModuleEngineConfigsBase;
                return candidate != null && candidate.GetType() == source.GetType()
                    && candidate.engineID == source.engineID && candidate.moduleIndex == source.moduleIndex
                    ? candidate : null;
            }
            return null;
        }

        internal static ModuleEngineConfigsBase Owner(ModuleEngineConfigsBase module)
        {
            if (module == null || module.part == null)
                return module;
            Part ownerPart = module.part;
            foreach (var counterpartPart in module.part.symmetryCounterparts)
                if (counterpartPart != null && counterpartPart.persistentId < ownerPart.persistentId)
                    ownerPart = counterpartPart;
            // Use the same part ID rule as RealFuels' renderer. If the matching
            // module is missing, leave the original behavior in place.
            return ReferenceEquals(ownerPart, module.part) ? module : Counterpart(module, ownerPart);
        }

        internal static void BindControl(ModuleEngineConfigsBase __instance)
        {
            if (!HighLogic.LoadedSceneIsEditor || __instance == null || !__instance.isMaster)
                return;
            var control = __instance.Fields[nameof(ModuleEngineConfigsBase.showRFGUI)]?.uiControlEditor;
            if (control == null)
                return;
            object marker;
            if (BoundControls.TryGetValue(control, out marker))
                return;
            // KSP must not propagate the click again after our callback routes it.
            control.affectSymCounterparts = UI_Scene.None;
            // Copied parts may carry a copied delegate from their source control.
            control.onFieldChanged -= OnToggle;
            control.onFieldChanged += OnToggle;
            BoundControls.Add(control, new object());
        }

        private static void OnToggle(BaseField changedField, object previousValue)
        {
            var source = changedField.host as ModuleEngineConfigsBase;
            if (!HighLogic.LoadedSceneIsEditor || source == null || !source.isMaster)
                return;
            var owner = Owner(source);
            if (owner == null || !owner.isMaster)
                return;
            bool requested = source.showRFGUI;
            owner.showRFGUI = requested;
            // Force RealFuels to process this explicit request even after a
            // symmetry edit changed which module owns the window.
            LastShow.SetValue(owner, !requested);
            if (requested)
                UserClosed.SetValue(owner, false);
            Synchronize(owner);
        }

        internal static bool BeforeGui(ModuleEngineConfigsBase __instance)
        {
            if (!HighLogic.LoadedSceneIsEditor || __instance == null || !__instance.isMaster)
                return true;
            BindControl(__instance);
            var owner = Owner(__instance);
            if (owner == null || !owner.isMaster)
                return true;
            var current = CurrentWindow.GetValue(null) as ModuleEngineConfigsBase;
            if (current != null && !ReferenceEquals(current, owner) && ReferenceEquals(Owner(current), owner))
            {
                // A symmetry edit can change the lowest ID while the window is
                // open. Release the old GUI's input lock before transferring it.
                var oldGui = GuiField.GetValue(current);
                if (oldGui != null && EditorLogic.fetch != null)
                    Unlock.Invoke(oldGui, null);
                owner.showRFGUI = current.showRFGUI;
                UserClosed.SetValue(owner, UserClosed.GetValue(current));
                CurrentWindow.SetValue(null, owner);
            }
            // Suppress ownership bookkeeping as well as rendering on siblings.
            return ReferenceEquals(__instance, owner);
        }

        internal static void AfterGui(ModuleEngineConfigsBase __instance)
        {
            if (HighLogic.LoadedSceneIsEditor && __instance != null && __instance.isMaster
                && ReferenceEquals(Owner(__instance), __instance))
                Synchronize(__instance);
        }

        internal static void AfterClose(ModuleEngineConfigsBase __instance)
        {
            if (HighLogic.LoadedSceneIsEditor && __instance != null)
                Synchronize(__instance);
        }

        private static void Synchronize(ModuleEngineConfigsBase owner)
        {
            if (owner.part == null)
                return;
            bool closed = (bool)UserClosed.GetValue(owner);
            foreach (var counterpartPart in owner.part.symmetryCounterparts)
            {
                var sibling = Counterpart(owner, counterpartPart);
                if (sibling == null)
                    continue;
                sibling.showRFGUI = owner.showRFGUI;
                UserClosed.SetValue(sibling, closed);
                LastShow.SetValue(sibling, owner.showRFGUI);
            }
        }
    }
}
