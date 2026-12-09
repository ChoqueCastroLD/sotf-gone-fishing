using FMOD.Studio;
using FMODUnity;
using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GoneFishing;

public class Tackle
{
    public const string Cast = "event:/player/actions/casting_fishing_line";
    public const string Whoosh = "event:/player/foley/whoosh/stick_whoosh";
    public const string Plop = "event:/SotF Events/world_objects/GolfBall_Impact";
    public const string SplashSmall = "event:/physics/water/water_impact_small";
    public const string SplashSoft = "event:/physics/water/water_impact_soft";
    public const string JumpIn = "event:/SotF Events/Ambient/Animals/Fish/fish_jump_in";
    public const string JumpOut = "event:/SotF Events/Ambient/Animals/Fish/fish_jump_out";
    public const string Reel = "event:/player/foley/climb/rope_slide";
    public const string Strain = "event:/player/foley/climb/climb_strain";
    public const string Snap = "event:/SotF Events/player sounds/Crafting/Arrows/crafting_arrow_snap_stick";
    public const string Flap = "event:/ambient/fauna/fish_flapping";
    public const string Pickup = "event:/SotF Events/player sounds/Inv/Pickups/pickup_Fish";
    public const string TieBall = "event:/SotF Events/player sounds/Inv/Pickups/pickup_GolfBall";
    public static readonly int Water = LayerMask.NameToLayer("Water");
    const int Arc = 20;

    static Crest.SampleHeightHelper _waves;
    readonly LineRenderer _line;
    readonly Material _material;
    readonly Transform _bobber;
    Transform _fish, _bait;
    int _fishId, _baitId;
    bool _baitFit;
    Vector3 _mouth;

    public Tackle()
    {
        _line = Object.Instantiate(ItemDatabaseManager.ItemById(474)._heldPrefab.GetComponent<RangedWeapon>()._trajectoryPathPrefab).GetComponent<LineRenderer>();
        _line.name = "FishingLine";
        _line.useWorldSpace = true;
        _line.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 1));
        _material = _line.material;
        Object.DontDestroyOnLoad(_line.gameObject);
        _bobber = Model(524, 2.2f);
        Hide();
    }

    public bool Valid => _line && _bobber;

    static readonly Dictionary<string, RenderTexture> Tinted = new();

    public static void Paint(Material m, Color c)
    {
        if (m.GetTexture("_BaseColorMap") is not { } src || src.TryCast<RenderTexture>() != null) return;
        var key = src.name + c;
        if (!Tinted.TryGetValue(key, out var rt) || !rt)
        {
            rt = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt, new Material(Shader.Find("UI/Default")) { color = c / Mathf.Max(1, c.maxColorComponent) });
            Object.DontDestroyOnLoad(rt);
            Tinted[key] = rt;
        }
        m.SetTexture("_BaseColorMap", rt);
        m.SetFloat("_albedoMultiplier", m.GetFloat("_albedoMultiplier") * Mathf.Clamp(c.maxColorComponent, 1, 1.25f));
    }

    public static Transform Model(int id, float scale, Transform parent = null)
    {
        var root = new GameObject("GoneFishing" + id).transform;
        if (parent) root.SetParent(parent, false);
        else Object.DontDestroyOnLoad(root.gameObject);
        var prefab = ItemTools.GetPickupPrefab(id);
        var pickup = prefab ? prefab.GetComponent<PickUp>() : null;
        if (pickup && pickup._itemRenderable) Object.Instantiate(pickup._itemRenderable.gameObject, root).SetActive(true);
        root.localScale = Vector3.one * scale;
        Strip(root, true);
        return root;
    }

    public static Bounds Local(Transform root)
    {
        var bounds = new Bounds();
        var first = true;
        void Add(Transform t, Mesh mesh)
        {
            if (!mesh) return;
            var b = mesh.bounds;
            for (var i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2 - Vector3.one);
                var p = root.InverseTransformPoint(t.TransformPoint(corner));
                if (first) bounds = new Bounds(p, Vector3.zero);
                else bounds.Encapsulate(p);
                first = false;
            }
        }
        foreach (var f in root.GetComponentsInChildren<MeshFilter>()) if (f.GetComponent<Renderer>() is { enabled: true }) Add(f.transform, f.sharedMesh);
        foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>()) if (s.enabled) Add(s.transform, s.sharedMesh);
        return bounds;
    }

    public static Vector3 LongAxis(Bounds b)
    {
        var e = b.extents;
        return e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
    }

    public static void Fit(Transform root, float meters)
    {
        var size = Local(root).size;
        var s = root.parent ? root.parent.lossyScale : Vector3.one;
        var k = meters / Mathf.Max(0.001f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
        root.localScale = new Vector3(k / s.x, k / s.y, k / s.z);
    }

    static void HangFromTop(Transform root, int id)
    {
        Vector3 top, bottom;
        var prefab = ItemTools.GetPickupPrefab(id);
        var cap = prefab ? prefab.GetComponentInChildren<CapsuleCollider>(true) : null;
        if (cap)
        {
            var axis = Vector3.zero;
            axis[cap.direction] = cap.height / 2;
            top = prefab.transform.InverseTransformPoint(cap.transform.TransformPoint(cap.center + axis));
            bottom = prefab.transform.InverseTransformPoint(cap.transform.TransformPoint(cap.center - axis));
        }
        else
        {
            var f = root.GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh && m.GetComponent<Renderer>() is { enabled: true }).OrderByDescending(m => m.sharedMesh.bounds.size.sqrMagnitude).FirstOrDefault();
            if (!f) return;
            var b = f.sharedMesh.bounds;
            var axis = b.extents.x >= b.extents.y && b.extents.x >= b.extents.z ? new Vector3(b.extents.x, 0, 0) : b.extents.y >= b.extents.z ? new Vector3(0, b.extents.y, 0) : new Vector3(0, 0, b.extents.z);
            top = root.InverseTransformPoint(f.transform.TransformPoint(b.center + axis));
            bottom = root.InverseTransformPoint(f.transform.TransformPoint(b.center - axis));
        }
        var r = Quaternion.FromToRotation(bottom - top, Vector3.down);
        for (var i = 0; i < root.childCount; i++)
        {
            var c = root.GetChild(i);
            c.localPosition = r * (c.localPosition - top);
            c.localRotation = r * c.localRotation;
        }
    }

    public void Draw(Vector3[] rod, Vector3 lure, Vector3 hook, int bait, float tension, bool slack, bool bobber, float winning)
    {
        Strip(_bobber);
        if (Time.frameCount % 20 == 0) foreach (var r in _bobber.GetComponentsInChildren<Renderer>()) Paint(r.material, new Color(0.85f, 0.05f, 0.03f));
        _line.gameObject.SetActive(true);
        _bobber.gameObject.SetActive(bobber);
        _bobber.position = lure;
        _bobber.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.9f) * 9f, 0, Mathf.Cos(Time.time * 1.4f) * 9f);
        _line.positionCount = rod.Length + Arc + 1;
        for (var i = 0; i < rod.Length; i++) _line.SetPosition(i, rod[i]);
        var tip = rod[^1];
        var sag = slack ? Vector3.Distance(tip, lure) * 0.07f * (1 - tension) : 0f;
        for (var i = 1; i <= Arc; i++)
        {
            var t = i / (float)Arc;
            _line.SetPosition(rod.Length - 1 + i, Vector3.Lerp(tip, lure, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * sag);
        }
        _line.SetPosition(rod.Length + Arc, hook);
        if (bait != _baitId || !_bait)
        {
            if (_bait) Object.Destroy(_bait.gameObject);
            _bait = null;
            if (bait > 0) _bait = Model(bait, 1);
            _baitFit = false;
            _baitId = bait;
        }
        if (_bait)
        {
            Strip(_bait, !_baitFit);
            if (!_baitFit && Local(_bait).size.sqrMagnitude > 0)
            {
                _baitFit = true;
                HangFromTop(_bait, bait);
                Fit(_bait, bait == 480 ? 0.45f : bait == 433 ? 0.14f : 0.08f);
            }
            _bait.position = hook;
            _bait.rotation = Quaternion.FromToRotation(Vector3.down, hook - lure);
        }
        _line.widthMultiplier = 0.01f + tension * 0.008f;
        var color = Tint(tension);
        if (tension < 0.9f) color = Color.Lerp(color, new Color(0.35f, 1f, 0.4f, 0.95f), winning * 0.85f);
        _material.SetColor("_UnlitColor", color);
    }

    public static Color Tint(float t)
    {
        var c = t < 0.55f ? Color.Lerp(new Color(0.95f, 0.95f, 0.9f), new Color(1f, 0.85f, 0.1f), t / 0.55f)
            : t < 0.8f ? Color.Lerp(new Color(1f, 0.85f, 0.1f), new Color(1f, 0.45f, 0.05f), (t - 0.55f) / 0.25f)
            : Color.Lerp(new Color(1f, 0.45f, 0.05f), new Color(1f, 0.05f, 0.02f), (t - 0.8f) / 0.15f);
        if (t >= 0.95f && Time.time % 0.2f < 0.1f) c = new Color(1f, 0.6f, 0.6f);
        c.a = 0.95f;
        return c;
    }

    public void Fish(int id, Vector3 position, Vector3 forward, float scale, float roll = 0, bool mouth = false)
    {
        if (_fishId != id || !_fish)
        {
            if (_fish) Object.Destroy(_fish.gameObject);
            _fish = Model(id, 1);
            _mouth = default;
            _fishId = id;
        }
        if (_mouth == default)
        {
            var b = Local(_fish);
            _mouth = new Vector3(b.center.x, b.center.y, b.max.z);
        }
        _fish.gameObject.SetActive(true);
        Strip(_fish);
        _fish.localScale = Vector3.one * scale;
        if (!mouth) forward.y *= 0.5f;
        if (forward.sqrMagnitude > 0.0001f) _fish.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(0, 0, roll);
        _fish.position = mouth ? position - _fish.rotation * (_mouth * scale) : position;
    }

    public static Vector3 Hang(Vector3 anchor, Vector3 point, float length) => anchor + (point + Vector3.down * Time.deltaTime * 3f - anchor).normalized * length;

    public static float Surface(Vector3 point, float fallback)
    {
        if (Crest.OceanRenderer.Instance)
        {
            _waves ??= new Crest.SampleHeightHelper();
            _waves.Init(point, 0.3f, true, null);
            if (_waves.Sample(out float height) && Mathf.Abs(height - fallback) < 1.5f) return height;
        }
        return fallback + Mathf.Sin(Time.time * 1.7f + point.x) * 0.025f + Mathf.Sin(Time.time * 2.9f + point.z) * 0.015f;
    }

    public static void Strip(Transform root, bool now = false)
    {
        if (!now && Time.frameCount % 20 != 0) return;
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        foreach (var r in root.GetComponentsInChildren<Rigidbody>()) Object.Destroy(r);
        foreach (var m in root.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials)) if (m && m.HasProperty("_range")) m.SetFloat("_range", 0);
    }

    public void HideFish()
    {
        if (_fish) _fish.gameObject.SetActive(false);
    }

    public void Hide()
    {
        if (_line) _line.gameObject.SetActive(false);
        if (_bobber) _bobber.gameObject.SetActive(false);
        if (_bait) Object.Destroy(_bait.gameObject);
        HideFish();
    }

    public void Destroy()
    {
        Hide();
        if (_line) Object.Destroy(_line.gameObject);
        if (_bobber) Object.Destroy(_bobber.gameObject);
        if (_fish) Object.Destroy(_fish.gameObject);
    }

    public static void Splash(Vector3 point, bool big)
    {
        Ripple(point);
        Sound(big ? JumpOut : SplashSoft, point);
    }

    public static void Ripple(Vector3 point) => ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.WaterImpact, point, Quaternion.LookRotation(Vector3.up), Vector3.zero, false);

    public static void Sound(string path, Vector3 position)
    {
        if (!string.IsNullOrEmpty(path) && FMOD_StudioSystem.TryGetInstance(out var fmod, false)) fmod.PlayOneShot(path, position, null);
    }

    public static void PickupSound(int id, Vector3 position)
    {
        var prefab = ItemTools.GetPickupPrefab(id);
        var pickup = prefab ? prefab.GetComponent<PickUp>() : null;
        Sound(pickup && !string.IsNullOrEmpty(pickup._onPickupAudioEvent) ? pickup._onPickupAudioEvent : Pickup, position);
    }

    public static EventInstance Loop(EventInstance current, bool on, Vector3 position, float pitch)
    {
        if (!on)
        {
            if (current.isValid())
            {
                current.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
                current.release();
            }
            return default;
        }
        if (!current.isValid() && FMOD_StudioSystem.TryGetInstance(out var fmod, false))
        {
            current = fmod.GetEvent(Reel);
            current.start();
        }
        current.set3DAttributes(RuntimeUtils.To3DAttributes(position));
        current.setPitch(pitch);
        return current;
    }

    public static bool WaterAt(Vector3 point, out float surface)
    {
        var n = Physics.RaycastNonAlloc(point + Vector3.up * 25f, Vector3.down, Hits, 60f, ~0, QueryTriggerInteraction.Collide);
        var hit = default(RaycastHit);
        var best = float.MaxValue;
        // Same pick as Nearest, without the allocations: this runs every frame of a fight.
        for (var i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.distance < best && Counts(h, null)) { best = h.distance; hit = h; }
        }
        surface = hit.point.y;
        return hit.collider && hit.collider.gameObject.layer == Water;
    }

    static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> Hits = new(128);

    static bool Counts(RaycastHit h, Transform ignore) => (h.collider.gameObject.layer == Water || !h.collider.isTrigger) && (!ignore || !h.collider.transform.IsChildOf(ignore)) && !h.collider.transform.root.name.StartsWith("GoneFishing");

    public static RaycastHit Nearest(IEnumerable<RaycastHit> hits, Transform ignore) => hits
        .Where(h => Counts(h, ignore))
        .OrderBy(h => h.distance)
        .FirstOrDefault();
}
