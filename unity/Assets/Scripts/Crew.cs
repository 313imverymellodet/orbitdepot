using System.Collections.Generic;
using UnityEngine;

// ---------------------------------------------------------------- Crew personality
// Who wears what, what they say and when, and the faces on the two machines.
// Everything here is decoration: it reads the floor and the Worker, and never moves, routes or times anyone.
// Statics hold only values, meshes and materials (which outlive a rebuilt depot); nothing here points at a Worker or a station.
public static class Crew
{
    // ---- looks, indexed by Worker.Job: Pally, Restocker, Picker, Packer, Sorter, Forklift, DockCrew
    // Bodies: RIO dark hair + satchel strap, JUNE ginger with two side buns, KAI glasses + green tee, NOVA long brown hair + work
    // jacket, ELI bald with a beard. Chosen for the hat as much as the face: the models with a top bun, a high ponytail or a
    // cap (female-a/c/d/e, male-c) hide half a hard hat from behind, which is the one thing the camera reads.
    static readonly string[] models = { null, "male-f", "female-b", "male-a", "female-f", null, "male-b" };
    // Hats are the name tag you can read from the camera: one bold hue each, none of them the boss's yellow or the floor's blue.
    static readonly Color[] hats =
    {
        Kit.Hex("#8ff6ff"),   // PALLY  (eye glow)
        Kit.Hex("#2fd2ff"),   // RIO    cyan
        Kit.Hex("#a8f03c"),   // JUNE   lime
        Kit.Hex("#ff4f45"),   // KAI    red
        Kit.Hex("#e85cff"),   // NOVA   magenta
        Kit.Hex("#ffb020"),   // FORK   (beacon amber)
        Kit.Hex("#f4f6fb"),   // ELI    white
    };
    static readonly Color[] vests =
    {
        Kit.Hex("#ff5f7a"),   // PALLY  (antenna tip)
        Kit.Hex("#ffe14a"),   // RIO    yellow
        Kit.Hex("#8f5cff"),   // JUNE   violet
        Kit.Hex("#f4f6fb"),   // KAI    white
        Kit.Hex("#19d3c5"),   // NOVA   teal
        Kit.Hex("#7a4a08"),   // FORK   (beacon, unlit)
        Kit.Hex("#ff7a2e"),   // ELI    orange
    };
    public const float Crown = 0.6713f;   // skull top of every Kenney mini character, in model units (hair and buns go higher)

    public static string Model(Worker.Job j) => models[(int)j];
    public static Color Hat(Worker.Job j) => hats[(int)j];
    public static Color Vest(Worker.Job j) => vests[(int)j];

    // One line about each of them, for hire cards and the like. Under 48 characters.
    public static string Bio(Worker.Job job) => job switch
    {
        Worker.Job.Pally => "PALLY hums show tunes while hauling pallets",
        Worker.Job.Restocker => "RIO knows every shelf by its first name",
        Worker.Job.Picker => "JUNE finds any box with both eyes closed",
        Worker.Job.Packer => "KAI tapes a box in 0.8 seconds flat",
        Worker.Job.Sorter => "NOVA and the robot arm are best friends",
        Worker.Job.Forklift => "FORK beeps politely before every reverse",
        _ => "ELI greets every truck like an old friend",
    };

    // ---- shared materials: one per colour, however many hats, vests and antennas wear it
    static readonly Dictionary<long, Material> solids = new Dictionary<long, Material>(), unlits = new Dictionary<long, Material>();
    static long Key(Color c, int extra) { Color32 k = c; return ((long)((k.r << 24) | (k.g << 16) | (k.b << 8) | k.a) << 32) | (uint)extra; }

    public static Material Solid(Color c, float gloss)
    {
        long key = Key(c, Mathf.RoundToInt(gloss * 100f));
        if (solids.TryGetValue(key, out var m) && m) return m;
        m = new Material(Shader.Find("Standard")) { color = c };
        m.SetFloat("_Glossiness", gloss);
        return solids[key] = m;
    }

    // Unlit = glowing: eyes and the beacon stay full-bright in any light and need no emission shader variant in the build.
    public static Material Unlit(Color c, Texture tex = null)
    {
        long key = Key(c, tex ? tex.GetHashCode() : 0);
        if (unlits.TryGetValue(key, out var m) && m) return m;
        m = new Material(Kit.UnlitAlpha) { mainTexture = tex, color = c };
        return unlits[key] = m;
    }

    // A unit cube built in code (CreatePrimitive would bring a collider along for a frame).
    static Mesh box;
    public static Mesh BoxMesh
    {
        get
        {
            if (box) return box;
            var v = new Vector3[24]; var n = new Vector3[24]; var t = new int[36];
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            for (int f = 0; f < 6; f++)
            {
                Vector3 d = dirs[f], a = new Vector3(d.y, d.z, d.x), b = Vector3.Cross(d, a);
                for (int k = 0; k < 4; k++)
                {
                    v[f * 4 + k] = (d + a * ((k & 1) == 0 ? -1 : 1) + b * ((k & 2) == 0 ? -1 : 1)) * 0.5f;
                    n[f * 4 + k] = d;
                }
                int i = f * 4, o = f * 6;
                t[o] = i; t[o + 1] = i + 1; t[o + 2] = i + 2; t[o + 3] = i + 1; t[o + 4] = i + 3; t[o + 5] = i + 2;   // clockwise from outside
            }
            box = new Mesh { name = "box", vertices = v, normals = n, triangles = t };
            box.RecalculateBounds();
            return box;
        }
    }

    public static GameObject Part(string name, Mesh mesh, Material m, Transform parent, Vector3 pos, Vector3 scale, bool shadow = true)
    {
        var go = Kit.MeshObj(name, mesh, m, parent);
        go.transform.localPosition = pos; go.transform.localScale = scale;
        if (!shadow) { var r = go.GetComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
        return go;
    }

    // A private dice: blinks and line picks never draw from UnityEngine.Random, so truck loads and anything else rolled
    // there come out exactly as they did before the crew learned to talk.
    static uint seed = 0x9e3779b9u;
    public static float Rand01() { seed = seed * 1664525u + 1013904223u; return (seed >> 8) * (1f / 16777216f); }

    // ---- barks: a short line floating over a crew member at a moment that means something
    public enum Moment { RackEmpty, CartFull, TruckIn, StorageEmpty, StorageFull, ChuteFull, Shipped, Teamwork, Power, Hired }
    public static bool Cheer(Moment m) => m == Moment.TruckIn || m == Moment.Shipped || m >= Moment.Teamwork;

    // Every line is under 22 characters. People, then PALLY (beeps), then FORK (honks); a machine with no line of its own uses the people's.
    static readonly string[][] people =
    {
        new[] { "Rack's empty, boss!", "Shelf's bare!", "Need more boxes!" },
        new[] { "Cart's full!", "Cart's stacked!", "Cart needs a run!" },
        new[] { "Truck's in!", "Fresh boxes!", "Delivery's here!" },
        new[] { "Storage is empty!", "Out of pallets!", "Need a pallet!" },
        new[] { "Storage is full!", "No room in storage!" },
        new[] { "Chute's full!", "Arm's got plenty!", "Sorter's stuffed!" },
        new[] { "Bin's away!", "Shipped it!", "Another one out!" },
        new[] { "Nice teamwork!", "Go team!", "Dream team, boss!" },
        new[] { "Power Pack! Let's go!", "Double time!", "Turbo mode!" },
        new[] { "Reporting for duty!", "Ready to work, boss!", "Let's do this!" },
    };
    static readonly string[][] pally =
    {
        null, null, null, null,
        new[] { "Beep! Storage full!", "Boop! All stacked!" },
        null, null,
        new[] { "Beep! Teamwork!", "Boop! Go team!" },
        new[] { "Turbo beep!", "Zoom zoom!" },
        new[] { "Beep boop! Hello!", "PALLY online!" },
    };
    static readonly string[][] fork =
    {
        null, null, null, null, null, null,
        new[] { "Honk! Bin's away!", "Beep beep! Shipped!", "Vroom! Payday!" },
        new[] { "Honk! Teamwork!", "Beep beep! Team!" },
        new[] { "Vroom! Turbo!", "Full speed ahead!" },
        new[] { "Honk! Let's roll!", "FORK on duty!" },
    };

    public const float Cooldown = 12f;    // real seconds between any two barks, whoever says them (a line is on screen for 1.3)
    public const float Range = 9f;        // only crew this close to the player speak
    const int Size = 38;                  // smaller than the game's own callouts (48-60)
    static float nextBarkAt;              // Time.unscaledTime
    static readonly int[] lastLine = new int[10];

    // Says one line over `w` if the floor allows it right now. All the limits live here, so no caller can get round them.
    public static bool Bark(Worker w, Moment m)
    {
        var g = Game.I; var ui = UI.I;
        if (!g || !ui || !w || !g.Player || !g.Cam || g.Save == null) return false;
        float now = Time.unscaledTime;
        if (nextBarkAt > now + Cooldown) nextBarkAt = 0f;                    // the clock restarted under us (editor replay without a domain reload)
        if (now < nextBarkAt) return false;                                  // one line at a time, and a breather after it
        if (g.Save.tut < (int)TutStep.Done) return false;                    // training has its own voice
        if (ui.Blocking || Ads.Showing) return false;                        // a card, the pause menu, the title or an ad is up
        if (g.TerminalZone && g.TerminalZone.PlayerIn) return false;         // the upgrade card (the one modal that does not block)
        var at = w.transform.position;
        var d = at - g.Player.transform.position; d.y = 0;
        if (d.sqrMagnitude > Range * Range) return false;

        var set = w.Kind == Worker.Job.Pally ? pally : w.Kind == Worker.Job.Forklift ? fork : people;
        var lines = set[(int)m] ?? people[(int)m];
        int i = Mathf.Min(lines.Length - 1, (int)(Rand01() * lines.Length));
        if (lines.Length > 1 && i == lastLine[(int)m]) i = (i + 1) % lines.Length;   // never the same words twice running
        string line = lines[i];

        // Near is not the same as on screen in portrait: keep the whole label inside the frame, clear of the HUD and the hint bar.
        at += Vector3.up * (w.Machine ? 2.2f : 2.6f);
        var vp = g.Cam.WorldToViewportPoint(at);
        float half = (line.Length * 20f + 48f) / 2160f;                      // label half-width as a share of the 1080-wide canvas
        if (vp.z <= 0f || vp.x < half + 0.02f || vp.x > 0.98f - half || vp.y < 0.16f || vp.y > 0.78f) return false;

        lastLine[(int)m] = i;
        nextBarkAt = now + Cooldown;
        ui.FloatText(at, line, Color.Lerp(Hat(w.Kind), Color.white, 0.3f), Size);
        return true;
    }
}

// ---------------------------------------------------------------- the machines' faces
// PALLY: a dark visor over the windscreen with two glowing eyes that blink, and a springy antenna.
// FORK: an amber beacon on the cab roof. Built from the shared box / sphere / quad with shared materials.
// Everything sits in front of the load bed, so a carried pallet or bin (as big as the truck) does not swallow it.
public class CrewBot : MonoBehaviour
{
    public bool Rolling;                 // driving or loaded: set by the Worker every frame
    Transform eyeL, eyeR, antenna, glow;
    MeshRenderer dome;
    float blinkT = 1.5f, blinkK, excite, amp, phase, eyeOpen = 1f;
    bool lit;
    const float Eye = 0.17f;
    static readonly Quaternion camFacing = Quaternion.Euler(Sign.Pitch, 0, 0);   // the game camera never turns

    public static CrewBot Attach(Transform root, Transform body, Worker.Job job)
    {
        var bot = root.gameObject.AddComponent<CrewBot>();
        var b = Kit.WorldBounds(body.gameObject);
        float top = b.max.y - root.position.y, front = b.max.z - root.position.z;   // the model faces +Z, cab first
        // parts are sized in world units and ride the body (so they bob with it): undo the body's fit-to-footprint scale
        var kit = new GameObject("kit").transform;
        kit.SetParent(body, false);
        kit.localScale = Vector3.one / Mathf.Max(0.01f, body.localScale.x);
        var dark = Crew.Solid(Kit.Hex("#121829"), 0.4f);
        if (job == Worker.Job.Pally)
        {
            var face = new GameObject("face").transform;
            face.SetParent(kit, false);
            face.localPosition = new Vector3(0, top - 0.085f, front - 0.1f);
            face.localRotation = Quaternion.Euler(35f, 0, 0);   // leaning back like the windscreen, but flatter: readable from above on any heading
            Crew.Part("visor", Crew.BoxMesh, dark, face, Vector3.zero, new Vector3(0.5f, 0.04f, 0.27f));
            var eye = Crew.Unlit(Crew.Hat(job), Kit.Disc);
            bot.eyeL = Crew.Part("eye", Kit.Quad, eye, face, new Vector3(-0.115f, 0.03f, 0), new Vector3(Eye, Eye, 1), false).transform;
            bot.eyeR = Crew.Part("eye", Kit.Quad, eye, face, new Vector3(0.115f, 0.03f, 0), new Vector3(Eye, Eye, 1), false).transform;
            bot.eyeL.localRotation = bot.eyeR.localRotation = Quaternion.Euler(90, 0, 0);   // lying on the visor, like a floor quad
            bot.antenna = new GameObject("antenna").transform;
            bot.antenna.SetParent(kit, false);
            bot.antenna.localPosition = new Vector3(0.22f, top - 0.02f, front - 0.29f);
            Crew.Part("stalk", Crew.BoxMesh, dark, bot.antenna, new Vector3(0, 0.19f, 0), new Vector3(0.035f, 0.38f, 0.035f));
            Crew.Part("tip", Kit.SphereMesh, Crew.Unlit(Crew.Vest(job)), bot.antenna, new Vector3(0, 0.4f, 0), Vector3.one * 0.12f, false);
        }
        else
        {
            var lamp = new GameObject("beacon").transform;
            lamp.SetParent(kit, false);
            lamp.localPosition = new Vector3(0, top * 0.91f, front - 0.225f);   // the cab roof, ahead of the bin
            Crew.Part("base", Crew.BoxMesh, dark, lamp, new Vector3(0, 0.025f, 0), new Vector3(0.17f, 0.05f, 0.17f));
            bot.dome = Crew.Part("dome", Kit.SphereMesh, Crew.Unlit(Crew.Vest(job)), lamp, new Vector3(0, 0.09f, 0), Vector3.one * 0.2f, false).GetComponent<MeshRenderer>();
            bot.glow = Crew.Part("glow", Kit.Quad, Crew.Unlit(Kit.A(Crew.Hat(job), 0.8f), Kit.Glow), lamp, new Vector3(0, 0.14f, 0), Vector3.one * 0.85f, false).transform;
            bot.glow.gameObject.SetActive(false);
        }
        return bot;
    }

    public void Excite(float secs) { excite = Mathf.Max(excite, secs); }

    void Update()
    {
        float dt = Time.deltaTime;
        bool excited = excite > 0f;
        if (excited) excite -= dt;
        if (eyeL)
        {
            // a blink every few seconds (quicker when excited); eyes go wide while excited
            if ((blinkT -= dt) <= 0f) { blinkK = 1f; blinkT = excited ? 0.4f : 2.2f + Crew.Rand01() * 2.6f; }
            blinkK = Mathf.MoveTowards(blinkK, 0f, dt / 0.14f);
            float open = (1f - 0.92f * Mathf.Sin(blinkK * Mathf.PI)) * (excited ? 1.25f : 1f);
            if (open != eyeOpen)
            {
                eyeOpen = open;
                var s = new Vector3(Eye * (excited ? 1.15f : 1f), Eye * open, 1f);
                eyeL.localScale = s; eyeR.localScale = s;
            }
            // the antenna quivers on the move and whips about when excited
            amp = Mathf.MoveTowards(amp, excited ? 20f : Rolling ? 7f : 1.5f, dt * 60f);
            float t = Time.time;
            antenna.localRotation = Quaternion.Euler(Mathf.Sin(t * 10.3f) * amp, 0, Mathf.Sin(t * 8.1f + 1.3f) * amp);
        }
        if (dome)
        {
            // a slow wink when parked, a working flash on the move: 1.25 per second at most, and only a few pixels of light
            phase += dt * (Rolling || excited ? 1.25f : 0.5f);
            if (phase >= 1f) phase -= Mathf.Floor(phase);
            bool on = phase < 0.38f;
            if (on != lit)
            {
                lit = on;
                dome.sharedMaterial = Crew.Unlit(on ? Crew.Hat(Worker.Job.Forklift) : Crew.Vest(Worker.Job.Forklift));
                glow.gameObject.SetActive(on);
            }
            if (on) glow.rotation = camFacing;
        }
    }
}

// ---------------------------------------------------------------- the crew's inner life (the other half of Worker, in Actors.cs)
// Runs after the job each frame and only reads it. Per frame it is a handful of compares; the floor is polled five times
// a second; a string is only touched when a line is actually said (and those are constants).
public partial class Worker
{
    public bool Machine => vehicle;
    bool Posing => shotT > 0f;           // a one-shot clip has the body: Rig.Loco leaves the base layer alone

    CrewBot bot;
    Zone srcZone, dstZone;               // the stations this shuttle runs between (set by Shuttle)
    Transform rootBone, legL, legR;
    Vector3 rootRest, rootSeat;
    Quaternion legLRest, legRRest, legLSeat, legRSeat;
    bool canSit, sitting, altHand, told, wasPower, primed, hasPend;
    float sitK, restT, sitAfter, shotT, hopT, senseT, quietT, teamT, nextTeamAt, nextTellAt, pendT;
    int lastState, lastLoose, lastLoad;
    Crew.Moment pend;
    const float SenseStep = 0.2f, HopLen = 0.34f;

    void InitLife(bool hired)
    {
        lastState = state;
        sitAfter = Kind == Job.DockCrew ? 15f : 9f + (int)Kind * 1.3f % 4f;   // staggered: the whole crew never sits down as one
        senseT = 0.03f * (int)Kind;                                           // ...and they poll the floor on different frames
        quietT = 6f;                                                          // a fresh floor settles before anyone comments on it
        if (anim) LearnSit();
        if (hired) { quietT = 2f; Pend(Crew.Moment.Hired, 0.7f); }            // hello first (once the pop-in has landed), shop talk after
    }

    // "sit" is a one-pose clip (hips down, legs out). idle, the clip a resting worker plays, keys neither hips nor legs, so
    // a cross-fade into sit would snap and a fade out of it would leave them on the floor for good. Instead the pose is
    // read from the clip once, here, and eased on and off the three bones it moves while idle keeps the top half breathing.
    void LearnSit()
    {
        var sit = anim["sit"];
        if (sit == null || !sit.clip) return;                                 // no such clip on this model: they stay on their feet
        var bones = anim.GetComponentsInChildren<Transform>();
        foreach (var t in bones) { if (t.name == "root") rootBone = t; else if (t.name == "leg-left") legL = t; else if (t.name == "leg-right") legR = t; }
        if (!rootBone || !legL || !legR) return;
        var pos = new Vector3[bones.Length]; var rot = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) { pos[i] = bones[i].localPosition; rot[i] = bones[i].localRotation; }
        rootRest = rootBone.localPosition; legLRest = legL.localRotation; legRRest = legR.localRotation;
        sit.clip.SampleAnimation(anim.gameObject, 0f);
        rootSeat = rootBone.localPosition; legLSeat = legL.localRotation; legRSeat = legR.localRotation;
        for (int i = 0; i < bones.Length; i++) { bones[i].localPosition = pos[i]; bones[i].localRotation = rot[i]; }
        canSit = (rootSeat - rootRest).sqrMagnitude > 1e-6f || Quaternion.Angle(legLSeat, legLRest) > 1f;
    }

    void Shot(string clip, int loops = 1, float speed = 1f)
    {
        if (!anim || !Arrived) return;
        float t = Rig.OneShot(anim, clip, loops, speed);
        if (t > 0f) shotT = t;
    }

    void Pend(Crew.Moment m, float delay) { pend = m; pendT = delay; hasPend = true; }
    bool Say(Crew.Moment m) => quietT <= 0f && Crew.Bark(this, m);

    // The body language that goes with a moment: a double nod and a hop for good news, a head shake for a snag.
    void React(bool cheer)
    {
        if (bot) bot.Excite(1.2f);
        else if (cheer) Shot("emote-yes", 2);
        else Shot("emote-no");
        if (cheer && Arrived && Stack.Empty && !sitting) hopT = HopLen;
    }

    void Life(float dt)
    {
        var g = Game.I;
        bool moving = !Arrived;
        if (bot) bot.Rolling = moving || !Stack.Empty;

        // a one-shot runs out on its own clock, or at once when there is somewhere to be
        if (shotT > 0f && ((shotT -= dt) <= 0f || moving)) shotT = 0f;

        // a new step of the job: bend to load, reach to unload
        if (state != lastState)
        {
            lastState = state;
            if (state == 2) Shot("pick-up", 1, 0.6f); else if (state == 4) Shot("interact-right");
        }

        // is there work in hand? (the two who stand at a station show it with their hands)
        bool working;
        switch (Kind)
        {
            case Job.Packer:
                working = g.Pack.Packing;
                if (working && shotT <= 0f) { altHand = !altHand; Shot(altHand ? "interact-left" : "interact-right"); }
                break;
            case Job.DockCrew:
                int loose = g.Dock.Loose.Count;
                working = loose != lastLoose;
                if (loose < lastLoose && shotT <= 0f) Shot("interact-right");   // a carton onto the pallet
                lastLoose = loose;
                break;
            default: working = state != 0; break;
        }

        // nothing to do for a while: take a seat. Any work has them straight back up (LateUpdate eases the pose)
        bool resting = canSit && !working && !moving && Stack.Empty;
        restT = resting ? restT + dt : 0f;
        sitting = resting && restT > sitAfter;

        if (hopT > 0f)
        {
            hopT -= dt;
            float y = hopT > 0f ? Mathf.Sin((1f - hopT / HopLen) * Mathf.PI) * 0.16f : 0f;
            if (vehicle) body.localPosition += new Vector3(0, y, 0); else body.localPosition = new Vector3(0, y, 0);
        }

        if (quietT > 0f) quietT -= dt;
        if (hasPend && (pendT -= dt) <= 0f)
        {
            hasPend = false;
            bool said = pend == Crew.Moment.Hired ? Crew.Bark(this, pend) : Say(pend);
            if (said || pend >= Crew.Moment.Power) React(true);   // everyone in the crew cheers a Power Pack and nods hello; one of them says it
        }
        if ((senseT -= dt) <= 0f) { senseT = SenseStep; Sense(g); }
    }

    // Five times a second: has something worth a word just happened at my station?
    void Sense(Game g)
    {
        var p = g.Player;
        if (!p) return;
        bool power = g.PowerLeft > 0f;
        if (!primed) { primed = true; wasPower = power; lastLoad = Stack.Count; }
        if (power && !wasPower) Pend(Crew.Moment.Power, 1.4f + 0.11f * (int)Kind);   // once the game's own POWER PACK! callout has gone
        wasPower = power;

        bool snag = false, beside;
        var m = Crew.Moment.Teamwork;
        switch (Kind)
        {
            case Job.Picker: snag = g.Rack.Stock <= 0 && g.Orders > 0; m = Crew.Moment.RackEmpty; break;
            case Job.Packer: snag = g.Pack.Cart.Full; m = Crew.Moment.CartFull; break;
            case Job.Restocker: snag = g.Bulk.Slots.Empty && g.Rack.Stock < g.Rack.Cap - 2; m = Crew.Moment.StorageEmpty; break;
            case Job.Pally: snag = g.Bulk.Slots.Full; m = Crew.Moment.StorageFull; break;
            case Job.Sorter: snag = g.Sort.Chute.Full; m = Crew.Moment.ChuteFull; break;
            case Job.DockCrew:
                var truck = g.Dock.Truck;   // "snag" is good news here: the truck has pulled up to the dock
                snag = truck && truck.gameObject.activeSelf && (truck.position - g.Dock.TruckDock).sqrMagnitude < 0.05f; m = Crew.Moment.TruckIn;
                break;
            case Job.Forklift:
                if (Stack.Count < lastLoad) Pend(Crew.Moment.Shipped, 1.1f);   // the bin went out (FORK only ever unloads at the bay); wait for the +$ callout there to clear
                lastLoad = Stack.Count;
                break;
        }
        // said once per occurrence, when the player is near enough to hear it, and not again by this worker for a while
        if (!snag) told = false;
        else if (!told && Time.time >= nextTellAt && Say(m)) { told = true; nextTellAt = Time.time + 40f; React(Crew.Cheer(m)); }

        // the boss working the same station, at the same time
        switch (Kind)
        {
            case Job.Packer: beside = g.Pack.Packing && g.Pack.PackZone.PlayerIn; break;
            case Job.DockCrew: beside = g.Dock.Zone.PlayerIn && !p.Stack.Empty && p.Stack.TopType == Item.Pallet; break;
            default: beside = (state == 2 && srcZone && srcZone.PlayerIn) || (state == 4 && dstZone && dstZone.PlayerIn); break;
        }
        teamT = beside ? teamT + SenseStep : 0f;
        if (teamT >= (Kind == Job.DockCrew ? 0.3f : 0.8f) && Time.time >= nextTeamAt && Say(Crew.Moment.Teamwork)) { nextTeamAt = Time.time + 60f; React(true); }
    }

    // After the Animation component has posed the body: ease the seat on or off.
    void LateUpdate()
    {
        if (!canSit || (!sitting && sitK <= 0f)) return;
        sitK = Mathf.MoveTowards(sitK, sitting ? 1f : 0f, Time.deltaTime / 0.28f);
        float k = sitK * sitK * (3f - 2f * sitK);
        bool walk = anim.IsPlaying("walk");   // walk keys hips and legs itself: blend from what it just wrote; otherwise from the rest pose
        rootBone.localPosition = Vector3.Lerp(walk ? rootBone.localPosition : rootRest, rootSeat, k);
        legL.localRotation = Quaternion.Slerp(walk ? legL.localRotation : legLRest, legLSeat, k);
        legR.localRotation = Quaternion.Slerp(walk ? legR.localRotation : legRRest, legRSeat, k);
    }
}
