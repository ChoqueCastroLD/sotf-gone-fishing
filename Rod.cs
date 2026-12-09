using FMOD.Studio;
using Sons.Gui.Input;
using Sons.Input;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace GoneFishing;

public static class Rod
{
    public record Gear(string Name, float MaxTension, float ReelPower, float CounterPower, float FatigueRate, float CastRange);

    public static readonly Gear[] Gears = { new("Improvised Rod", 1f, 1f, 1f, 1f, 28f) };

    public static Gear Rig => Gears[0];

    public record Bait(int Id, string Name, float MinWait, float MaxWait, int Fish, int Rare, int Junk, float Size);

    public static readonly Bait[] Baits =
    {
        new(0, "No bait", 22, 40, 35, 2, 63, 0f),
        new(445, "Blueberries", 6, 14, 95, 5, 0, 0f),
        new(433, "Meat", 10, 20, 80, 20, 0, 0.5f),
        new(464, "Cat Food", 12, 24, 60, 40, 0, 0.25f),
        new(480, "Severed Arm", 10, 20, 65, 35, 0, 0.8f),
    };

    public record Catch(int Id, string Name, float Kg, bool Junk, bool Rare)
    {
        public float Strength => Junk ? 0.25f + 0.08f * Kg : (0.3f + 0.13f * Kg) * (Rare ? 1.25f : 1f);
        public float Size => Junk ? 1f : Mathf.Clamp(0.75f + Kg * 0.12f, 0.8f, 2.2f);
    }

    public class Data
    {
        public bool BobberLost;
        public Dictionary<string, float> Records = new();
    }

    static readonly string[] Common = { "Trout", "Bass", "Perch", "Salmon", "Carp", "Bluegill" };

    static readonly (int Id, string Name)[] Junk =
    {
        (405, "a Bone"), (430, "a Skull"), (502, "some Coins"), (496, "some Money"), (524, "a Golf Ball"), (410, "a Wristwatch"),
        (415, "some Cloth"), (403, "some Rope"), (527, "Batteries"), (482, "a Severed Head"), (506, "a Turtle Shell"), (414, "a Vodka Bottle"),
    };

    public enum State { Idle, Charging, Flying, Floating, Fighting, Landing, Hanging, Retrieving }

    public enum Visit { None, Approaching, Nibbling, Biting, Fleeing }

    public static Data Saved { get; set; } = new();
    public static State Current { get; private set; }
    public static Visit Visitor { get; private set; }
    public static float Tension { get; private set; }
    public static float Winning { get; private set; }
    public static float Stamina => _staminaMax > 0 ? _stamina / _staminaMax : 0;
    public static Catch Hooked { get; private set; }
    public static Bait Selected => Baits[_bait];
    public static Vector3 Lure => _lure;
    public static Vector3 Prey => _prey;
    public static Vector3 HookAt => _hook;
    public static int BaitShown => _baited ? Selected.Id : 0;
    public static bool Visible => Current != State.Idle && Current != State.Charging;
    public static bool PreyVisible => Visitor is Visit.Approaching or Visit.Nibbling or Visit.Fleeing || Current is State.Fighting or State.Landing or State.Hanging;
    public static float Side => Mathf.Sign(Vector3.SignedAngle(Flat(_prey - LocalPlayer.Transform.position), _run, Vector3.up));
    public static Catch Forced;
    public static bool? HoldOverride;
    public static float? AimOverride;

    static Tackle _tackle;
    static EventInstance _reel;
    static int _bait, _nibbles;
    static bool _held, _nextBurst, _telegraphed, _baited, _hinted, _tired, _bare;
    static Transform _prompt, _baitUi;
    static float _kick, _flap, _ripple, _power, _pressTime, _reelTime, _timer, _wait, _surface, _dip, _stamina, _staminaMax, _red, _burst, _runTimer, _jump, _nextStrain, _twitches, _length;
    static Vector3 _lure, _hook, _velocity, _prey, _run, _from, _tipEnd, _buttEnd, _face = Vector3.forward;
    static Transform _bent;
    static MeshFilter _shaft;
    static bool _armed;
    static Quaternion _rest;
    static Vector3 _restPos;
    static readonly Quaternion Pose = Quaternion.Euler(337.25f, 323.76f, 4.26f);
    static readonly Vector3 Hold = new(1.012f, -0.72f, -1.374f);

    public static void Tick()
    {
        var inventory = LocalPlayer.Inventory;
        if (!inventory || !inventory.IsRightHandHolding(Catalog.RodId))
        {
            // Reset once when the rod is put away, not every frame.
            if (_armed) Reset();
            _armed = false;
            return;
        }
        _armed = true;
        // The held rod is looked up only when the cached one is gone or hidden.
        var rod = _bent && _bent.gameObject.activeInHierarchy ? _bent : HeldRod();
        if (rod != _bent || rod && (!_shaft || !_shaft.sharedMesh)) { Equip(rod); if (rod) Tackle.Strip(rod, true); }
        if (_shaft)
        {
            Dress(_shaft.transform);
            Tackle.Strip(rod);
        }
        var input = InputSystem.InputMapping.@default;
        var held = HoldOverride ?? (LocalPlayer.IsInWorld && input.PrimaryAction.IsPressed());
        var down = held && !_held;
        var up = !held && _held;
        _held = held;
        _pressTime = held ? _pressTime + Time.deltaTime : _pressTime;
        Winning = 0;
        if (Current == State.Idle && LocalPlayer.IsInWorld && input.Reload.WasPerformedThisFrame())
        {
            if (Saved.BobberLost) TieBall();
            else NextBait();
        }
        if (!_baitUi) { _baitUi = Prompt("screen.swapAmmo", 0, null); _ballIcon = false; }
        if (_baitUi)
        {
            var show = Current is State.Idle or State.Charging;
            if (_ballIcon != (show && Saved.BobberLost)) BaitIcon(!_ballIcon);
            _baitUi.gameObject.SetActive(show);
            var cam = LocalPlayer.MainCamTr;
            _baitUi.position = cam.position + cam.forward * 1.2f + cam.right * 0.45f - cam.up * 0.3f;
        }
        if (Current == State.Idle) _baited = !_bare && _bait != 0 && LocalPlayer.Inventory.AmountOf(Selected.Id, false, false) > 0;
        if (_tackle == null || !_tackle.Valid) { _tackle?.Destroy(); _tackle = new Tackle(); }
        switch (Current)
        {
            case State.Idle when down: Charge(); break;
            case State.Idle: Dangle(); break;
            case State.Charging: Dangle(); Charging(held); break;
            case State.Flying: Flying(); break;
            case State.Floating: Floating(held, down, up); break;
            case State.Fighting: Fighting(held); break;
            case State.Landing: Landing(); break;
            case State.Hanging: Hanging(); break;
            case State.Retrieving: Retrieving(); break;
        }
        if (down) _pressTime = 0;
        if (Current is not (State.Fighting or State.Landing or State.Hanging)) _hook = Tackle.Hang(_lure, _hook, BaitShown == 480 ? 0.25f : 0.3f);
        _reel = Tackle.Loop(_reel, (held && Current is State.Floating or State.Fighting) || Current == State.Retrieving, Tip(), 0.75f + Tension * 0.7f);
        Bend();
        _tackle.Draw(Line(), _lure, _hook, BaitShown, Tension, Current != State.Flying && Current != State.Fighting, !Saved.BobberLost, Winning);
        var flap = Current == State.Landing ? 1 : Current == State.Hanging && !Hooked.Junk ? Mathf.Clamp01(1 - (Time.time - _kick) / 0.7f) : 0;
        var roll = Mathf.Sin(Time.time * 30) * 40 * flap;
        if (!PreyVisible || Hooked == null) _tackle.HideFish();
        else if (Current == State.Hanging) _tackle.Fish(Hooked.Id, _hook, _lure - _hook, Hooked.Size, roll, true);
        else if (Current == State.Fighting) _tackle.Fish(Hooked.Id, _prey, Vector3.Slerp(_run, Flat(LocalPlayer.Transform.position - _prey).normalized, Winning * 0.7f), Hooked.Size, roll);
        else _tackle.Fish(Hooked.Id, _prey, Visitor == Visit.Fleeing ? _run : _face, Hooked.Size, 0, Visitor != Visit.Fleeing);
    }

    static Texture _swapIcon;

    static bool _ballIcon;

    static void BaitIcon(bool ball)
    {
        var go = _baitUi.GetComponent<LinkUiElement>().GetUiGameObject();
        if (!go) return;
        _ballIcon = ball;
        foreach (var r in go.GetComponentsInChildren<UnityEngine.UI.RawImage>(true))
        {
            if (!_swapIcon && r.texture) _swapIcon = r.texture;
            r.texture = ball ? ItemDatabaseManager.ItemById(Catalog.GolfBallId)?._uiData?._icon : _swapIcon;
        }
    }

    static bool TieBall()
    {
        if (LocalPlayer.Inventory.AmountOf(Catalog.GolfBallId, false, false) == 0)
        {
            Message("You have no golf ball to tie a new bobber", Catalog.GolfBallId);
            return false;
        }
        LocalPlayer.Inventory.RemoveItem(Catalog.GolfBallId, 1, false, false, false, null, false);
        Saved.BobberLost = false;
        Tackle.Sound(Tackle.TieBall, LocalPlayer.Transform.position);
        Message("You tie a new golf ball bobber to the line (-1 Golf Ball)", Catalog.GolfBallId);
        return true;
    }

    public static void NextBait()
    {
        if (!_bare || _bait == 0 || LocalPlayer.Inventory.AmountOf(Selected.Id, false, false) == 0)
            do _bait = (_bait + 1) % Baits.Length;
            while (_bait != 0 && LocalPlayer.Inventory.AmountOf(Selected.Id, false, false) == 0);
        _bare = false;
        if (_bait != 0) Tackle.PickupSound(Selected.Id, LocalPlayer.Transform.position);
        Message(_bait == 0 ? "No bait" : $"Bait: {Selected.Name} ({LocalPlayer.Inventory.AmountOf(Selected.Id, false, false)})", Selected.Id);
    }

    static void Face(Vector3 dir)
    {
        if (Flat(dir).sqrMagnitude > 0.0025f) _face = Vector3.Slerp(_face, Flat(dir).normalized, Time.deltaTime * 4f).normalized;
    }

    static Vector3 Nibble() => _hook - _face * (0.02f + 0.06f * Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * 4f)), 4));

    static void Dangle() => _lure = Tackle.Hang(Tip(), _lure, 0.5f);

    static void Charge()
    {
        if (Saved.BobberLost && !TieBall()) return;
        if (_bait != 0 && LocalPlayer.Inventory.AmountOf(Selected.Id, false, false) == 0) _bait = 0;
        Current = State.Charging;
        _power = 0;
    }

    static void Charging(bool held)
    {
        _power = Mathf.Min(1, _power + Time.deltaTime / 1.1f);
        if (held) return;
        var cam = LocalPlayer.MainCamTr;
        var speed = Mathf.Lerp(6f, 16f, _power) * Mathf.Sqrt(Rig.CastRange / 28f);
        _velocity = cam.forward * speed + Vector3.up * (1.5f + _power * 2.5f);
        _timer = 0;
        Current = State.Flying;
        Tackle.Sound(Tackle.Cast, LocalPlayer.Transform.position);
        Tackle.Sound(Tackle.Whoosh, LocalPlayer.Transform.position);
    }

    static void Flying()
    {
        _timer += Time.deltaTime;
        _velocity += Physics.gravity * Time.deltaTime;
        var next = _lure + _velocity * Time.deltaTime;
        var flat = Flat(next - LocalPlayer.Transform.position);
        if (flat.magnitude > Rig.CastRange)
        {
            next = new Vector3(LocalPlayer.Transform.position.x, next.y, LocalPlayer.Transform.position.z) + flat.normalized * Rig.CastRange;
            _velocity = new Vector3(_velocity.x * 0.2f, _velocity.y, _velocity.z * 0.2f);
        }
        var step = next - _lure;
        var hit = _timer < 0.12f ? default : Tackle.Nearest(Physics.RaycastAll(_lure, step.normalized, step.magnitude + 0.05f, ~0, QueryTriggerInteraction.Collide), LocalPlayer.Transform);
        if (!hit.collider)
        {
            _lure = next;
            if (_timer > 5) Current = State.Retrieving;
            return;
        }
        _lure = hit.point;
        if (hit.collider.gameObject.layer != Tackle.Water)
        {
            Tackle.Sound(Tackle.Plop, _lure);
            Current = State.Retrieving;
            return;
        }
        _surface = hit.point.y;
        _length = Flat(_lure - LocalPlayer.Transform.position).magnitude;
        Tackle.Splash(_lure, false);
        Tackle.Sound(Tackle.SplashSmall, _lure);
        Current = State.Floating;
        Visitor = Visit.None;
        _twitches = 0;
        _wait = Random.Range(Selected.MinWait, Selected.MaxWait);
    }

    static void Floating(bool held, bool down, bool up)
    {
        _dip = Mathf.MoveTowards(_dip, Visitor == Visit.Biting ? 0.22f : 0f, Time.deltaTime * (Visitor == Visit.Biting ? 2f : 0.4f));
        _reelTime = held ? _reelTime + Time.deltaTime : 0;
        if (Visitor == Visit.Biting && down) { Hook(); return; }
        if (up && _pressTime < 0.25f && !Twitch()) return;
        if (held && !Pull(Rig.ReelPower * 2.6f * Time.deltaTime)) return;
        if (!Drag()) return;
        if (_reelTime > 1.2f && Visitor is Visit.Approaching or Visit.Nibbling) Flee(null);
        _lure.y = Tackle.Surface(_lure, _surface) - _dip;
        _timer -= Time.deltaTime;
        switch (Visitor)
        {
            case Visit.None:
                _wait -= Time.deltaTime * (held ? 0.3f : 1f);
                if (_wait <= 0) Arrive();
                break;
            case Visit.Approaching:
                var target = _hook;
                Face(target - _prey);
                _prey = Vector3.MoveTowards(_prey, target, Time.deltaTime * (0.8f + _twitches * 0.25f));
                if (Vector3.Distance(_prey, target) < 0.12f)
                {
                    Visitor = Visit.Nibbling;
                    _nibbles = Random.Range(1, Hooked.Rare ? 5 : 4);
                    _timer = Random.Range(0.5f, 1.2f);
                }
                break;
            case Visit.Nibbling:
                if (down)
                {
                    Flee("Too early. It got spooked.");
                    break;
                }
                _prey = Nibble();
                if (_timer > 0) break;
                if (_nibbles-- > 0)
                {
                    _dip = 0.06f;
                    Tackle.Sound(Tackle.SplashSoft, _lure);
                    _timer = Random.Range(0.7f, 1.6f);
                    break;
                }
                Visitor = Visit.Biting;
                _timer = Hooked.Rare ? 0.9f : 1.1f;
                Tackle.Splash(_lure, true);
                Net.Fx(_lure, true);
                Tackle.Sound(Tackle.JumpIn, _lure);
                Tackle.Sound(Tackle.Whoosh, LocalPlayer.Transform.position);
                break;
            case Visit.Biting:
                _lure += Flat(Random.insideUnitSphere) * 0.02f;
                if (down) Hook();
                else if (_timer <= 0 && Hooked.Junk) Flee(null);
                else if (_timer <= 0)
                {
                    var stolen = _baited;
                    UseBait();
                    Flee(stolen ? "It stole your bait. Press R to bait the hook again." : "It got away");
                    Current = State.Retrieving;
                }
                break;
            case Visit.Fleeing:
                _prey += _run * Time.deltaTime * 4f;
                if (_timer > 0) break;
                Visitor = Visit.None;
                _wait = Random.Range(Selected.MinWait, Selected.MaxWait) * 0.6f;
                break;
        }
    }

    static bool Pull(float distance)
    {
        var toPlayer = Flat(LocalPlayer.Transform.position - _lure);
        var next = _lure + toPlayer.normalized * Mathf.Min(distance, toPlayer.magnitude);
        if (toPlayer.magnitude > 2.5f && Move(next)) return true;
        Visitor = Visit.None;
        Current = State.Retrieving;
        return false;
    }

    static bool Drag()
    {
        var player = LocalPlayer.Transform.position;
        var away = Flat(_lure - player);
        if (away.magnitude <= _length) return true;
        if (Visitor is Visit.Approaching or Visit.Nibbling) Flee(null);
        if (Move(new Vector3(player.x, _lure.y, player.z) + away.normalized * _length)) return true;
        Visitor = Visit.None;
        Current = State.Retrieving;
        return false;
    }

    static bool Move(Vector3 next)
    {
        if (!Tackle.WaterAt(next, out var surface)) return false;
        _lure = new Vector3(next.x, _lure.y, next.z);
        _surface = surface;
        _length = Mathf.Min(_length, Flat(_lure - LocalPlayer.Transform.position).magnitude);
        if (Time.time < _ripple) return true;
        _ripple = Time.time + 0.3f;
        Tackle.Ripple(new Vector3(_lure.x, surface, _lure.z));
        return true;
    }

    static bool Twitch()
    {
        _dip = 0.08f;
        if (!Pull(0.35f)) return false;
        Tackle.Sound(Tackle.SplashSoft, _lure);
        _twitches = Mathf.Min(_twitches + 1, 4);
        if (Visitor == Visit.None) _wait -= 2.5f;
        return true;
    }

    static void Arrive()
    {
        Hooked = Forced ?? Roll();
        _timer = 0;
        if (Hooked.Junk)
        {
            Visitor = Visit.Biting;
            _timer = 2.5f;
            return;
        }
        for (var i = 0; i < 12; i++)
        {
            var from = _lure + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(3.5f, 6f);
            if (!Tackle.WaterAt(from, out var surface)) continue;
            _prey = new Vector3(from.x, surface - 0.6f, from.z);
            Visitor = Visit.Approaching;
            return;
        }
        Face(_lure - LocalPlayer.Transform.position);
        _prey = Nibble();
        Visitor = Visit.Nibbling;
        _nibbles = 1;
    }

    static void Flee(string message)
    {
        if (message != null) Message(message);
        if (Visitor == Visit.None) return;
        Tackle.Splash(_prey.y < _surface ? new Vector3(_prey.x, _surface, _prey.z) : _prey, false);
        Net.Fx(_prey, false);
        _run = Flat(_prey - _lure).sqrMagnitude > 0.01f ? Flat(_prey - _lure).normalized : Flat(Random.insideUnitSphere).normalized;
        Visitor = Hooked != null && !Hooked.Junk ? Visit.Fleeing : Visit.None;
        _timer = 1.2f;
        _wait = Random.Range(Selected.MinWait, Selected.MaxWait) * 0.6f;
        _dip = 0;
    }

    static void Hook()
    {
        UseBait();
        Current = State.Fighting;
        Visitor = Visit.None;
        Tension = 0.3f;
        _red = 0;
        _burst = 0;
        _jump = 0;
        _staminaMax = _stamina = Hooked.Junk ? 1 : 8f + Hooked.Kg * 4.5f;
        _prey = _lure + Vector3.down * 0.4f;
        _nextBurst = !Hooked.Junk;
        _tired = false;
        NewRun();
        Tackle.Splash(_lure, true);
        Net.Fx(_lure, true);
        Tackle.Sound(Tackle.Strain, LocalPlayer.Transform.position);
        if (_hinted || Hooked.Junk) return;
        _hinted = true;
        Message("Hold to reel. Turn the camera against the fish's run: the line turns green while you're tiring it");
    }

    static void NewRun()
    {
        var away = Flat(_prey - LocalPlayer.Transform.position).normalized;
        _run = Quaternion.Euler(0, Random.Range(50f, 110f) * (Random.value < 0.5f ? -1 : 1), 0) * away;
        _runTimer = Random.Range(1f, 3f);
        _telegraphed = false;
        if (!_nextBurst) return;
        _burst = 1f;
        _jump = Hooked.Kg > 0.8f ? 0.6f : 0;
    }

    static void Fighting(bool held)
    {
        var dt = Time.deltaTime;
        var c = Hooked;
        _runTimer -= dt;
        _burst -= dt;
        if (!c.Junk && !_telegraphed && _runTimer < 0.25f)
        {
            _telegraphed = true;
            _nextBurst = Stamina > 0.1f && Random.value < 0.45f;
            var top = new Vector3(_prey.x, _surface, _prey.z);
            Tackle.Splash(top, _nextBurst);
            Net.Fx(top, _nextBurst);
        }
        if (_runTimer <= 0) NewRun();
        var line = Flat(_prey - LocalPlayer.Transform.position);
        var aim = AimOverride ?? Vector3.SignedAngle(line, Flat(LocalPlayer.MainCamTr.forward), Vector3.up);
        var counter = c.Junk ? 0 : Mathf.Clamp01(-aim * Side / 20f) * Rig.CounterPower;
        Winning = Mathf.Clamp01(counter);
        var bursting = _burst > 0;
        var pull = c.Strength * (0.45f + 0.55f * Stamina) * (bursting ? 2f : 1f);
        var target = (held ? 0.22f + pull * 0.8f * (1 - 0.75f * Mathf.Clamp01(counter)) : pull * 0.32f * (1 - 0.5f * Mathf.Clamp01(counter))) / Rig.MaxTension;
        target += (Mathf.PerlinNoise(Time.time * 3f, 0.5f) - 0.5f) * 0.08f * pull;
        Tension = Mathf.Clamp01(Mathf.MoveTowards(Tension, target, dt * (target > Tension ? 1.4f : 1f)));
        _red = Tension >= 0.95f ? _red + dt : Mathf.Max(0, _red - dt * 2);
        if (_red > 0.7f)
        {
            Snap();
            return;
        }
        _stamina = Mathf.Max(0, _stamina - dt * Rig.FatigueRate * (0.25f + counter * 1.1f + (held ? 0.35f : 0) + (bursting ? 0.4f : 0)));
        if (_stamina <= 0 && !_tired && !c.Junk)
        {
            _tired = true;
            Message($"The {c.Name} is worn out. Reel it in!", c.Id);
        }
        var swim = c.Junk ? 0 : (0.65f + c.Strength * 1.25f) * (0.45f + 0.55f * Stamina) * (bursting ? 2f : 1f) * (_stamina > 0 ? 1 : 0.35f);
        var reel = held ? Rig.ReelPower * 2.2f / (1 + c.Strength * (c.Junk ? 1 : Stamina) * 1.8f) * (1 - 0.45f * Tension) : 0;
        var toPlayer = -line.normalized;
        var player = LocalPlayer.Transform.position;
        var next = _prey + (_run * swim + toPlayer * reel) * dt;
        var away = Flat(next - player);
        if (held && away.magnitude > _length) next = new Vector3(player.x, next.y, player.z) + away.normalized * _length;
        if (!Tackle.WaterAt(next, out var surface))
        {
            if (held && line.magnitude < 6f && !Tackle.WaterAt(_prey + toPlayer * reel * dt, out _))
            {
                Land();
                return;
            }
            _runTimer = Mathf.Min(_runTimer, 0.25f);
            next = _prey + toPlayer * reel * dt;
            surface = _surface;
        }
        _surface = surface;
        _jump = Mathf.Max(0, _jump - dt);
        var lift = _jump > 0 ? Mathf.Sin(_jump / 0.6f * Mathf.PI) * (0.5f + c.Kg * 0.08f) : 0;
        if (_jump > 0 && _jump - dt <= 0) Tackle.Splash(new Vector3(next.x, _surface, next.z), true);
        _prey = new Vector3(next.x, _surface - (lift > 0 ? -lift : 0.4f), next.z);
        _lure = new Vector3(_prey.x, Mathf.Max(_surface, _prey.y), _prey.z);
        _hook = _prey;
        if (Tension > 0.8f && Time.time > _nextStrain)
        {
            _nextStrain = Time.time + 1.3f;
            Tackle.Sound(Tackle.Strain, LocalPlayer.Transform.position);
        }
        var distance = Flat(_prey - player).magnitude;
        _length = held ? Mathf.Min(_length, distance) : Mathf.Max(_length, distance);
        if (distance < 2.8f) Land();
        else if (distance > Rig.CastRange + 10f) Snap();
    }

    static void Snap()
    {
        Tackle.Sound(Tackle.Snap, LocalPlayer.Transform.position);
        Tackle.Splash(new Vector3(_prey.x, _surface, _prey.z), true);
        Net.Fx(_prey, true);
        Saved.BobberLost = true;
        Message((Hooked.Junk ? "The line snapped on something heavy" : $"The line snapped! The {Hooked.Name} got away with your bobber") + ". Press R to tie a new golf ball", Catalog.GolfBallId);
        _lure = new Vector3(_prey.x, _surface, _prey.z);
        Visitor = Visit.None;
        Current = State.Retrieving;
        Tension = 0;
    }

    static void Land()
    {
        Current = State.Landing;
        _from = _prey;
        _timer = 0;
        Tension = 0.2f;
        Tackle.Splash(new Vector3(_prey.x, _surface, _prey.z), true);
        if (!Hooked.Junk) Tackle.Sound(Tackle.Flap, _prey);
    }

    static void Landing()
    {
        _timer += Time.deltaTime / 0.7f;
        var t = Mathf.Clamp01(_timer);
        _prey = Vector3.Lerp(_from, Tip() + Vector3.down * 0.8f, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.2f;
        _hook = _prey;
        _lure = _prey + Vector3.up * 0.45f;
        if (t < 1) return;
        Current = State.Hanging;
        Tension = 0.15f;
        _flap = 0;
        if (_prompt) Object.Destroy(_prompt.gameObject);
        _prompt = Prompt("screen.take", Hooked.Id, null);
    }

    static void Hanging()
    {
        _lure = Tackle.Hang(Tip(), _lure, 0.35f);
        _hook = Tackle.Hang(_lure, _hook, 0.45f);
        _prey = _hook + (_hook - _lure).normalized * Hooked.Size * 0.2f;
        if (_prompt) _prompt.position = _prey;
        if (!Hooked.Junk && Time.time > _flap)
        {
            _kick = Time.time;
            _flap = Time.time + Random.Range(0.8f, 2f);
            _hook += Flat(Random.insideUnitSphere) * 0.12f;
            Tackle.Sound(Tackle.Flap, _prey);
        }
        if (LocalPlayer.IsInWorld && InputSystem.InputMapping.@default.Take.WasPerformedThisFrame()) Take();
    }

    public static void Take()
    {
        if (Current is not (State.Hanging or State.Landing)) return;
        if (_prompt) Object.Destroy(_prompt.gameObject);
        Current = State.Idle;
        Tension = 0;
        Reward();
    }

    static void Reward()
    {
        var c = Hooked;
        Tackle.PickupSound(c.Id, LocalPlayer.Transform.position);
        if (c.Junk)
        {
            Give(c.Id, 1);
            Message($"You fished out {c.Name}", c.Id);
            return;
        }
        Give(c.Id, 1);
        var record = !Saved.Records.TryGetValue(c.Name, out var best) || c.Kg > best;
        if (record) Saved.Records[c.Name] = c.Kg;
        var text = $"{c.Name}, {c.Kg:0.0} kg";
        if (c.Rare) text += "! Hang it on a trophy mount";
        if (record && best > 0) text += $". New record (was {best:0.0} kg)";
        Message(text, c.Id);
    }

    static void Retrieving()
    {
        Tension = 0;
        if (Visitor == Visit.Fleeing)
        {
            _prey += _run * Time.deltaTime * 4f;
            _timer -= Time.deltaTime;
            if (_timer <= 0) Visitor = Visit.None;
        }
        var tip = Tip();
        var toTip = Flat(tip - _lure);
        var next = _lure + toTip.normalized * Mathf.Min(Time.deltaTime * 9f, toTip.magnitude);
        if (toTip.magnitude > 3f && Tackle.WaterAt(next, out var surface))
        {
            _lure = new Vector3(next.x, Tackle.Surface(next, surface), next.z);
            if (Time.time < _ripple) return;
            _ripple = Time.time + 0.3f;
            Tackle.Ripple(_lure);
            return;
        }
        var rest = tip + Vector3.down * 0.5f;
        _lure = Vector3.MoveTowards(_lure, rest, Time.deltaTime * 12f);
        if (Vector3.Distance(_lure, rest) >= 0.2f) return;
        Current = State.Idle;
        Visitor = Visit.None;
    }

    static Catch Roll()
    {
        var b = Selected;
        var roll = Random.Range(0, b.Fish + b.Rare + b.Junk);
        if (roll < b.Fish) return new Catch(Catalog.FishId, Common[Random.Range(0, Common.Length)], Kg(0.3f, 3.2f, b.Size), false, false);
        if (roll < b.Fish + b.Rare)
        {
            var pick = Random.Range(0, Catalog.Rare.Sum(s => s.Weight));
            var s = Catalog.Rare.First(s => (pick -= s.Weight) < 0);
            return new Catch(s.Id, s.Name, Kg(s.MinKg, s.MaxKg, b.Size), false, true);
        }
        var j = Junk[Random.Range(0, Junk.Length)];
        return new Catch(j.Id, j.Name, Random.Range(0.5f, 2.5f), true, false);
    }

    static float Kg(float min, float max, float bias) => Mathf.Round(Mathf.Lerp(min, max, Mathf.Pow(Random.value, 2.2f - bias * 1.4f)) * 10) / 10;

    static void Give(int id, int count)
    {
        for (var i = 0; i < count; i++)
            if (!LocalPlayer.Inventory.AddItem(id, 1, true, false, null))
                LocalPlayer.Inventory.DropFakeItem(id, 1);
    }

    static void UseBait()
    {
        if (_bait != 0) LocalPlayer.Inventory.RemoveItem(Selected.Id, 1, false, false, false, null, false);
        _bare |= _bait != 0;
        _baited = false;
    }

    public static void Clear()
    {
        Current = State.Idle;
        Reset();
        _tackle?.Destroy();
        _tackle = null;
        _bare = false;
        _bait = 0;
        Hooked = null;
    }

    static void Reset()
    {
        _reel = Tackle.Loop(_reel, false, default, 1);
        Restore();
        _bent = null;
        _shaft = null;
        _held = false;
        _tackle?.Hide();
        if (Current is State.Hanging or State.Landing && LocalPlayer.Inventory) Take();
        if (_prompt) Object.Destroy(_prompt.gameObject);
        if (_baitUi) { BaitIcon(false); Object.Destroy(_baitUi.gameObject); }
        Current = State.Idle;
        Visitor = Visit.None;
        Tension = 0;
        Winning = 0;
    }

    static Transform HeldRod()
    {
        var held = LocalPlayer.Inventory.InventoryProps._rightHeldParent.GetComponentsInChildren<HeldItemIdentifier>().FirstOrDefault(h => h._itemId == Catalog.RodId);
        return held ? held.transform : null;
    }

    static void Equip(Transform rod)
    {
        Restore();
        _bent = rod;
        _shaft = rod ? rod.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh && !f.GetComponentsInParent<Transform>(true).Any(p => p.name.StartsWith("GoneFishing"))).OrderByDescending(f => f.sharedMesh.bounds.size.sqrMagnitude).FirstOrDefault() : null;
        if (!_shaft) return;
        (_rest, _restPos) = (rod.localRotation, rod.localPosition);
        var t = _shaft.transform;
        var b = _shaft.sharedMesh.bounds;
        var half = Tackle.LongAxis(b) * Vector3.Dot(b.extents, Tackle.LongAxis(b));
        var (a, c) = (b.center + half, b.center - half);
        rod.localRotation = Pose;
        rod.localPosition = Hold;
        var hand = LocalPlayer.MainCamTr.position;
        (_tipEnd, _buttEnd) = Vector3.Distance(t.TransformPoint(a), hand) > Vector3.Distance(t.TransformPoint(c), hand) ? (a, c) : (c, a);
    }

    static void Restore()
    {
        if (!_bent) return;
        _bent.localRotation = _rest;
        _bent.localPosition = _restPos;
    }

    static Vector3 Butt() => _shaft.transform.TransformPoint(_buttEnd);

    static void Bend()
    {
        var rod = _bent;
        if (!rod || !_shaft) return;
        rod.localRotation = Pose;
        rod.localPosition = Hold;
        var cam = LocalPlayer.MainCamTr;
        var bite = Current == State.Floating && Visitor == Visit.Biting ? 0.12f + 0.12f * Mathf.Abs(Mathf.Sin(Time.time * 18f)) : 0;
        var (toward, amount) = Current switch
        {
            State.Charging => (cam.position - cam.forward * 2f + Vector3.up * 2f, _power * 0.22f),
            State.Floating or State.Fighting => (_lure, (Current == State.Fighting ? 0.1f : 0) + Tension * 0.25f + _dip * 1.5f + bite),
            State.Retrieving => (_lure, 0.08f),
            State.Landing or State.Hanging => (_prey, 0.08f + Mathf.Min(Hooked.Kg, 12f) * 0.015f),
            _ => (default, 0f),
        };
        if (amount <= 0) return;
        var butt = Butt();
        var tip = Tip() - butt;
        rod.rotation = Quaternion.FromToRotation(tip, Vector3.Slerp(tip.normalized, (toward - butt).normalized, amount)) * rod.rotation;
        rod.position += butt - Butt();
    }

    public static Vector3 Tip() => _shaft ? _shaft.transform.TransformPoint(_tipEnd) : LocalPlayer.MainCamTr.position + LocalPlayer.MainCamTr.forward * 1.5f;

    // Reused every frame (Draw only reads them right away).
    static readonly float[] LineAt = { 0.2f, 0.5f, 0.75f, 1f };
    static readonly Vector3[] LineRod = new Vector3[4], LineTip = new Vector3[1];

    static Vector3[] Line()
    {
        if (!_shaft)
        {
            LineTip[0] = Tip();
            return LineTip;
        }
        var t = _shaft.transform;
        for (var i = 0; i < LineAt.Length; i++) LineRod[i] = t.TransformPoint(Vector3.Lerp(_buttEnd, _tipEnd, LineAt[i]));
        return LineRod;
    }

    static readonly (int id, float at, float meters)[] Parts = { (418, 0.2f, 0.12f), (419, 0.07f, 0.1f), (419, 0.5f, 0.055f), (419, 0.75f, 0.05f), (419, 0.97f, 0.045f) };

    // The parts found on the shaft are kept between frames and looked up again only when the shaft changes or one goes missing.
    static Transform _dressed;
    static List<Transform> _parts = new();

    static bool PartsOk(Transform shaft)
    {
        if (_dressed != shaft || _parts.Count != Parts.Length) return false;
        foreach (var p in _parts) if (!p || p.parent != shaft) return false;
        return true;
    }

    static void Dress(Transform shaft)
    {
        if (!PartsOk(shaft))
        {
            var found = Enumerable.Range(0, shaft.childCount).Select(shaft.GetChild).Where(t => t.name.StartsWith("GoneFishing")).ToList();
            if (found.Count != Parts.Length)
            {
                foreach (var p in found) Object.Destroy(p.gameObject);
                found = Parts.Select(p => Tackle.Model(p.id, 1, shaft)).ToList();
            }
            _dressed = shaft;
            _parts = found;
        }
        var parts = _parts;
        for (var i = 0; i < Parts.Length; i++)
        {
            var part = parts[i];
            Tackle.Strip(part);
            if (part.localScale != Vector3.one || Tackle.Local(part).size.sqrMagnitude == 0) continue;
            part.localPosition = Vector3.Lerp(_buttEnd, _tipEnd, Parts[i].at);
            part.localRotation = Quaternion.FromToRotation(Vector3.up, _tipEnd - _buttEnd);
            Tackle.Fit(part, Parts[i].meters);
            foreach (var t in part.GetComponentsInChildren<Transform>()) t.gameObject.layer = shaft.gameObject.layer;
        }
    }

    static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    static Transform Prompt(string id, int item, string text)
    {
        var ui = SonsUiTools.CreateLinkUi(null, id, 5f, true);
        Label(ui, item, text);
        return ui;
    }

    static void Label(Transform ui, int item, string text)
    {
        var l = ui.GetComponent<LinkUiElement>();
        var icon = item > 0 ? ItemDatabaseManager.ItemById(item)?._uiData?._icon : null;
        if (l._texture == icon && l._text == text) return;
        ui.gameObject.SetActive(false);
        l.SetApplyTexture(icon);
        if (icon) l.SetTexture(icon);
        l._applyText = text != null;
        if (text != null) l.SetText(text);
        ui.gameObject.SetActive(true);
    }

    static void Message(string text, int item = 0)
    {
        if (HudGui._instance) HudGui._instance.DisplayGeneralMessage(text, 3, item > 0 ? ItemDatabaseManager.ItemById(item)?._uiData : null);
    }
}
