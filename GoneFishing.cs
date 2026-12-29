using Il2CppInterop.Runtime;
using RedLoader;
using SonsSdk;
using SonsSdk.Attributes;
using UnityEngine;
using UnityEngine.Rendering;
using Cameras = Il2CppSystem.Collections.Generic.List<UnityEngine.Camera>;

namespace GoneFishing;

public class GoneFishing : SonsMod, ICustomSaveable<Rod.Data>, IOnBeforeLoadSaveReceiver
{
    // Only on the official RedLoader (OfficialLoader.cs): on Modstoke the mod is not registered at all.
    protected override void OnPreSupportModule() => OfficialLoader.Check("Gone Fishing");

    static int _world = -1, _ticked = -1;
    static bool _hooked;
    bool _setup;
    static Il2CppSystem.Action<ScriptableRenderContext, Cameras> _render;

    public GoneFishing()
    {
        HarmonyPatchAll = true;
        OnWorldUpdatedCallback = () => _world = Time.frameCount;
    }

    public string Name => "GoneFishing";
    public bool IncludeInPlayerSave => true;
    public Rod.Data Save() => Rod.Saved;
    public void Load(Rod.Data data) => Rod.Saved = data ?? new Rod.Data();

    protected override void OnSdkInitialized()
    {
        if (OfficialLoader.Missing) return;
        Setup();
    }

    public void OnBeforeLoadSave()
    {
        if (OfficialLoader.Missing) return;
        Setup();
        Catalog.Register();
    }

    void Setup()
    {
        if (_setup) return;
        _setup = true;
        Catalog.Register();
        // (A new game or a save picked on the death screen goes straight to the loading scene, never by the title.)
        SdkEvents.OnSonsSceneInitialized.Subscribe(s => { if (s == ESonsScene.Game) return; Rod.Clear(); Rod.Saved = new Rod.Data(); Net.Clear(); });
        SonsSaveTools.Register(this);
        SonsSdk.Networking.Packets.Register(Net.Event);
        GlobalEvents.OnLateUpdate.Subscribe(() => { Safe(Catalog.Tick); if (!_hooked) Tick(); });
        try
        {
            _render = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ScriptableRenderContext, Cameras>>(new System.Action<ScriptableRenderContext, Cameras>((_, _) =>
            {
                _hooked = true;
                Tick();
            }));
            RenderPipelineManager.add_beginContextRendering(_render);
        }
        catch (System.Exception e) { RLog.Warning("[GoneFishing] render hook unavailable, using LateUpdate: " + e.Message); }
    }

    static void Tick()
    {
        if (_world != Time.frameCount || _ticked == Time.frameCount) return;
        _ticked = Time.frameCount;
        Safe(Rod.Tick);
        Safe(Net.Tick);
    }

    static readonly System.Collections.Generic.HashSet<string> Seen = new();

    static void Safe(System.Action a)
    {
        try { a(); } catch (System.Exception e) { Err(e); }
    }

    // Logs each distinct error once.
    internal static void Err(System.Exception e)
    {
        if (Seen.Add(e.Message)) RLog.Error("[GoneFishing] " + e);
    }

    protected override void OnGameStart()
    {
        if (OfficialLoader.Missing) return;
        Setup();
        Catalog.Init();
    }

    [DebugCommand("givefishing")]
    static void Give(string args) => Catalog.Give();
}
