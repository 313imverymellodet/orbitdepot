using System.Collections.Generic;
using UnityEngine;

// A visual pile of items. Items fly into place along an arc — the core "juice" of the genre.
public class ItemStack : MonoBehaviour
{
    public int Capacity = 999;
    public int Cols = 1, Rows = 1;           // grid footprint per layer
    public Vector2 Cell = new Vector2(0.45f, 0.45f);
    public bool AllowMixed = true;
    public float FlyTime = 0.28f;
    public float ArcHeight = 1.1f;
    public Vector3 Sway;                     // set by movers for the wobbly-tower effect
    public bool Spin;                        // slowly spin items (cash piles look alive)
    public bool Bulk;                        // a station that stores several pallets / bins side by side

    class Entry { public Item type; public Transform t; public Vector3 from; public float k = 1f; public Quaternion fromRot; public float land = 1f; }
    readonly List<Entry> items = new List<Entry>();

    const float LandTime = 0.11f;                          // touchdown squash and spring back
    const float RippleStep = 0.03f, RippleLen = 0.14f;     // the dip reaches one item further down every 30 ms
    int rippleAt; float rippleT = 9f;                      // index that just landed, time since
    bool maxed;                                            // the hands-full cue has fired and the stack has not dipped below capacity since

    public int Count => items.Count;
    public bool Full => items.Count >= Capacity;
    public bool Empty => items.Count == 0;
    public Item TopType => items[items.Count - 1].type;

    public int CountOf(Item i) { int n = 0; foreach (var e in items) if (e.type == i) n++; return n; }
    public bool Has(Item i) { foreach (var e in items) if (e.type == i) return true; return false; }
    public Transform Top => items.Count > 0 ? items[items.Count - 1].t : null;
    public Transform At(int i) => items[i].t;

    // overfill: take it even when full (the player putting a load down, see BulkStorage.Store)
    public bool CanAccept(Item i, bool overfill = false)
    {
        if (Full && !overfill) return false;
        if (items.Count == 0) return true;
        // one kind of load at a time; pallets and bins ride alone
        if (!Bulk && (Items.Bulky(i) || Items.Bulky(items[0].type))) return false;
        return items[0].type == i || AllowMixed;
    }

    public void Push(Item type, Transform t, float delay = 0f)
    {
        var e = new Entry { type = type, t = t, from = t.position, fromRot = t.rotation, k = -delay / FlyTime };
        t.SetParent(transform, true);
        items.Add(e);
        Feel(true);
    }

    // Spawn a fresh item at a world position and fly it in.
    public void Add(Item type, Vector3 fromWorld, float delay = 0f)
    {
        var t = ItemPool.Get(type);
        t.position = fromWorld;
        Push(type, t, delay);
    }

    // Restore from a save: appear in place, no flight.
    public void AddInstant(Item type)
    {
        var t = ItemPool.Get(type);
        t.position = transform.position;
        t.rotation = transform.rotation;
        t.SetParent(transform, true);
        items.Add(new Entry { type = type, t = t, from = t.position, fromRot = t.rotation, k = 1f });
        t.localPosition = Slot(items.Count - 1);
        t.localScale = Vector3.one * Items.Scale(type) / Mathf.Max(0.001f, transform.lossyScale.x);
    }

    public Transform Pop(out Item type)
    {
        var e = items[items.Count - 1];
        items.RemoveAt(items.Count - 1);
        type = e.type;
        Settle(e);
        e.t.SetParent(null, true);
        Feel(false);
        return e.t;
    }

    public Transform PopType(Item type)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].type != type) continue;
            var e = items[i];
            items.RemoveAt(i);
            Settle(e);
            e.t.SetParent(null, true);
            Feel(false);
            return e.t;
        }
        return null;
    }

    public void Clear()
    {
        foreach (var e in items) ItemPool.Release(e.type, e.t);
        items.Clear();
        maxed = false;
    }

    // Move the top item into another stack. Returns true if something moved.
    public bool TransferTo(ItemStack dst, Item? only = null, bool overfill = false)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var e = items[i];
            if (only.HasValue && e.type != only.Value) continue;
            if (!dst.CanAccept(e.type, overfill)) return false;
            items.RemoveAt(i);
            Settle(e);
            Feel(false);
            dst.Push(e.type, e.t);
            return true;
        }
        return false;
    }

    public IEnumerable<Item> Types() { foreach (var e in items) yield return e.type; }

    // Only the player's hands talk back (crew and station stacks stay silent): a tick per item, and a double tap
    // with a thunk on the item that fills them, once until they drop below capacity again.
    void Feel(bool added)
    {
        var g = Game.I;
        if (!g || !g.Player || g.Player.Stack != this) return;
        if (items.Count < Capacity) maxed = false;
        if (added && !maxed && items.Count >= Capacity)
        {
            maxed = true;
            Haptic.Max();
            if (Sfx.I) Sfx.I.MaxThunk();
        }
        else Haptic.Tick();
    }

    // An item leaving mid-squash takes its true scale with it: belts and Fly keep whatever scale they are handed.
    void Settle(Entry e)
    {
        if (e.land >= 1f) return;
        e.land = 1f;
        e.t.localScale = Vector3.one * Items.Scale(e.type) / Mathf.Max(0.001f, transform.lossyScale.x);
    }

    Vector3 Slot(int index)
    {
        int per = Cols * Rows;
        int layer = index / per, inLayer = index % per;
        int c = inLayer % Cols, r = inLayer / Cols;
        float x = (c - (Cols - 1) * 0.5f) * Cell.x;
        float z = (r - (Rows - 1) * 0.5f) * Cell.y;
        float y = 0;
        if (per == 1)
        {
            for (int i = 0; i < index; i++) y += Items.Height(items[i].type);
        }
        else if (index < items.Count) y = layer * Items.Height(items[index].type);
        return new Vector3(x, y, z);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        float unit = 1f / Mathf.Max(0.001f, transform.lossyScale.x);
        int per = Cols * Rows;
        if (maxed && items.Count < Capacity) maxed = false;   // a capacity upgrade re-arms the hands-full cue
        bool ripple = rippleT < 1f;
        if (ripple) rippleT += dt;
        for (int i = 0; i < items.Count; i++)
        {
            var e = items[i];
            var local = Slot(i);
            if (per == 1) local += Sway * local.y;
            if (e.k < 1f)
            {
                e.k += dt / FlyTime;
                float k = Mathf.Clamp01(e.k);
                if (e.k <= 0f) { e.t.position = e.from; continue; }
                var target = transform.TransformPoint(local);
                float ek = 1f - (1f - k) * (1f - k);
                e.t.position = Vector3.Lerp(e.from, target, ek) + Vector3.up * Mathf.Sin(k * Mathf.PI) * ArcHeight;
                e.t.rotation = Quaternion.Slerp(e.fromRot, transform.rotation, ek);
                float s = Items.Scale(e.type) * (1f + Mathf.Sin(k * Mathf.PI) * 0.25f);
                e.t.localScale = Vector3.one * s * unit;
                if (e.k >= 1f) { e.land = 0f; rippleAt = i; rippleT = 0f; }   // touched down: squash from the next frame, and send a dip down the pile
            }
            else
            {
                // the dip: whatever sits under the item that just landed sinks a little, each one a beat after the one above it
                if (ripple && i < rippleAt && (rippleAt - i) % per == 0)
                {
                    int d = (rippleAt - i) / per;
                    float u = (rippleT - d * RippleStep) / RippleLen;
                    if (u > 0f && u < 1f) local.y -= Mathf.Sin(u * Mathf.PI) * 0.06f * unit / (1f + 0.3f * d);
                }
                e.t.localPosition = Vector3.Lerp(e.t.localPosition, local, 1f - Mathf.Exp(-dt * 25f));
                e.t.localRotation = Spin ? Quaternion.Euler(0, Time.time * 40f + i * 17f, 0) : Quaternion.identity;
                float s = Items.Scale(e.type) * unit;
                if (e.land < 1f)
                {
                    // 1.15 wide / 0.8 tall on touchdown, back to rest through a slight overshoot
                    float q = (1f - e.land) * Mathf.Cos(e.land * Mathf.PI * 1.5f);
                    e.t.localScale = new Vector3(s * (1f + 0.15f * q), s * (1f - 0.2f * q), s * (1f + 0.15f * q));
                    e.land += dt / LandTime;
                }
                else e.t.localScale = Vector3.one * s;
            }
        }
    }
}
