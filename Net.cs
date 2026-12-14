using Bolt;
using HarmonyLib;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GoneFishing;

public class Net : Packets.NetEvent
{
    class Remote
    {
        public Tackle Tackle;
        public Vector3 Tip, Lure, Prey, Hook, TipTo, LureTo, PreyTo, HookTo;
        public float Tension, Seen;
        public int FishId, Bait;
        public bool Visible, PreyVisible, Hanging, Bobber;
    }

    public static readonly Net Event = new();
    static readonly int Self = Random.Range(1, int.MaxValue);
    static readonly Dictionary<int, Remote> Remotes = new();
    static float _next;
    static bool _sent;
    static byte _fx;
    static Vector3 _fxAt;

    public override string Id => "GoneFishing_Line";

    public static void Fx(Vector3 at, bool big)
    {
        _fx = (byte)(big ? 2 : 1);
        _fxAt = at;
    }

    public static void Tick()
    {
        if (Time.time >= _next && LocalPlayer.Transform && (Rod.Visible || _sent))
        {
            _next = Time.time + 0.1f;
            _sent = Rod.Visible;
            Event.Send(Rod.Visible);
        }
        if (Remotes.Count == 0) return;
        foreach (var (id, r) in Remotes.ToArray())
        {
            if (Time.time - r.Seen > 3f || !r.Visible)
            {
                r.Tackle.Destroy();
                Remotes.Remove(id);
                continue;
            }
            var k = Mathf.Clamp01(Time.deltaTime * 10f);
            var forward = r.PreyTo - r.Prey;
            r.Tip = Vector3.Lerp(r.Tip, r.TipTo, k);
            r.Lure = Vector3.Lerp(r.Lure, r.LureTo, k);
            r.Prey = Vector3.Lerp(r.Prey, r.PreyTo, k);
            r.Hook = Vector3.Lerp(r.Hook, r.HookTo, k);
            r.Tackle.Draw(new[] { r.Tip }, r.Lure, r.Hook, r.Bait, r.Tension, true, r.Bobber, 0);
            if (!r.PreyVisible || r.FishId <= 0) r.Tackle.HideFish();
            else if (r.Hanging) r.Tackle.Fish(r.FishId, r.Hook, r.Lure - r.Hook, 1, 0, true);
            else r.Tackle.Fish(r.FishId, r.Prey, forward, 1);
        }
    }

    public static void Clear()
    {
        foreach (var r in Remotes.Values) r.Tackle.Destroy();
        Remotes.Clear();
    }

    void Send(bool visible)
    {
        var p = NewPacket(78, GlobalTargets.Others);
        var w = p.Packet;
        w.WriteInt(Self);
        w.WriteByte((byte)((visible ? 1 : 0) | (Rod.PreyVisible ? 2 : 0) | (Rod.Current == Rod.State.Hanging ? 4 : 0) | (Rod.Saved.BobberLost ? 8 : 0)));
        w.WriteByte(_fx);
        foreach (var v in new[] { Rod.Tip(), Rod.Lure, Rod.Prey, _fxAt, Rod.HookAt })
        {
            w.WriteFloat(v.x);
            w.WriteFloat(v.y);
            w.WriteFloat(v.z);
        }
        w.WriteFloat(Rod.Tension);
        w.WriteInt(Rod.Hooked?.Id ?? 0);
        w.WriteInt(Rod.BaitShown);
        _fx = 0;
        Send(p);
    }

    public override void Read(UdpPacket packet, BoltConnection fromConnection)
    {
        var id = packet.ReadInt();
        var flags = packet.ReadByte();
        var fx = packet.ReadByte();
        var v = new Vector3[5];
        for (var i = 0; i < 5; i++) v[i] = new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
        var tension = packet.ReadFloat();
        var fish = packet.ReadInt();
        var bait = packet.ReadInt();
        if (id == Self || RedLoader.Utils.LoaderEnvironment.IsDedicatedServer) return;
        if (fx > 0) Tackle.Splash(v[3], fx == 2);
        if (!Remotes.TryGetValue(id, out var r))
        {
            if ((flags & 1) == 0) return;
            Remotes[id] = r = new Remote { Tackle = new Tackle(), Tip = v[0], Lure = v[1], Prey = v[2], Hook = v[4] };
        }
        r.Visible = (flags & 1) != 0;
        r.PreyVisible = (flags & 2) != 0;
        r.TipTo = v[0];
        r.LureTo = v[1];
        r.PreyTo = v[2];
        r.HookTo = v[4];
        r.Bait = bait;
        r.Hanging = (flags & 4) != 0;
        r.Bobber = (flags & 8) == 0;
        r.Tension = tension;
        r.FishId = fish;
        r.Seen = Time.time;
    }
}

// Bolt reports some SonsSdk packets as lost (they are raw, so Bolt has no record of them) and then throws a
// NullReferenceException in EventChannel.Lost for each. The lost "packet" is null for them; skip those.
[HarmonyPatch(typeof(BoltConnection), "PacketLost")]
static class SdkPacketLostFix
{
    static bool Prefix(Bolt.Packet packet) => packet != null;
}
