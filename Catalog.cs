using Endnight.Rendering;
using HarmonyLib;
using Sons.Crafting;
using Sons.Gameplay;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Weapon;
using Sons.Player;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GoneFishing;

public static class Catalog
{
    public const int RodId = 7400;
    public const int FishId = 436;
    const int StickId = 392;
    public const int GolfBallId = 524;
    const int WireId = 418;
    const int DuctTapeId = 419;
    const int PickupEntity = 7400400;
    const int DeerHeadId = 651;

    public record Species(int Id, string Name, string Description, Color Tint, float Scale, int Weight, float MinKg, float MaxKg);

    public static readonly Species[] Rare =
    {
        new(7401, "Golden Trout", "A shining golden trout. Rare enough to hang on a trophy mount.", new Color(1.6f, 1.15f, 0.25f), 1.1f, 1, 1.5f, 3.5f),
        new(7402, "Giant Catfish", "A huge, old catfish. It belongs on a wall.", new Color(0.45f, 0.38f, 0.3f), 1.7f, 3, 6f, 12f),
        new(7403, "Albino Pike", "A pale pike with red eyes. Hang it on a trophy mount.", new Color(1.8f, 1.8f, 1.9f), 1.35f, 3, 3f, 7f),
        new(7404, "Mutant Fish", "Something is very wrong with this fish. Perfect for a trophy mount.", new Color(0.45f, 1.4f, 0.3f), 1.2f, 3, 2f, 6f),
    };

    static Transform _store;

    public static Species Of(int id) => Rare.FirstOrDefault(s => s.Id == id);

    public static void Register()
    {
        if (!ItemDatabaseManager._instance || ItemTools.IsItemRegistered(RodId)) return;
        _store = new GameObject("GoneFishingPrefabs").transform;
        _store.gameObject.SetActive(false);
        Object.DontDestroyOnLoad(_store.gameObject);

        var rod = Clone(StickId, RodId, "Improvised Rod", "");
        rod._maxAmount = 1;
        Name();
        rod._heldPrefab = Prefab(rod._heldPrefab, RodId, new Vector3(1, 1, 2.4f));
        foreach (var (s, i) in Rare.Select((s, i) => (s, i)))
        {
            var fish = Clone(FishId, s.Id, s.Name, s.Description);
            fish._isPerishable = false;
            // A plain fish can only be eaten, never held, and the trophy mount only takes what is in your hand
            // (its grab bag lists the game's own heads only). Like a head: left click holds it, right click still eats it.
            fish._type |= Sons.Items.Core.Types.Equippable;
            fish._uiData._leftClick = ItemUiData.LeftClickCommands.equip;
            fish._uiData._rightClick = ItemUiData.RightClickCommands.Eat;
            fish._heldPrefab = Prefab(fish._heldPrefab, s.Id, Vector3.one * s.Scale);
            fish._pickupPrefab = Prefab(fish._pickupPrefab, s.Id, Vector3.one * s.Scale);
            var entity = fish._pickupPrefab.GetComponent<BoltEntity>();
            entity._prefabId = PickupEntity + i;
            SonsSdk.Networking.EntityManager.RegisterPrefab(entity);
        }
    }

    static void Name()
    {
        var es = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale?.Identifier.Code?.StartsWith("es") == true;
        var (title, text) = es
            ? ("Caña improvisada", "Un palo con un carrete de alambre y una pelota de golf como flotador. Mantén para lanzar, toca para agitar el flotador y tira cuando se hunda. Gira contra el pez cuando tire. R cambia el cebo. E recoge la captura.")
            : ("Improvised Rod", "A stick with a wire reel and a golf ball bobber. Hold to cast, tap to twitch the bobber, strike when it goes under. Turn against the fish when it pulls. R changes bait. E takes your catch.");
        var ui = ItemDatabaseManager.ItemById(RodId)._uiData;
        ui._title = ui._titlePlural = title;
        ui._description = text;
        foreach (var (key, value) in new[] { ("", title), ("_PLURAL", title), ("_DESC", text) }) LocalizationTools.ItemsTable.AddEntry($"I_{RodId}{key}", value);
    }

    static ItemData Clone(int sourceId, int id, string name, string description)
    {
        var data = Object.Instantiate(ItemDatabaseManager.ItemById(sourceId));
        data.name = name + "ItemData";
        data._id = id;
        data._name = name.Replace(" ", "");
        data._editorName = name;
        var ui = data._uiData;
        ui._itemId = id;
        ui._title = name;
        ui._titlePlural = name;
        ui._translationKey = null;
        ui._description = description;
        ItemTools.RegisterItem(data);
        LocalizationTools.ItemsTable.AddEntry($"I_{id}_PLURAL", name);
        return data;
    }

    static Transform Prefab(Transform source, int id, Vector3 scale)
    {
        var clone = Object.Instantiate(source, _store);
        clone.name = source.name;
        var held = clone.GetComponent<HeldItemIdentifier>();
        if (held) held._itemId = id;
        var pickup = clone.GetComponent<PickUp>();
        if (pickup)
        {
            pickup._itemId = id;
            pickup._itemDataCached = null;
        }
        Mark(clone, id, scale);
        return clone;
    }

    static void Mark(Transform root, int id, Vector3 scale)
    {
        foreach (var r in root.GetComponentsInChildren<ItemRenderable>(true))
        {
            r._itemId = id;
            r.transform.localScale = Vector3.Scale(r.transform.localScale, scale);
        }
    }

    public static void Init()
    {
        Register();
        if (!LocalPlayer.Inventory) return;
        Name();
        Props(LocalPlayer.Inventory.InventoryProps);
        Group(RodId, StickId, new Vector3(0, 0.06f, 0), new Vector3(1, 1, 1.4f));
        for (var i = 0; i < Rare.Length; i++)
        {
            Group(Rare[i].Id, FishId, new Vector3(0, 0.04f, 0.07f) * (i + 1), Vector3.one * Mathf.Min(Rare[i].Scale, 1.2f));
        }
        Recipe();
    }

    static void Props(InventoryProps props)
    {
        if (!props) return;
        Prop(props, RodId, StickId);
        foreach (var s in Rare) Prop(props, s.Id, FishId);
    }

    [HarmonyPatch(typeof(Sons.Multiplayer.Client.CoopPlayerRemoteSetup), nameof(Sons.Multiplayer.Client.CoopPlayerRemoteSetup.AddHeldItem))]
    static class RemotePatch
    {
        // On an error the game still adds the held item as usual.
        static void Prefix(Sons.Multiplayer.Client.CoopPlayerRemoteSetup __instance)
        {
            try { Props(__instance._inventoryProps); }
            catch (Exception e) { GoneFishing.Err(e); }
        }
    }

    static void Prop(InventoryProps props, int id, int like)
    {
        var all = props._propDefinitions.ToArray();
        if (all.Any(d => d._itemId == id)) return;
        // Some props (a remote player's) have no entry to copy from: nothing to add then.
        var from = all.FirstOrDefault(d => d._itemId == like);
        if (from == null) return;
        props._propDefinitions.Add(new InventoryProps.PropDefinition { _heldLocator = from._heldLocator, _itemId = id });
    }

    static void Group(int id, int like, Vector3 offset, Vector3 scale)
    {
        if (ItemTools.GetInventoryLayoutItemGroup(id)) return;
        var group = Copy(ItemTools.GetInventoryLayoutItemGroup(like).gameObject, g =>
        {
            g.transform.localPosition += offset;
            var layout = g.GetComponent<InventoryLayoutItemGroup>();
            layout._itemId = id;
            layout._itemData = ItemDatabaseManager.ItemById(id);
            layout._startDisabled = false;
            Mark(g.transform, id, scale);
        });
        group.name = id + "LayoutGroup";
        group.SetActive(true);
    }

    static GameObject Copy(GameObject source, Action<GameObject> setup)
    {
        var active = source.activeSelf;
        source.SetActive(false);
        var copy = Object.Instantiate(source, source.transform.parent);
        source.SetActive(active);
        setup(copy);
        copy.SetActive(active);
        return copy;
    }

    static void Recipe()
    {
        var crafting = GameState.CraftingSystem;
        var ball = ItemDatabaseManager.ItemById(GolfBallId);
        ball._type |= Sons.Items.Core.Types.CraftingMaterial | Sons.Items.Core.Types.Craftable;
        ball._uiData._rightClick = ItemUiData.RightClickCommands.Combine;
        if (crafting.transform.Find("UnusedIngredientLayoutGroups/GolfBallIngredientLayoutGroup") is { } unused)
        {
            unused.SetParent(crafting._ingredientLayoutGroups, false);
            unused.gameObject.SetActive(true);
            _golf = unused.GetChild(0).GetComponent<IngredientLayoutItem>();
            _golf.transform.localPosition = new Vector3(-0.3f, 0.04f, 0.3f);
            if (crafting._isInitialized) crafting._ingredientLayoutItemGroups.Add(unused.GetComponent<IngredientLayoutItemGroup>());
        }
        // The recipe database can outlive the scene, the preview on the crafting mat does not: each is added only when missing.
        if (!crafting._recipeDatabase._recipes.ToArray().Any(r => r._resultingItems.Count > 0 && r._resultingItems[0].Id == RodId))
            new ItemTools.RecipeBuilder().AddIngredient(StickId, 2).AddIngredient(GolfBallId, 1).AddIngredient(WireId, 2).AddIngredient(DuctTapeId, 2).AddResult(RodId).Animation(ItemTools.CraftAnimations.CraftedSpear).BuildAndAdd();
        if (ItemTools.GetCraftingResultLayoutItemGroup(RodId)) return;
        var stick = ItemDatabaseManager.ItemById(StickId)._heldPrefab.GetComponentInChildren<ItemRenderable>(true)._baseRenderable;
        var result = Copy(ItemTools.GetCraftingResultLayoutItemGroup(474).gameObject, g =>
        {
            g.GetComponent<CraftingResultLayoutItemGroup>()._itemId = RodId;
            foreach (var tag in g.GetComponentsInChildren<ItemLocatorTag>(true))
            {
                tag._itemId = RodId;
                tag._name = "FishingRod";
            }
            foreach (var r in g.GetComponentsInChildren<ItemRenderable>(true))
            {
                r._baseRenderable = stick;
                r._itemId = RodId;
            }
        });
        result.name = "FishingRodLayoutGroup";
        result.SetActive(true);
    }

    public static void Give()
    {
        var inventory = LocalPlayer.Inventory;
        inventory.AddItem(RodId, 1, false, false, null);
        inventory.AddItem(GolfBallId, 2, true, false, null);
        foreach (var b in Rod.Baits.Where(b => b.Id != 0)) inventory.AddItem(b.Id, 3, true, false, null);
    }

    [HarmonyPatch(typeof(ItemStorageHookPoint), nameof(ItemStorageHookPoint.Awake))]
    static class TrophyPatch
    {
        static void Prefix(ItemStorageHookPoint __instance)
        {
            // On an error the storage point wakes up as usual, just without the fish trophies.
            try { Add(__instance); }
            catch (Exception e) { GoneFishing.Err(e); }
        }

        static void Add(ItemStorageHookPoint __instance)
        {
            var groups = __instance._itemLayoutGroups;
            var deer = groups?.ToArray().FirstOrDefault(g => g && g._itemId == DeerHeadId);
            if (!deer || groups.ToArray().Any(g => g && Of(g._itemId) != null)) return;
            var fish = ItemDatabaseManager.ItemById(FishId)._heldPrefab.GetComponentInChildren<ItemRenderable>(true)._baseRenderable;
            foreach (var s in Rare)
                groups.Add(Copy(deer.gameObject, g =>
                {
                    g.name = s.Name + "LayoutGroup";
                    g.GetComponent<InWorldLayoutItemGroup>()._itemId = s.Id;
                    var r = g.GetComponentInChildren<ItemRenderable>(true);
                    r._baseRenderable = fish;
                    Mark(g.transform, s.Id, Vector3.one);
                }).GetComponent<InWorldLayoutItemGroup>());
        }
    }

    [HarmonyPatch]
    static class SwingPatch
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[] { "AttackButtonDown", "AttackHeld", "CanStartAttack" }.Select(n => AccessTools.Method(typeof(GenericMeleeWeaponController), n));

        static bool Prefix(GenericMeleeWeaponController __instance)
        {
            try
            {
                var held = __instance.GetComponent<HeldItemIdentifier>();
                return !held || held._itemId != RodId;
            }
            catch (Exception e) { GoneFishing.Err(e); return true; }
        }
    }

    static IngredientLayoutItem _golf;

    public static void Tick()
    {
        if (_golf && Time.frameCount % 30 == 0 && _golf.GetComponentInChildren<MeshRenderer>(true) is { } mesh && !mesh.GetComponent<Collider>()) Hover(_golf, mesh.gameObject);
    }

    static void Hover(LayoutItem item, GameObject model)
    {
        model.AddComponent<SphereCollider>();
        var proxy = model.AddComponent<Endnight.Utilities.MouseEventsProxy>();
        proxy._mouseEnterEvent = new UnityEngine.Events.UnityEvent();
        proxy._mouseExitEvent = new UnityEngine.Events.UnityEvent();
        proxy._mouseOverEvent = new UnityEngine.Events.UnityEvent();
        proxy._mouseEnterEvent.AddListener((UnityEngine.Events.UnityAction)item.OnMouseEnter);
        proxy._mouseExitEvent.AddListener((UnityEngine.Events.UnityAction)item.OnMouseExit);
        proxy._mouseOverEvent.AddListener((UnityEngine.Events.UnityAction)item.OnMouseOver);
    }

    [HarmonyPatch(typeof(AssetReferenceRenderable), "OnLoadDone")]
    static class TintPatch
    {
        static void Postfix(AssetReferenceRenderable __instance)
        {
            // On an error the model just keeps the game's look.
            try { Tint(__instance); }
            catch (Exception e) { GoneFishing.Err(e); }
        }

        static void Tint(AssetReferenceRenderable __instance)
        {
            var item = __instance.TryCast<ItemRenderable>();
            var s = item ? Of(item._itemId) : null;
            if (s == null) return;
            var parent = __instance.transform.parent;
            if (__instance.GetComponentInParent<InWorldLayoutItemGroup>())
                for (var i = 0; i < parent.childCount; i++)
                {
                    var model = parent.GetChild(i);
                    if (model == __instance.transform || model.name.EndsWith("Trophy") || !model.GetComponentInChildren<Renderer>(true)) continue;
                    model.name += "Trophy";
                    model.rotation = Quaternion.AngleAxis(90, parent.root.up) * model.rotation;
                    model.localScale *= s.Scale;
                }
            foreach (var renderer in parent.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.materials)
                    Tackle.Paint(material, s.Tint);
        }
    }
}
