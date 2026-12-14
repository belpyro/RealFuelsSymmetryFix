// Managed stand-ins for native KSP objects. The window ownership transitions
// below reproduce RealFuels 15.16.1; the real Harmony library applies the patch.
// Adapted RealFuels portions retain the upstream license; see tests/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

public delegate void Callback<TFirst, TSecond>(TFirst first, TSecond second);
public enum UI_Scene { None, Editor, Flight, All }
public sealed class UI_Control
{
    public UI_Scene affectSymCounterparts = UI_Scene.All;
    public Callback<BaseField, object> onFieldChanged;
}
public sealed class BaseField
{
    public object host;
    public UI_Control uiControlEditor = new UI_Control();
}
public class PartModule
{
    public enum StartState { Editor }
    public Part part;
    public readonly Dictionary<string, BaseField> Fields = new Dictionary<string, BaseField>();
}
public sealed class Part
{
    public uint persistentId;
    public readonly List<Part> symmetryCounterparts = new List<Part>();
    public readonly List<PartModule> Modules = new List<PartModule>();
}
public static class HighLogic { public static bool LoadedSceneIsEditor = true; }
public sealed class EditorLogic { public static EditorLogic fetch = new EditorLogic(); }

namespace RealFuels
{
    public sealed class EngineConfigGUI
    {
        private readonly ModuleEngineConfigsBase module;
        internal bool closeOnDraw;
        internal bool editorLocked;
        internal static readonly List<ModuleEngineConfigsBase> Drawn = new List<ModuleEngineConfigsBase>();
        public EngineConfigGUI(ModuleEngineConfigsBase owner) { module = owner; }
        public void OnGUI()
        {
            if (!module.showRFGUI || !module.isMaster || !HighLogic.LoadedSceneIsEditor)
            {
                EditorUnlock();
                return;
            }
            if (module.part.symmetryCounterparts.Any(other => other.persistentId < module.part.persistentId))
                return;
            Drawn.Add(module);
            if (closeOnDraw)
            {
                closeOnDraw = false;
                module.CloseWindow();
            }
        }
        private void EditorUnlock() { editorLocked = false; }
    }

    public class ModuleEngineConfigsBase : PartModule
    {
        public bool showRFGUI;
        public bool isMaster = true;
        public string engineID = "";
        public int moduleIndex = -1;
        private bool userClosedWindow;
        private static ModuleEngineConfigsBase currentlyOpenGUI;
        private bool lastShowRFGUI;
        private readonly EngineConfigGUI _gui;
        internal EngineConfigGUI TestGui { get { return _gui; } }
        public ModuleEngineConfigsBase()
        {
            _gui = new EngineConfigGUI(this);
            Fields.Add(nameof(showRFGUI), new BaseField { host = this });
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnStartFinished(StartState state) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnGUI()
        {
            if (isMaster && HighLogic.LoadedSceneIsEditor)
            {
                if (showRFGUI && !lastShowRFGUI)
                {
                    userClosedWindow = false;
                    if (currentlyOpenGUI != null && currentlyOpenGUI != this)
                        currentlyOpenGUI.showRFGUI = false;
                    currentlyOpenGUI = this;
                }
                else if (!showRFGUI && lastShowRFGUI)
                {
                    if (currentlyOpenGUI == this)
                        currentlyOpenGUI = null;
                }
                lastShowRFGUI = showRFGUI;
                _gui.OnGUI();
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void CloseWindow()
        {
            showRFGUI = false;
            userClosedWindow = true;
            if (currentlyOpenGUI == this)
                currentlyOpenGUI = null;
        }
        internal void ShowPaw(bool autoOpen)
        {
            if (part.symmetryCounterparts.Any(other => other.persistentId < part.persistentId)
                || userClosedWindow || !autoOpen)
                return;
            if (currentlyOpenGUI != null && currentlyOpenGUI != this)
                currentlyOpenGUI.showRFGUI = false;
            showRFGUI = isMaster;
            if (isMaster)
                currentlyOpenGUI = this;
        }
        internal void DismissPaw()
        {
            showRFGUI = false;
            if (currentlyOpenGUI == this)
                currentlyOpenGUI = null;
        }
        internal static void Reset() { currentlyOpenGUI = null; EngineConfigGUI.Drawn.Clear(); }
    }
}
