using UnityEngine;

// Game feel: pooled particles (Fx) and haptic patterns (Haptic). Both are static, build what they need on
// first use, and are safe to call from anywhere at any rate.
public static class Fx
{
    static FxRunner run;
    internal static bool Quitting;

    // the editor can enter play mode without reloading statics: start clean
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { run = null; Quitting = false; }

    public static void Puff(Vector3 pos) { var r = Runner(); if (r) r.Puff(pos); }
    public static void Coins(Vector3 pos, int count = 10) { var r = Runner(); if (r) r.Coins(pos, count); }
    public static void Confetti(Vector3 pos) { var r = Runner(); if (r) r.Confetti(pos); }
    public static void Dust(Vector3 pos, float radius = 1.5f) { var r = Runner(); if (r) r.Dust(pos, radius); }

    // A root object, so Game.BuildWorld (which destroys the World root and the crew, nothing else) leaves it
    // alone when a new depot opens. If anything does destroy it, the next call builds another.
    static FxRunner Runner()
    {
        if (run) return run;
        if (Quitting || !Application.isPlaying) return null;
        var go = new GameObject("Fx");
        Object.DontDestroyOnLoad(go);
        return run = go.AddComponent<FxRunner>();
    }
}

// Every piece is a camera-facing quad inside ONE preallocated mesh: one material, one draw call while anything
// is alive, none when idle. Slots are a ring, so a burst that needs more than is free takes over the oldest pieces.
public class FxRunner : MonoBehaviour
{
    const int Max = 96;
    const byte Soft = 0, Coin = 1, Flake = 2;          // looks = cells of the atlas
    const float TAU = Mathf.PI * 2f;
    const float Floor = 0.09f;                         // the depot floor is y = 0: coins bounce on it, confetti settles
    static readonly Bounds Everywhere = new Bounds(Vector3.zero, Vector3.one * 500f);

    struct Piece
    {
        public Vector3 pos, vel;
        public float age, life;                        // life <= 0: free slot
        public float size, grow, aspect;               // grow: size multiplier reached at the end (dust swells)
        public float grav, drag, rot, spin, flip, flipRate;
        public Color32 col;
        public byte look;
    }

    readonly Piece[] p = new Piece[Max];
    readonly Vector3[] verts = new Vector3[Max * 4];
    readonly Color32[] cols = new Color32[Max * 4];
    readonly Vector2[] uvs = new Vector2[Max * 4];
    readonly byte[] uvLook = new byte[Max];
    int head, live;
    bool uvDirty;
    Mesh mesh; Material mat; Texture2D tex; MeshRenderer mr;
    Color32 dust, gold, goldPale;
    Color32[] party;

    void Awake()
    {
        for (int i = 0; i < Max; i++) uvLook[i] = 255;
        var tris = new int[Max * 6];
        for (int i = 0; i < Max; i++)
        {
            int v = i * 4, t = i * 6;                  // same corner order and winding as Kit.Quad
            tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 3; tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 1;
        }
        mesh = new Mesh { name = "fx" };
        mesh.MarkDynamic();
        mesh.vertices = verts; mesh.uv = uvs; mesh.colors32 = cols; mesh.triangles = tris;
        mesh.bounds = Everywhere;

        tex = Atlas();
        // Kit.UnlitAlpha is Sprites/Default: unlit, alpha blended, no depth write, and it multiplies by vertex colour,
        // which is what lets every look and tint share this one material.
        var src = Kit.UnlitAlpha;
        mat = src ? new Material(src) : new Material(Shader.Find("Sprites/Default"));
        mat.name = "fx"; mat.mainTexture = tex; mat.color = Color.white;
        mat.renderQueue = 3100;                        // after the floor decals: they sort by distance and would paint over us

        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        mr = gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        mr.sortingOrder = 20;                          // above the world-space signs (10 and 12)
        mr.enabled = false;

        dust = Tint("#EEF2FA", 0.7f);
        gold = Tint("#FFC93C"); goldPale = Tint("#FFE27A");
        party = new[] { Tint("#FFC93C"), Tint("#FF5C9A"), Tint("#5CE1FF"), Tint("#8CFF9E"), Tint("#FF8A3C"), Tint("#FFFFFF") };
    }

    void OnDestroy()
    {
        if (mesh) Destroy(mesh);
        if (mat) Destroy(mat);
        if (tex) Destroy(tex);
    }

    void OnApplicationQuit() { Fx.Quitting = true; }

    // Vertex colours skip the colour-space conversion material colours get, so do it here if the project ever goes linear.
    static Color32 Tint(string hex, float a = 1f)
    {
        var c = Kit.A(Kit.Hex(hex), a);
        return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
    }

    // 64x64, four 32 px cells: soft puff, coin, confetti flake, one spare. Shapes stop short of their cell's edge
    // so bilinear filtering never pulls a neighbour in.
    static Texture2D Atlas()
    {
        const int n = 64, c = 32;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "fx", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            int cell = (y / c) * 2 + x / c;
            float u = (x % c + .5f) / c * 2f - 1f, v = (y % c + .5f) / c * 2f - 1f;
            float d = Mathf.Sqrt(u * u + v * v) / 0.9f;
            float a = 0f, l = 1f;
            if (cell == Soft) { a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a); }
            else if (cell == Coin) { a = Mathf.Clamp01((1f - d) * 7f); l = d > 0.74f ? 0.74f : d > 0.5f && d < 0.6f ? 0.86f : 1f; }   // darker rim, embossed ring
            else if (cell == Flake) a = Mathf.Clamp01((0.86f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 8f);
            byte lum = (byte)(l * 255f);
            px[y * n + x] = new Color32(lum, lum, lum, (byte)(a * 255f));
        }
        t.SetPixels32(px); t.Apply(false, true);
        return t;
    }

    ref Piece Spawn(byte look, Vector3 pos, Vector3 vel, float life, float size, Color32 col)
    {
        int i = head; head = (head + 1) % Max;
        if (p[i].life <= 0f) live++;                   // otherwise the oldest piece gives up its slot
        if (uvLook[i] != look)
        {
            uvLook[i] = look; uvDirty = true;
            float u = (look % 2) * 0.5f, w = (look / 2) * 0.5f; int v = i * 4;
            uvs[v] = new Vector2(u, w); uvs[v + 1] = new Vector2(u + 0.5f, w); uvs[v + 2] = new Vector2(u, w + 0.5f); uvs[v + 3] = new Vector2(u + 0.5f, w + 0.5f);
        }
        p[i] = new Piece { look = look, pos = pos, vel = vel, life = life, size = size, col = col, grow = 1f, aspect = 1f };
        return ref p[i];
    }

    // ---------------------------------------------------------------- the four effects
    public void Puff(Vector3 at)
    {
        const int n = 9;
        for (int i = 0; i < n; i++)
        {
            float a = (i + Random.value) * (TAU / n);  // evenly around, jittered
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            ref Piece q = ref Spawn(Soft, at + dir * 0.08f, dir * Random.Range(0.9f, 1.7f) + Vector3.up * Random.Range(0.3f, 1f), Random.Range(0.32f, 0.48f), Random.Range(0.16f, 0.22f), dust);
            q.grow = 2.1f; q.drag = 4.5f;
        }
    }

    public void Coins(Vector3 at, int count)
    {
        count = Mathf.Clamp(count, 1, 32);
        at.y = Mathf.Max(at.y, Floor);
        for (int i = 0; i < count; i++)
        {
            float a = Random.value * TAU;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            ref Piece q = ref Spawn(Coin, at + dir * 0.1f, dir * Random.Range(0.6f, 2f) + Vector3.up * Random.Range(4.2f, 6.8f), Random.Range(0.75f, 1f), Random.Range(0.16f, 0.2f), i % 3 == 0 ? goldPale : gold);
            q.grav = 15f; q.flip = Random.value * TAU; q.flipRate = Random.Range(9f, 16f);
        }
    }

    public void Confetti(Vector3 at)
    {
        const int n = 24;
        int c0 = Random.Range(0, party.Length);
        for (int i = 0; i < n; i++)
        {
            float a = Random.value * TAU;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            ref Piece q = ref Spawn(Flake, at + Vector3.up * 0.2f, dir * Random.Range(1.5f, 4.5f) + Vector3.up * Random.Range(6.5f, 10.5f), Random.Range(1f, 1.4f), Random.Range(0.15f, 0.21f), party[(c0 + i) % party.Length]);
            // heavy drag: a quick burst about a unit and a half up, then a slow flutter down
            q.grav = 12f; q.drag = 4f; q.aspect = 0.6f;
            q.rot = Random.value * TAU; q.spin = Random.Range(-9f, 9f); q.flip = Random.value * TAU; q.flipRate = Random.Range(8f, 15f);
        }
    }

    public void Dust(Vector3 at, float radius)
    {
        radius = Mathf.Clamp(radius, 0.3f, 6f);
        int n = Mathf.Clamp(Mathf.RoundToInt(radius * 8f), 10, 20);
        at.y += 0.12f;
        const float drag = 3.5f;
        float big = Mathf.Lerp(0.85f, 1.35f, Mathf.InverseLerp(0.5f, 3f, radius));
        for (int i = 0; i < n; i++)
        {
            float a = (i + Random.value * 0.6f) * (TAU / n);
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            // starts on a circle a little over half the radius and coasts out to about the full radius
            float v0 = radius * 0.55f * drag * Random.Range(0.85f, 1.15f);
            ref Piece q = ref Spawn(Soft, at + dir * (radius * 0.55f), dir * v0 + Vector3.up * Random.Range(0.15f, 0.5f), Random.Range(0.5f, 0.7f), Random.Range(0.2f, 0.28f) * big, dust);
            q.grow = 2.2f; q.drag = drag;
        }
    }

    // ---------------------------------------------------------------- one loop moves and draws everything
    void LateUpdate()
    {
        if (live == 0) return;
        // unscaled so a burst still plays out under the pause menu; clamped so nothing leaps after a hitch or a return from background
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        var cam = Game.I ? Game.I.Cam : null;
        if (!cam) cam = Camera.main;
        Vector3 right = Vector3.right, up = Vector3.up;
        if (cam) { var ct = cam.transform; right = ct.right; up = ct.up; }

        for (int i = 0; i < Max; i++)
        {
            ref Piece q = ref p[i];
            if (q.life <= 0f) continue;
            int v = i * 4;
            q.age += dt;
            if (q.age >= q.life)
            {
                q.life = 0f; live--;
                verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero;   // zero-area quad: draws nothing
                continue;
            }
            q.vel.y -= q.grav * dt;
            q.vel *= Mathf.Max(0f, 1f - q.drag * dt);
            q.pos += q.vel * dt;
            if (q.look != Soft && q.pos.y < Floor && q.vel.y < 0f)
            {
                q.pos.y = Floor;
                if (q.look == Coin) { q.vel = new Vector3(q.vel.x * 0.55f, -q.vel.y * 0.38f, q.vel.z * 0.55f); q.flipRate *= 0.6f; }   // one lively bounce, then small ones
                else { q.vel = Vector3.zero; q.grav = q.spin = q.flipRate = 0f; }                                                       // paper lands and lies still while it fades
            }
            q.rot += q.spin * dt; q.flip += q.flipRate * dt;

            float k = q.age / q.life, tail = Mathf.Clamp01((1f - k) / 0.3f);   // tail: 1 until the last 30% of life, then down to 0
            float s = q.size, a = 1f, fx = 1f, fy = 1f;
            if (q.look == Soft) { s *= 1f + (q.grow - 1f) * (1f - (1f - k) * (1f - k)); a = Mathf.Min(1f, k * 12f) * (1f - k); }
            else if (q.look == Coin) { s *= tail; fx = Mathf.Max(0.15f, Mathf.Abs(Mathf.Cos(q.flip))); }      // a coin turning on its edge
            else { s *= 0.6f + 0.4f * tail; a = tail; fy = q.aspect * Mathf.Max(0.2f, Mathf.Abs(Mathf.Cos(q.flip))); }   // paper tumbling

            float cs = Mathf.Cos(q.rot), sn = Mathf.Sin(q.rot);
            Vector3 ax = (right * cs + up * sn) * (s * 0.5f * fx), ay = (up * cs - right * sn) * (s * 0.5f * fy);
            verts[v] = q.pos - ax - ay; verts[v + 1] = q.pos + ax - ay; verts[v + 2] = q.pos - ax + ay; verts[v + 3] = q.pos + ax + ay;
            var c = q.col; c.a = (byte)(c.a * a);
            cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = c;
        }

        mesh.vertices = verts; mesh.colors32 = cols;
        if (uvDirty) { mesh.uv = uvs; uvDirty = false; }
        mesh.bounds = Everywhere;                      // assigning vertices may refit the bounds; never let the mesh be culled
        mr.enabled = live > 0;
    }
}

// Haptic patterns on top of Mobile.Vibrate, which owns the "haptics_off" toggle. iOS picks its impact style from
// the duration (<= 15 ms light, <= 60 medium, longer heavy); Android plays the duration at the amplitude (1-255).
public static class Haptic
{
    const float TickGap = 0.06f;
    static float lastTick = -1f, busyFrom = -1f, busyUntil;
    static int busyLevel;
    static HapticRunner runner;
    internal static bool Quitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { lastTick = busyFrom = -1f; busyUntil = 0f; busyLevel = 0; runner = null; Quitting = false; }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now - lastTick < TickGap || !Begin(0, 0.02f)) return;
        lastTick = now;
        Buzz(10, 90);
    }

    public static void Medium() { if (Begin(1, 0.06f)) Buzz(30, 160); }

    // two even taps
    public static void Max() { if (Begin(2, 0.2f)) { Buzz(24, 210); Later(0.09f, 24, 210); } }

    // a thump and a lighter echo
    public static void Heavy() { if (Begin(3, 0.25f)) { Buzz(70, 255); Later(0.12f, 30, 140); } }

    // A weaker cue never cuts a stronger one short (on Android a new vibration replaces the one playing),
    // and the same cue twice in a moment is one cue.
    static bool Begin(int level, float hold)
    {
        float now = Time.unscaledTime;
        if (now < busyUntil && level < busyLevel) return false;
        if (level == busyLevel && now - busyFrom < 0.05f) return false;
        busyLevel = level; busyFrom = now; busyUntil = now + hold;
        return true;
    }

    internal static void Buzz(int ms, int amplitude)
    {
        if (Mobile.Native) { Mobile.Vibrate(ms, amplitude); return; }
        if (PlayerPrefs.GetInt("haptics_off", 0) == 1) return;   // the browser path does not check the toggle itself
        WebBridge.Vibrate(ms);
    }

    static void Later(float delay, int ms, int amplitude)
    {
        if (!runner)
        {
            if (Quitting || !Application.isPlaying) return;
            var go = new GameObject("Haptic");
            Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<HapticRunner>();
        }
        runner.Set(Time.unscaledTime + delay, ms, amplitude);
    }
}

// The second tap of Max and Heavy. A timer instead of a coroutine: nothing is allocated per call, and a tap the
// app slept through is dropped instead of going off when the player comes back.
public class HapticRunner : MonoBehaviour
{
    float due; int ms, amplitude;

    void Awake() { enabled = false; }

    public void Set(float at, int ms, int amplitude) { due = at; this.ms = ms; this.amplitude = amplitude; enabled = true; }

    void Update()
    {
        float now = Time.unscaledTime;
        if (now < due) return;
        enabled = false;
        if (now - due < 0.1f) Haptic.Buzz(ms, amplitude);   // any later (a long hitch) and it reads as a stray buzz
    }

    void OnApplicationPause(bool paused) { if (paused) enabled = false; }
    void OnApplicationFocus(bool focus) { if (!focus) enabled = false; }
    void OnApplicationQuit() { Haptic.Quitting = true; enabled = false; }
}
