using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RealFuels;
using RealFuelsSymmetryFix;

internal static class RegressionTests
{
    private static int assertions;
    private static void Check(bool condition, string message)
    {
        ++assertions;
        if (!condition) throw new Exception(message);
    }
    private static ModuleEngineConfigsBase[] Group(int count, uint firstId = 100, int slots = 1)
    {
        var parts = Enumerable.Range(0, count).Select(index => new Part { persistentId = firstId + (uint)index }).ToArray();
        foreach (var part in parts)
        {
            part.symmetryCounterparts.AddRange(parts.Where(other => other != part));
            for (int slot = 0; slot < slots; ++slot)
            {
                var module = new ModuleEngineConfigsBase { part = part, engineID = "engine" + slot, moduleIndex = slot };
                part.Modules.Add(module);
                module.OnStartFinished(PartModule.StartState.Editor);
            }
        }
        return parts.Select(part => (ModuleEngineConfigsBase)part.Modules[0]).ToArray();
    }
    private static void Click(ModuleEngineConfigsBase source)
    {
        bool previous = source.showRFGUI;
        source.showRFGUI = !previous;
        var field = source.Fields[nameof(source.showRFGUI)];
        field.uiControlEditor.onFieldChanged?.Invoke(field, previous);
        if (field.uiControlEditor.affectSymCounterparts != UI_Scene.None)
            foreach (var other in source.part.symmetryCounterparts)
                ((ModuleEngineConfigsBase)other.Modules[0]).showRFGUI = source.showRFGUI;
    }
    private static void Frame(IEnumerable<ModuleEngineConfigsBase> modules)
    {
        EngineConfigGUI.Drawn.Clear();
        foreach (var module in modules) module.OnGUI();
    }
    private static IEnumerable<ModuleEngineConfigsBase[]> Orders(ModuleEngineConfigsBase[] modules)
    {
        yield return modules;
        yield return modules.Reverse().ToArray();
        for (int offset = 1; offset < modules.Length; ++offset)
            yield return modules.Skip(offset).Concat(modules.Take(offset)).ToArray();
    }
    private static void AssertVisible(ModuleEngineConfigsBase[] group, bool visible)
    {
        Check(group.All(module => module.showRFGUI == visible), "Symmetry button states diverged.");
        Check(EngineConfigGUI.Drawn.Count == (visible ? 1 : 0), "Unexpected number of visible windows.");
        if (visible) Check(EngineConfigGUI.Drawn[0] == group[0], "A sibling rendered instead of the lowest-ID owner.");
    }
    public static void Main()
    {
        // Establish that the fixture exposes the original bug before patching it.
        var baseline = Group(4);
        Click(baseline[3]);
        Frame(baseline);
        Frame(baseline);
        Check(EngineConfigGUI.Drawn.Count == 0, "The unpatched fixture did not reproduce the bug.");
        ModuleEngineConfigsBase.Reset();

        var harmony = new Harmony(SymmetryWindowFix.HarmonyId);
        SymmetryWindowFix.Install(harmony);
        Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(ModuleEngineConfigsBase), "OnGUI")).Owners.Contains(SymmetryWindowFix.HarmonyId),
            "The real Harmony library did not install the OnGUI patch.");
        foreach (int count in new[] { 1, 2, 3, 4, 6, 8 })
        {
            for (int clicked = 0; clicked < count; ++clicked)
            {
                for (int order = 0; order < count + 1; ++order)
                {
                    ModuleEngineConfigsBase.Reset();
                    var group = Group(count);
                    var drawOrder = Orders(group).ElementAt(order);
                    for (int cycle = 0; cycle < 3; ++cycle)
                    {
                        Click(group[clicked]);
                        Frame(drawOrder); Frame(drawOrder);
                        AssertVisible(group, true);
                        Click(group[(clicked + 1) % count]);
                        Frame(drawOrder); Frame(drawOrder);
                        AssertVisible(group, false);
                    }
                    Click(group[clicked]);
                    Frame(drawOrder);
                    group[0].TestGui.closeOnDraw = true;
                    Frame(drawOrder); Frame(drawOrder);
                    AssertVisible(group, false);
                    foreach (var module in group) module.ShowPaw(true);
                    Frame(drawOrder);
                    AssertVisible(group, false);
                    Click(group[clicked]);
                    Frame(drawOrder); Frame(drawOrder);
                    AssertVisible(group, true);
                }
            }
        }

        ModuleEngineConfigsBase.Reset();
        var firstGroup = Group(4);
        foreach (var module in firstGroup) module.ShowPaw(false);
        Frame(firstGroup);
        AssertVisible(firstGroup, false);
        foreach (var module in firstGroup) module.ShowPaw(true);
        Frame(firstGroup); Frame(firstGroup);
        AssertVisible(firstGroup, true);
        var secondGroup = Group(2, 200);
        Click(secondGroup[1]);
        Frame(secondGroup.Concat(firstGroup)); Frame(firstGroup.Concat(secondGroup));
        Check(firstGroup.All(module => !module.showRFGUI) && secondGroup.All(module => module.showRFGUI), "Switching groups failed.");
        foreach (var module in secondGroup) module.DismissPaw();
        Frame(firstGroup.Concat(secondGroup));
        Check(EngineConfigGUI.Drawn.Count == 0, "PAW dismissal left a window open.");

        ModuleEngineConfigsBase.Reset();
        var dual = Group(2, 300, 2);
        var secondSlot = (ModuleEngineConfigsBase)dual[1].part.Modules[1];
        Click(secondSlot);
        Frame(dual.SelectMany(module => module.part.Modules.Cast<ModuleEngineConfigsBase>()));
        Check(EngineConfigGUI.Drawn.Single() == dual[0].part.Modules[1], "Multi-engine module slots were mixed.");
        Check(dual.All(module => !module.showRFGUI), "Opening one engine affected another module slot.");

        ModuleEngineConfigsBase.Reset();
        var migrating = Group(2, 400);
        Click(migrating[1]); Frame(migrating);
        migrating[0].TestGui.editorLocked = true;
        migrating[1].part.persistentId = 399;
        Frame(migrating); Frame(migrating.Reverse());
        Check(EngineConfigGUI.Drawn.Single() == migrating[1], "Window ownership did not follow a symmetry ID change.");
        Check(!migrating[0].TestGui.editorLocked, "The old owner retained its editor input lock.");

        ModuleEngineConfigsBase.Reset();
        var rebound = Group(2, 500);
        var oldControl = rebound[1].Fields[nameof(ModuleEngineConfigsBase.showRFGUI)].uiControlEditor;
        var copiedControl = new UI_Control { onFieldChanged = oldControl.onFieldChanged };
        rebound[1].Fields[nameof(ModuleEngineConfigsBase.showRFGUI)].uiControlEditor = copiedControl;
        Frame(rebound);
        SymmetryWindowFix.BindControl(rebound[1]);
        Check(copiedControl.onFieldChanged.GetInvocationList().Length == 1, "A copied control acquired duplicate callbacks.");
        Click(rebound[1]); Frame(rebound); Frame(rebound);
        AssertVisible(rebound, true);

        HighLogic.LoadedSceneIsEditor = false;
        Check(SymmetryWindowFix.BeforeGui(migrating[0]), "The patch intercepted a flight-scene callback.");
        HighLogic.LoadedSceneIsEditor = true;
        harmony.UnpatchAll(SymmetryWindowFix.HarmonyId);
        Console.WriteLine("PASS: " + assertions + " regression assertions using Harmony " + typeof(Harmony).Assembly.GetName().Version);
    }
}
