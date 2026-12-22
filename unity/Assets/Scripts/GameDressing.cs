using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// World dressing: where the depot is (a glass strip in the deck with the world drifting by below, and the same world under
// the deck edges) and how far it has come (the crew corner, the cargo yard, the crane and beacons).
// Everything here is read from the save (Save.depot, Save.done, Save.shipped): it writes nothing and changes no gameplay.
// Game.cs calls BuildDressing() at the end of every world build and RefreshDressing() whenever a pad is finished.
public partial class Game
{
    // ---------------------------------------------------------------- layout (the deck is x -15..15, z -11..11)
    // The orbit window: two panes of one strip, x0 z0 x1 z1 each. It runs up the lane the player starts in, left of centre,
    // between the x = -6.5 lane line and the pick rack. The lane line at z = -0.2 crosses on the deck between the panes.
    static readonly float[] DressPanes = { -6.05f, -4.05f, -3.45f, -0.6f, -6.05f, 0.2f, -3.45f, 2.3f };
    const float PlanetDepth = 30f;       // how far under the deck the world plane really is
    const float PlanetPeriod = 32f;      // world units the texture covers on that plane before it repeats
    const float DressGroundY = -0.5f;    // the ground behind the back wall (Game.BuildExterior stands its props at this height)
    const float DressWallTop = 4.34f;    // top of the back wall's cap beam
    static readonly int[] DressPadSteps = { 3, 6, 9 };                  // crew corner; the trophy waits for every pad
    static readonly int[] DressShipSteps = { 100, 500, 2000, 10000 };   // cargo yard, lifetime boxes shipped

    // ---------------------------------------------------------------- state (all of it rebuilt with the world)
    const int DressMax = 16;
    Transform dressRoot;
    readonly GameObject[] dressGroups = new GameObject[DressMax];
    readonly Vector3[] dressAnchor = new Vector3[DressMax];   // where a group is, for "is it on screen yet"
    readonly int[] dressNeedPads = new int[DressMax];         // pads built to earn it (-1: every pad)
    readonly int[] dressNeedShip = new int[DressMax];         // or lifetime boxes shipped (0: a pad step)
    readonly bool[] dressOn = new bool[DressMax];             // earned (it may still be waiting to be revealed)
    int dressCount, dressPending, dressGen;
    int dressNextShip = int.MaxValue;                         // the next shipped total that earns something
    bool dressLive;                                           // false while the world is being built: earned pieces just appear
    float dressRevealAt;

    // shared by every build: never one per renderer, never one per rebuild
    static Texture2D dressPlanetTex; static int dressPlanetFor = -1;
    static Material dressPlanetMat, dressGlassMat, dressGlowMat, dressGoldMat, dressPlinthMat;
    static Mesh dressPaneMesh, dressGlassMesh, dressFarMesh, dressTrophy;
    static readonly Dictionary<string, Material> dressMats = new Dictionary<string, Material>();
    static readonly List<GameObject> dressBakeList = new List<GameObject>();

    // ======================================================================
    void BuildDressing()
    {
        // cosmetic only: nothing in here may ever stop the floor from being built
        try { DressBuild(); } catch (Exception e) { Debug.LogException(e); }
    }

    void RefreshDressing()
    {
        try { DressRefresh(); } catch (Exception e) { Debug.LogException(e); }
    }

    void DressBuild()
    {
        dressGen++;   // pop-ins still running belong to the world that was just destroyed
        dressLive = false; dressCount = 0; dressPending = 0; dressNextShip = int.MaxValue; dressRevealAt = 0;
        for (int i = 0; i < DressMax; i++) { dressGroups[i] = null; dressOn[i] = false; }
        if (!world || Save == null) return;
        dressRoot = new GameObject("Dressing").transform;
        dressRoot.SetParent(world, false);
        int di = ((Save.depot % 3) + 3) % 3;   // 0 Luna, 1 Mars, 2 Europa
        if (!dressGlowMat) dressGlowMat = new Material(Kit.UnlitAlpha) { name = "beacon glow", mainTexture = Kit.Glow, color = new Color(1f, 0.55f, 0.15f, 0.6f) };
        var drv = dressRoot.gameObject.AddComponent<DressingDriver>();
        drv.Glow = dressGlowMat;
        try { DressWindow(di, drv); } catch (Exception e) { Debug.LogException(e); }   // the window failing must not cost the corner, or the other way round
        DressBreakCorner();
        DressYard();
        DressFullHouse();
        DressRefresh();
        dressLive = true;
    }

    // Shows what the save has earned. Cheap (a dozen integer compares) and safe to call any number of times.
    // On load a piece is simply there. During play it is held back until the camera is looking at its spot, then pops in.
    void DressRefresh()
    {
        if (!dressRoot || Save == null) return;
        int pads = 0;
        for (int i = 0; i < Save.done.Count; i++) if (Save.done[i] != "newdepot") pads++;
        int shipped = Save.shipped, full = Mathf.Max(12, PadsTotal);
        int next = int.MaxValue, pending = 0; bool nav = false;
        for (int i = 0; i < dressCount; i++)
        {
            int ship = dressNeedShip[i];
            if (ship > shipped && ship < next) next = ship;
            bool want = ship > 0 ? shipped >= ship : pads >= (dressNeedPads[i] < 0 ? full : dressNeedPads[i]);
            var go = dressGroups[i];
            if (!go) continue;
            if (want != dressOn[i])
            {
                dressOn[i] = want;
                if (!want) { go.SetActive(false); nav = true; }
                else if (!dressLive) { go.SetActive(true); DressBake(go); nav = true; }
                else dressRevealAt = Mathf.Max(dressRevealAt, Time.unscaledTime + (ship > 0 ? 0.3f : 3f));   // a pad's own banner (2.6 s) plays out first
            }
            if (dressOn[i] && !go.activeSelf) pending++;
        }
        dressNextShip = next; dressPending = pending;
        if (nav) NavGrid.MarkDirty();
    }

    // One earned piece at a time, and only once its spot is on screen (and the player is not standing in it).
    void DressReveal()
    {
        if (Time.unscaledTime < dressRevealAt || !Cam) return;
        for (int i = 0; i < dressCount; i++)
        {
            var go = dressGroups[i];
            if (!go || !dressOn[i] || go.activeSelf) continue;
            var vp = Cam.WorldToViewportPoint(dressAnchor[i]);
            if (vp.z <= 0 || vp.x < 0.06f || vp.x > 0.94f || vp.y < 0.1f || vp.y > 0.9f) continue;
            var gt = go.transform;
            if (Player)
            {
                bool near = false; var pp = Player.transform.position;
                for (int c = 0; c < gt.childCount && !near; c++)
                {
                    var ch = gt.GetChild(c); var d = ch.position - pp; d.y = 0;
                    // a solid block must not appear around the player: test its whole footprint, not just its middle
                    if (ch.TryGetComponent<BoxCollider>(out var box)) near = Mathf.Abs(d.x) < box.size.x * 0.5f + 0.6f && Mathf.Abs(d.z) < box.size.z * 0.5f + 0.6f;
                    else near = d.sqrMagnitude < 1.5f;
                }
                if (near) continue;
            }
            go.SetActive(true);
            NavGrid.MarkDirty();   // its blocks (if it has any) are solid from now on, exactly like Game.Collide's
            StartCoroutine(DressPop(go, dressGen));
            dressPending--;
            dressRevealAt = Time.unscaledTime + 0.4f;
            break;
        }
    }

    // Each piece swells up from its own base, one after the other, with a ring of dust as it starts.
    IEnumerator DressPop(GameObject group, int gen)
    {
        var gt = group.transform;
        var pieces = new List<Transform>(); var scales = new List<Vector3>();
        for (int i = 0; i < gt.childCount; i++)
        {
            var c = gt.GetChild(i);
            if (c.name == "block") continue;
            pieces.Add(c); scales.Add(c.localScale); c.localScale = Vector3.zero;
        }
        const float each = 0.42f, gap = 0.13f;
        float total = each + gap * Mathf.Max(0, pieces.Count - 1), time = 0; int dusted = 0;
        while (time < total)
        {
            if (gen != dressGen || !group) yield break;
            time += Time.deltaTime;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (i == dusted && time >= i * gap) { Fx.Dust(pieces[i].position, 1.2f); dusted++; }
                pieces[i].localScale = scales[i] * Kit.EaseOutBack(Mathf.Clamp01((time - i * gap) / each));
            }
            yield return null;
        }
        if (gen != dressGen || !group) yield break;
        for (int i = 0; i < pieces.Count; i++) pieces[i].localScale = scales[i];
        DressBake(group);
    }

    // ---------------------------------------------------------------- building blocks
    Transform DressGroup(string name, Vector3 anchor, int needPads, int needShip)
    {
        var go = new GameObject(name);
        go.transform.SetParent(dressRoot, false);
        go.SetActive(false);
        int i = dressCount++;
        dressGroups[i] = go; dressAnchor[i] = anchor; dressNeedPads[i] = needPads; dressNeedShip[i] = needShip; dressOn[i] = false;
        return go.transform;
    }

    // A kit model standing at `pos`, scaled so its longest footprint side (or its height) is `size`. `height` is how tall it ends up.
    static GameObject DressProp(string path, float size, Transform parent, Vector3 pos, float yaw, out float height, bool byHeight = false, bool shadows = true)
    {
        var go = Kit.Spawn(path, 1f, null);
        var b = Kit.WorldBounds(go);
        float s = size / Mathf.Max(0.01f, byHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z));
        height = b.size.y * s;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * s;
        DressShare(go, path.Substring(0, path.IndexOf('/')), shadows);
        return go;
    }

    // Every kit file carries its own copy of the kit's materials ("wood" in the table, "wood" in the stool...). Dressing that
    // uses the same-named, same-coloured, same-textured material draws with one shared instance instead (the first one seen):
    // identical on screen, fewer state changes, and one batch per material wherever the meshes can be combined.
    static void DressShare(GameObject go, string kit, bool shadows)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials; bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (!m || !m.HasProperty("_Color") || !m.HasProperty("_MainTex")) continue;
                string key = kit + "/" + m.name + "/" + ColorUtility.ToHtmlStringRGBA(m.color);
                if (dressMats.TryGetValue(key, out var shared) && shared)
                {
                    if (shared != m && shared.shader == m.shader && shared.mainTexture == m.mainTexture) { mats[i] = shared; changed = true; }
                }
                else dressMats[key] = m;
            }
            if (changed) r.sharedMaterials = mats;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // Solid like every other prop on the deck: a plain box collider on the default layer, which is what stops the player
    // (a CharacterController) and what NavGrid rasterises. It lives in its group, so it only exists once the group is shown.
    static void DressBlock(Transform group, float x0, float z0, float x1, float z1)
    {
        var go = new GameObject("block");
        go.transform.SetParent(group, false);
        go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, 0.5f, (z0 + z1) * 0.5f);
        go.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, 1f, z1 - z0);
    }

    // Once a group has stopped moving its meshes are combined, so pieces sharing a material leave in one draw call.
    // Only meshes with Read/Write can be combined at run time: the kits import without it today (Editor/KenneyImport.cs),
    // so this is a no-op for them until that changes, and it never logs about the ones it has to leave alone.
    static void DressBake(GameObject group)
    {
        dressBakeList.Clear();
        foreach (var mf in group.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
            var r = mf.GetComponent<MeshRenderer>();
            if (r && !r.isPartOfStaticBatch && r.sharedMaterial && r.sharedMaterial.renderQueue < 2500) dressBakeList.Add(mf.gameObject);
        }
        if (dressBakeList.Count >= 2) StaticBatchingUtility.Combine(dressBakeList.ToArray(), group);
    }

    static Material DressSolid(ref Material m, Color c, float gloss)
    {
        if (!m) { m = new Material(Shader.Find("Standard")) { color = c }; m.SetFloat("_Glossiness", gloss); }
        return m;
    }

    // ======================================================================
    // The crew's break corner: against the back wall between the two docks (x -5.7..0.35, z 8.5..11), behind the pick rack.
    // No station, pad, zone or lane is there and no route passes it: crew walk zone to zone and the nearest zone (03, restock)
    // ends at z 7.6. It fills in as pads are built.
    void DressBreakCorner()
    {
        // 3 pads: a plant at each end
        var g = DressGroup("Break3", new Vector3(-2.65f, 0.5f, 10.3f), DressPadSteps[0], 0);
        DressProp("Furniture/pottedPlant", 1.15f, g, new Vector3(-5.3f, 0, 10.4f), 0, out _, true);
        DressProp("Furniture/plantSmall2", 0.8f, g, new Vector3(-0.05f, 0, 10.45f), 0, out _, true, false);
        DressBlock(g, -5.7f, 10f, -4.9f, 11f);
        DressBlock(g, -0.45f, 10.05f, 0.35f, 11f);

        // 6 pads: a table, two stools and the coffee machine
        g = DressGroup("Break6", new Vector3(-2.2f, 0.6f, 9.8f), DressPadSteps[1], 0);
        DressProp("Furniture/tableRound", 1.5f, g, new Vector3(-2.2f, 0, 9.8f), 0, out float top);
        DressProp("Furniture/kitchenCoffeeMachine", 0.5f, g, new Vector3(-2.15f, top, 9.95f), 200, out _, false, false);
        DressProp("Furniture/stoolBar", 0.62f, g, new Vector3(-3.2f, 0, 9.6f), 80, out _, true, false);
        DressProp("Furniture/stoolBar", 0.62f, g, new Vector3(-1.2f, 0, 9.55f), -100, out _, true, false);
        DressBlock(g, -3.5f, 9f, -0.9f, 11f);

        // 9 pads: a rug under the table, a speaker and a lamp
        g = DressGroup("Break9", new Vector3(-2.6f, 0.6f, 10f), DressPadSteps[2], 0);
        DressProp("Furniture/rugRound", 2.3f, g, new Vector3(-2.2f, 0.004f, 9.7f), 0, out _, false, false);   // flat: you walk over it
        DressProp("Furniture/speaker", 1.1f, g, new Vector3(-4.45f, 0, 10.5f), 0, out _, true);
        DressProp("Furniture/lampSquareFloor", 1.6f, g, new Vector3(-0.72f, 0, 10.52f), 0, out _, true);
        DressBlock(g, -4.75f, 10.15f, -4.15f, 11f);
        DressBlock(g, -1f, 10.2f, -0.45f, 11f);

        // every pad: the trophy on its plinth
        g = DressGroup("BreakTrophy", new Vector3(-3.75f, 0.9f, 10.5f), -1, 0);
        var stand = new GameObject("trophy").transform;
        stand.SetParent(g, false); stand.localPosition = new Vector3(-3.75f, 0, 10.5f);
        var plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(plinth.GetComponent<Collider>());
        plinth.transform.SetParent(stand, false);
        plinth.transform.localPosition = new Vector3(0, 0.3f, 0); plinth.transform.localScale = new Vector3(0.5f, 0.6f, 0.5f);
        plinth.GetComponent<MeshRenderer>().sharedMaterial = DressSolid(ref dressPlinthMat, Kit.Hex("#2a3554"), 0.3f);
        var cup = Kit.MeshObj("cup", DressTrophy(), DressSolid(ref dressGoldMat, Kit.Hex("#ffc933"), 0.6f), stand);
        cup.transform.localPosition = new Vector3(0, 0.6f, 0);
        DressBlock(g, -4.1f, 10.15f, -3.4f, 11f);
    }

    // A gold cup built from the kit's sphere (the only curved mesh that needs no collider type): one mesh, one draw call.
    static Mesh DressTrophy()
    {
        if (dressTrophy) return dressTrophy;
        var s = Kit.SphereMesh;
        var parts = new[]
        {
            DressPart(s, new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.1f, 0.36f)),      // foot
            DressPart(s, new Vector3(0, 0.2f, 0), new Vector3(0.1f, 0.3f, 0.1f)),         // stem
            DressPart(s, new Vector3(0, 0.54f, 0), new Vector3(0.46f, 0.46f, 0.46f)),     // bowl
            DressPart(s, new Vector3(0, 0.74f, 0), new Vector3(0.5f, 0.07f, 0.5f)),       // rim
            DressPart(s, new Vector3(-0.27f, 0.54f, 0), new Vector3(0.16f, 0.28f, 0.08f)),
            DressPart(s, new Vector3(0.27f, 0.54f, 0), new Vector3(0.16f, 0.28f, 0.08f)), // handles
        };
        dressTrophy = new Mesh { name = "trophy" };
        dressTrophy.CombineMeshes(parts, true, true);
        dressTrophy.RecalculateBounds();
        return dressTrophy;
    }
    static CombineInstance DressPart(Mesh m, Vector3 pos, Vector3 scale) => new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, Quaternion.identity, scale) };

    // ======================================================================
    // The cargo yard: stacks on the ground behind the back wall that grow with lifetime boxes shipped. Two plots, chosen clear
    // of every theme's exterior props and 2+ units from the truck lanes (x = +-10.5):
    //   right x 4.2..6.9, z 17.7..20.6  (in frame from dock 07, where the boxes go out)      left x -6.9..-3.6, z 18.0..19.9
    // z 15.3 and beyond is the ground the play camera sees over the wall. No colliders: nothing out here is in the nav grid.
    void DressYard()
    {
        const float y = DressGroundY;
        var right = new Vector3(5.55f, 0.4f, 18.9f); var left = new Vector3(-5.2f, 0.4f, 18.9f);
        var g = DressGroup("Yard100", right, 0, DressShipSteps[0]);
        DressProp("Base/cargo_A_stacked", 1.5f, g, new Vector3(5f, y, 18.45f), 6, out float hStackR, false, false);
        DressProp("Base/cargo_B", 1f, g, new Vector3(6.3f, y, 18.3f), 18, out float hCrateR, false, false);

        g = DressGroup("Yard500", left, 0, DressShipSteps[1]);
        DressProp("Base/containers_A", 1.7f, g, new Vector3(-5.95f, y, 18.95f), 0, out float hTankL, false, false);
        DressProp("Base/cargo_B_stacked", 1.5f, g, new Vector3(-4.4f, y, 18.9f), -8, out float hStackL, false, false);

        g = DressGroup("Yard2000", right, 0, DressShipSteps[2]);
        DressProp("Base/containers_B", 1.5f, g, new Vector3(6.1f, y, 19.8f), 90, out float hTankR, false, false);
        DressProp("Base/cargo_A_packed", 0.95f, g, new Vector3(5f, y + hStackR, 18.45f), 30, out _, false, false);
        DressProp("Base/cargo_A", 1f, g, new Vector3(4.75f, y, 19.95f), -12, out _, false, false);

        // 10,000: a second tier on both plots (two groups, so each pops in when its own plot is on screen)
        g = DressGroup("Yard10000R", right + Vector3.up, 0, DressShipSteps[3]);
        DressProp("Base/cargo_B_stacked", 1.2f, g, new Vector3(6.1f, y + hTankR, 19.8f), 12, out _, false, false);
        DressProp("Base/cargo_B_packed", 0.9f, g, new Vector3(6.3f, y + hCrateR, 18.3f), -20, out _, false, false);
        g = DressGroup("Yard10000L", left + Vector3.up, 0, DressShipSteps[3]);
        DressProp("Base/cargo_A_stacked", 1.3f, g, new Vector3(-4.4f, y + hStackL, 18.9f), 25, out _, false, false);
        DressProp("Base/cargo_A_packed", 0.95f, g, new Vector3(-5.95f, y + hTankL, 18.95f), -20, out _, false, false);
    }

    // Every pad built: a tower crane behind the wall between the docks, its jib showing over the top, and a flashing beacon
    // above each dock door.
    void DressFullHouse()
    {
        var g = DressGroup("Crane", new Vector3(0.5f, 3.2f, 13.3f), -1, 0);
        var crane = DressProp("Factory/crane", 3.8f, g, new Vector3(0.35f, DressGroundY, 13.3f), 90, out _, false, false);
        // The jib has to run along the wall toward -x, where no theme stands anything tall. Find the mast (the tallest part),
        // turn the crane round if the jib came out the other way, and stand the mast at x = 1.55 (jib tip near x = -1.5).
        MeshFilter mast = null; float tall = 0;
        foreach (var mf in crane.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            float hgt = mf.sharedMesh.bounds.size.y * mf.transform.lossyScale.y;
            if (hgt > tall) { tall = hgt; mast = mf; }
        }
        if (mast)
        {
            float mx = mast.transform.TransformPoint(mast.sharedMesh.bounds.center).x;
            if (mx < Kit.WorldBounds(crane).center.x - 0.05f) { crane.transform.Rotate(0, 180f, 0); mx = 2f * crane.transform.position.x - mx; }
            crane.transform.position += new Vector3(1.55f - mx, 0, 0);
        }

        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 10.5f;
            g = DressGroup(side < 0 ? "BeaconL" : "BeaconR", new Vector3(x, DressWallTop + 0.5f, 11.05f), -1, 0);
            DressProp("Factory/warning-orange", 1f, g, new Vector3(x, DressWallTop, 11.05f), 0, out float hb, true, false);
            var glow = Kit.MeshObj("glow", Kit.Quad, dressGlowMat, g);   // faces the play camera, which never turns
            glow.transform.localPosition = new Vector3(x, DressWallTop + hb * 0.85f, 10.95f);
            glow.transform.localRotation = Quaternion.Euler(Sign.Pitch, 0, 0);
            glow.transform.localScale = Vector3.one * 1.7f;
            var mr = glow.GetComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }
    }

    // ======================================================================
    // The orbit window. Three draw calls, no colliders, nothing in the nav grid:
    //   1 the panes: the world's texture on a quad just above the deck (drawn after the solid scene, so crew and stacks cover it)
    //   2 the glass: frame, tint, glints and the light off the limb, as vertex colours in one mesh
    //   3 the world itself: the same texture on a huge quad PlanetDepth under the deck, which is what shows in the void
    //     under the front edge and beside the rails
    // The unlit material (Sprites/Default) has no texture offset, so nothing scrolls by material: the far quad really moves,
    // and each frame the panes get the texture coordinates of the piece of that quad the camera would see through them.
    // That keeps the two views one world, and gives the glass true parallax as the camera follows the player.
    void DressWindow(int di, DressingDriver drv)
    {
        var tex = DressPlanet(di);
        if (!dressPlanetMat) dressPlanetMat = new Material(Kit.UnlitAlpha) { name = "planet", renderQueue = 2450 };
        dressPlanetMat.mainTexture = tex; dressPlanetMat.color = Color.white;
        if (!dressGlassMat) dressGlassMat = new Material(Kit.UnlitAlpha) { name = "glass", renderQueue = 2451 };

        Color tint = di == 0 ? new Color(0.62f, 0.78f, 1f, 0.1f) : di == 1 ? new Color(1f, 0.8f, 0.68f, 0.08f) : new Color(0.6f, 0.95f, 1f, 0.1f);
        Color limb = di == 0 ? new Color(0.75f, 0.86f, 1f, 0.14f) : di == 1 ? new Color(1f, 0.7f, 0.48f, 0.22f) : new Color(1f, 0.58f, 0.22f, 0.5f);   // Europa: Jupiter's light
        Color warm = di == 2 ? new Color(1f, 0.72f, 0.46f) : di == 1 ? new Color(1f, 0.92f, 0.86f) : Color.white;
        Color frame = Kit.Hex("#8796b8"), lip = Kit.Hex("#141b30"), dark = new Color(0, 0, 0, 0.38f), none = new Color(0, 0, 0, 0);

        var panes = new DressMesh(); var glass = new DressMesh();
        const float fw = 0.13f, lw = 0.04f, yPane = 0.008f, yGlass = 0.011f;
        for (int p = 0; p + 3 < DressPanes.Length; p += 4)
        {
            float x0 = DressPanes[p], z0 = DressPanes[p + 1], x1 = DressPanes[p + 2], z1 = DressPanes[p + 3];
            float ix0 = x0 + fw, iz0 = z0 + fw, ix1 = x1 - fw, iz1 = z1 - fw, w = ix1 - ix0, sh = Mathf.Min(0.3f, w * 0.2f);
            panes.Rect(ix0, iz0, ix1, iz1, yPane, new Color(0.93f, 0.93f, 0.93f, 1f));
            glass.Rect(ix0, iz0, ix1, iz1, yGlass, tint);
            // light off the limb, from the +x side
            Color l0 = Kit.A(limb, 0);
            glass.Rect(ix1 - w * 0.6f, iz0, ix1, iz1, yGlass, l0, limb, l0, limb);
            // the frame's depth: a soft shadow inside each edge
            glass.Rect(ix0, iz0, ix0 + sh, iz1, yGlass, dark, none, dark, none);
            glass.Rect(ix1 - sh, iz0, ix1, iz1, yGlass, none, dark, none, dark);
            glass.Rect(ix0, iz0, ix1, iz0 + sh, yGlass, dark, dark, none, none);
            glass.Rect(ix0, iz1 - sh, ix1, iz1, yGlass, none, none, dark, dark);
            // two slanted glints
            float slant = w * 0.3f;
            DressGlint(glass, ix0 + w * 0.14f, ix0 + w * 0.36f, slant, iz0, iz1, yGlass, new Color(1, 1, 1, 0.1f));
            DressGlint(glass, ix0 + w * 0.46f, ix0 + w * 0.54f, slant, iz0, iz1, yGlass, new Color(1, 1, 1, 0.07f));
            // frame, then the dark lip where it meets the glass
            glass.Rect(x0, z0, ix0, z1, yGlass, frame); glass.Rect(ix1, z0, x1, z1, yGlass, frame);
            glass.Rect(ix0, z0, ix1, iz0, yGlass, frame); glass.Rect(ix0, iz1, ix1, z1, yGlass, frame);
            glass.Rect(ix0, iz0, ix0 + lw, iz1, yGlass, lip); glass.Rect(ix1 - lw, iz0, ix1, iz1, yGlass, lip);
            glass.Rect(ix0, iz0, ix1, iz0 + lw, yGlass, lip); glass.Rect(ix0, iz1 - lw, ix1, iz1, yGlass, lip);
        }

        // the far quad: opaque over the part any camera can reach, fading to nothing at its edges (no hard horizon line);
        // on Europa it warms toward +x, the side Jupiter is on
        var far = new DressMesh();
        float[] fx = { -170f, -125f, -12f, 40f, 125f, 170f }, fz = { -105f, -65f, 105f, 150f };
        Color FarAt(int ix, int iz)
        {
            Color c = Color.Lerp(Color.white, warm, ix <= 2 ? 0f : ix == 3 ? 0.75f : 1f) * 0.88f;
            c.a = ix == 0 || ix == fx.Length - 1 || iz == 0 || iz == fz.Length - 1 ? 0f : 1f;
            return c;
        }
        for (int iz = 0; iz + 1 < fz.Length; iz++)
            for (int ix = 0; ix + 1 < fx.Length; ix++)
                far.Rect(fx[ix], fz[iz], fx[ix + 1], fz[iz + 1], 0, FarAt(ix, iz), FarAt(ix + 1, iz), FarAt(ix, iz + 1), FarAt(ix + 1, iz + 1));

        if (dressPaneMesh) Destroy(dressPaneMesh);
        if (dressGlassMesh) Destroy(dressGlassMesh);
        if (dressFarMesh) Destroy(dressFarMesh);
        dressPaneMesh = panes.Build("orbit panes"); dressPaneMesh.MarkDynamic();
        dressGlassMesh = glass.Build("orbit glass");
        dressFarMesh = far.Build("planet", 1f / PlanetPeriod);

        DressFlat("OrbitWindow", dressPaneMesh, dressPlanetMat);
        DressFlat("OrbitGlass", dressGlassMesh, dressGlassMat);
        var farGo = DressFlat("Planet", dressFarMesh, dressPlanetMat);
        farGo.transform.localPosition = new Vector3(0, -PlanetDepth, 0);

        drv.PaneMesh = dressPaneMesh; drv.Far = farGo.transform;
        drv.Base = panes.U.ToArray(); drv.Uv = new Vector2[drv.Base.Length];
        drv.Velocity = new Vector2(0.07f, -0.3f);   // the world slides toward the front edge: the station is flying "up" the screen
        drv.Aim();
    }

    static void DressGlint(DressMesh m, float xa, float xb, float slant, float z0, float z1, float y, Color c)
    {
        m.Quad(new Vector3(xa, y, z0), new Vector3(xb, y, z0), new Vector3(xa + slant, y, z1), new Vector3(xb + slant, y, z1), c, c, c, c);
    }

    GameObject DressFlat(string name, Mesh mesh, Material mat)
    {
        var go = Kit.MeshObj(name, mesh, mat, dressRoot);
        var mr = go.GetComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go;
    }

    // Flat quads in the floor plane with a colour per corner. Texture coordinates default to (x, z) x uvScale.
    sealed class DressMesh
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector2> U = new List<Vector2>();
        public readonly List<Color> C = new List<Color>();
        public readonly List<int> T = new List<int>();

        // corners: near-left, near-right, far-left, far-right
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
        {
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            U.Add(new Vector2(a.x, a.z)); U.Add(new Vector2(b.x, b.z)); U.Add(new Vector2(c.x, c.z)); U.Add(new Vector2(d.x, d.z));
            C.Add(ca); C.Add(cb); C.Add(cc); C.Add(cd);
            T.Add(i); T.Add(i + 2); T.Add(i + 3); T.Add(i); T.Add(i + 3); T.Add(i + 1);
        }
        public void Rect(float x0, float z0, float x1, float z1, float y, Color c00, Color c10, Color c01, Color c11)
            => Quad(new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), c00, c10, c01, c11);
        public void Rect(float x0, float z0, float x1, float z1, float y, Color c) => Rect(x0, z0, x1, z1, y, c, c, c, c);

        public Mesh Build(string name, float uvScale = 1f)
        {
            var m = new Mesh { name = name };
            m.SetVertices(V);
            if (uvScale != 1f) { var u = new List<Vector2>(U.Count); foreach (var p in U) u.Add(p * uvScale); m.SetUVs(0, u); }
            else m.SetUVs(0, U);
            m.SetColors(C);
            m.SetTriangles(T, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    // Lives on the Dressing root (so it goes with the world). Each frame it slides the far quad, pulses the beacons and
    // watches for the next shipped milestone; just before the play camera renders (so after every LateUpdate has moved it)
    // it re-aims the panes. No allocations.
    sealed class DressingDriver : MonoBehaviour
    {
        public Mesh PaneMesh; public Transform Far; public Material Glow;
        public Vector2[] Base, Uv;      // the panes' corners on the floor (x, z), and the texture coordinates sent each frame
        public Vector2 Velocity;        // world units a second, on the far plane
        Vector2 drift;

        void OnEnable() { Camera.onPreCull += PreCull; }
        void OnDisable() { Camera.onPreCull -= PreCull; }
        void PreCull(Camera cam) { var g = I; if (g && cam == g.Cam) Aim(); }

        void LateUpdate()
        {
            var g = I;
            if (!g || g.Save == null) return;
            if (g.Save.shipped >= g.dressNextShip) g.RefreshDressing();
            if (g.dressPending > 0) g.DressReveal();
            if (Glow) Glow.color = new Color(1f, 0.55f, 0.15f, 0.3f + 0.5f * Mathf.Abs(Mathf.Sin(Time.time * 2.6f)));
            if (!Far) return;
            float dt = Time.deltaTime;
            drift.x = Mathf.Repeat(drift.x + Velocity.x * dt, PlanetPeriod);
            drift.y = Mathf.Repeat(drift.y + Velocity.y * dt, PlanetPeriod);   // a whole period further on is the same picture
            Far.localPosition = new Vector3(drift.x, -PlanetDepth, drift.y);
        }

        // A sight line from the camera through the floor point P meets the far plane at P + (P - C) * k, k = depth / camera height:
        // each pane corner gets the texture coordinate the far quad has there.
        public void Aim()
        {
            var g = I;
            if (!g || !g.Cam || !PaneMesh || Uv == null) return;
            var cp = g.Cam.transform.position;
            float k = PlanetDepth / Mathf.Max(4f, cp.y), s = (1f + k) / PlanetPeriod;
            float ox = (-cp.x * k - drift.x) / PlanetPeriod, oy = (-cp.z * k - drift.y) / PlanetPeriod;
            for (int i = 0; i < Uv.Length; i++) { Uv[i].x = Base[i].x * s + ox; Uv[i].y = Base[i].y * s + oy; }
            PaneMesh.SetUVs(0, Uv);
        }
    }

    // ======================================================================
    // The world below, as one tiling texture per theme: made once, reused until the theme changes (then the old one is freed).
    //   Luna: grey regolith, dark maria, raised-rim craters.   Mars: rust and ochre, dark basalt patches, winding canyons, a few craters.
    //   Europa: white-blue ice crossed by long red-brown lineae and fine blue cracks.
    static Texture2D DressPlanet(int di)
    {
        if (dressPlanetTex && dressPlanetFor == di) return dressPlanetTex;
        if (dressPlanetTex) Destroy(dressPlanetTex);
        int mem = SystemInfo.systemMemorySize;   // MB; 0 where the platform will not say
        int size = mem > 0 && mem < 3500 ? 256 : 512;   // small phones: a quarter of the work and the memory
        var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "planet" + di, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        t.SetPixels32(DressPlanetPixels(di, size));
        t.Apply(true, true);   // and drop the CPU copy
        dressPlanetTex = t; dressPlanetFor = di;
        return t;
    }

    //<planet>
    static Color32[] DressPlanetPixels(int di, int n)
    {
        var rng = new System.Random(4101 + di * 97);
        int nn = n * n;
        float q = n / 512f;   // sizes below are in texels of the 512 version
        float[] h = new float[nn], alb = new float[nn], big = new float[nn], m1 = new float[nn], m2 = new float[nn];
        float amp = 0.5f;
        for (int c = 4; c <= 64; c *= 2) { DressNoise(h, n, c, amp, rng); amp *= 0.5f; }      // relief, 0..1
        amp = 0.5f;
        for (int c = 3; c <= 24; c *= 2) { DressNoise(alb, n, c, amp, rng); amp *= 0.5f; }    // brightness, 0..1
        DressNoise(big, n, 3, 0.6f, rng); DressNoise(big, n, 7, 0.4f, rng);                   // the big shapes, 0..1

        Color lo, hi, c1, c2; float relief, s1, s2;
        if (di == 0)
        {
            lo = Kit.Hex("#555a66"); hi = Kit.Hex("#d0d3da"); c1 = Kit.Hex("#3c404b"); c2 = c1; s1 = 0.62f; s2 = 0; relief = 3.2f * q;
            for (int i = 0; i < nn; i++) { m1[i] = DressStep(0.56f, 0.66f, big[i]); alb[i] = 0.2f + alb[i] * 0.75f; h[i] *= relief * (1f - 0.6f * m1[i]); }   // maria are dark and smooth
            for (int k = 0; k < 110; k++)   // many small, a few big: any pane-sized piece of it holds several
            {
                float u = (float)rng.NextDouble();
                DressCrater(h, alb, n, (float)rng.NextDouble() * n, (float)rng.NextDouble() * n, (3f + 36f * u * u * u) * q, 0.03f, 0.13f);
            }
        }
        else if (di == 1)
        {
            lo = Kit.Hex("#8e3f24"); hi = Kit.Hex("#eaa76a"); c1 = Kit.Hex("#53302c"); c2 = Kit.Hex("#3a1c18"); s1 = 0.72f; s2 = 0.85f; relief = 2.6f * q;
            var cn = new float[nn];
            DressNoise(cn, n, 2, 0.5f, rng); DressNoise(cn, n, 4, 0.3f, rng); DressNoise(cn, n, 9, 0.2f, rng);
            for (int i = 0; i < nn; i++)
            {
                m1[i] = DressStep(0.54f, 0.68f, big[i]);
                // canyons: stretches of one contour line of a slow noise, only out on the bright plains
                m2[i] = Mathf.Clamp01(1f - Mathf.Abs(cn[i] - 0.5f) / 0.014f) * (1f - DressStep(0.4f, 0.52f, big[i]));
                alb[i] = 0.15f + alb[i] * 0.8f;
                h[i] = h[i] * relief - m2[i] * 1.1f * q;
            }
            for (int k = 0; k < 42; k++)
            {
                float u = (float)rng.NextDouble();
                DressCrater(h, alb, n, (float)rng.NextDouble() * n, (float)rng.NextDouble() * n, (3.5f + 24f * u * u * u) * q, 0.026f, 0.07f);
            }
        }
        else
        {
            lo = Kit.Hex("#a9cfe6"); hi = Kit.Hex("#f8fcff"); c1 = Kit.Hex("#a05f45"); c2 = Kit.Hex("#5f93b8"); s1 = 0.8f; s2 = 0.6f; relief = 1.1f * q;
            DressStrokes(m1, n, rng, 17, 1.2f * q, 2.8f * q, 0.02f, 0.006f);   // lineae: long sweeping arcs
            DressStrokes(m2, n, rng, 26, 0.5f * q, 1.1f * q, 0.12f, 0f);       // hairline cracks: thin and wandering
            for (int i = 0; i < nn; i++)
            {
                float chaos = DressStep(0.56f, 0.7f, big[i]);   // mottled, browner "chaos" patches
                alb[i] = 0.35f + alb[i] * 0.65f - chaos * 0.22f;
                m1[i] = Mathf.Max(m1[i], chaos * 0.3f);
                h[i] = h[i] * relief * (1f + chaos) - (m1[i] * 0.55f + m2[i] * 0.3f) * q;
            }
        }

        // Shade the relief and colour it. The light comes from the top left of the screen whatever the scene's sun does:
        // lit from below, the eye reads a crater as a dome.
        var px = new Color32[nn];
        const float lx = -0.6f, ly = 0.8f, shadeK = 6f;
        for (int y = 0; y < n; y++)
        {
            int row = y * n, up = (y + 1) % n * n, dn = (y + n - 1) % n * n;
            for (int x = 0; x < n; x++)
            {
                int i = row + x;
                float gx = (h[row + (x + 1) % n] - h[row + (x + n - 1) % n]) * 0.5f, gy = (h[up + x] - h[dn + x]) * 0.5f;
                float shade = Mathf.Clamp(1f - shadeK * (gx * lx + gy * ly), 0.5f, 1.45f);   // a slope that rises toward the light faces away from it
                float a = Mathf.Clamp01(alb[i]), k1 = m1[i] * s1, k2 = m2[i] * s2;
                float r = lo.r + (hi.r - lo.r) * a, gr = lo.g + (hi.g - lo.g) * a, b = lo.b + (hi.b - lo.b) * a;
                r += (c1.r - r) * k1; gr += (c1.g - gr) * k1; b += (c1.b - b) * k1;
                r += (c2.r - r) * k2; gr += (c2.g - gr) * k2; b += (c2.b - b) * k2;
                px[i] = new Color32((byte)(Mathf.Clamp01(r * shade) * 255f), (byte)(Mathf.Clamp01(gr * shade) * 255f), (byte)(Mathf.Clamp01(b * shade) * 255f), 255);
            }
        }
        return px;
    }

    static float DressStep(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

    // Adds amp x value noise on a cells x cells lattice that wraps at the texture's edges, so the result tiles with no seam.
    static void DressNoise(float[] dst, int n, int cells, float amp, System.Random rng)
    {
        var lat = new float[cells * cells];
        for (int i = 0; i < lat.Length; i++) lat[i] = (float)rng.NextDouble();
        var i0 = new int[n]; var i1 = new int[n]; var f = new float[n];
        for (int x = 0; x < n; x++)
        {
            float u = x * cells / (float)n; int c = (int)u; float t = u - c;
            i0[x] = c % cells; i1[x] = (c + 1) % cells; f[x] = t * t * (3f - 2f * t);
        }
        for (int y = 0; y < n; y++)
        {
            int r0 = i0[y] * cells, r1 = i1[y] * cells, row = y * n; float fy = f[y];
            for (int x = 0; x < n; x++)
            {
                float a = lat[r0 + i0[x]], b = lat[r0 + i1[x]], c = lat[r1 + i0[x]], d = lat[r1 + i1[x]];
                float top = a + (b - a) * f[x], bot = c + (d - c) * f[x];
                dst[row + x] += (top + (bot - top) * fy) * amp;
            }
        }
    }

    // A bowl with a raised rim and a paler ring of ejecta, wrapped at the edges. Depth scales with the radius, so craters of
    // every size catch the light alike.
    static void DressCrater(float[] h, float[] alb, int n, float cx, float cy, float r, float depth, float ejecta)
    {
        int R = Mathf.CeilToInt(r * 2f), x0 = Mathf.FloorToInt(cx), y0 = Mathf.FloorToInt(cy);
        for (int dy = -R; dy <= R; dy++)
        {
            int row = ((y0 + dy) % n + n) % n * n;
            for (int dx = -R; dx <= R; dx++)
            {
                float ex = x0 + dx + 0.5f - cx, ey = y0 + dy + 0.5f - cy;
                float d = Mathf.Sqrt(ex * ex + ey * ey) / r;
                if (d > 2f) continue;
                int i = row + ((x0 + dx) % n + n) % n;
                float rim = (d - 1f) / 0.16f; rim = Mathf.Exp(-rim * rim);
                float bowl = d < 1f ? 1f - d * d : 0f;
                float ej = (d - 1.3f) / 0.4f;
                h[i] += r * depth * (0.55f * rim - bowl);
                alb[i] += ejecta * Mathf.Exp(-ej * ej) - 0.07f * bowl;
            }
        }
    }

    // Long wandering strokes (ice fractures), wrapped at the edges: the mask keeps the strongest stroke through each texel.
    static void DressStrokes(float[] m, int n, System.Random rng, int count, float wMin, float wMax, float wander, float bend)
    {
        for (int k = 0; k < count; k++)
        {
            float x = (float)rng.NextDouble() * n, y = (float)rng.NextDouble() * n, a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float w = wMin + (float)rng.NextDouble() * (wMax - wMin);
            float turn = ((float)rng.NextDouble() - 0.5f) * bend;   // each stroke keeps curving one way
            int steps = n / 3 + rng.Next(n), R = Mathf.CeilToInt(w + 1f);
            for (int s = 0; s < steps; s++)
            {
                a += turn + ((float)rng.NextDouble() - 0.5f) * wander;
                x += Mathf.Cos(a); y += Mathf.Sin(a);
                int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
                for (int dy = -R; dy <= R; dy++)
                {
                    int row = ((cy + dy) % n + n) % n * n;
                    for (int dx = -R; dx <= R; dx++)
                    {
                        float ex = cx + dx + 0.5f - x, ey = cy + dy + 0.5f - y;
                        float v = Mathf.Clamp01(w * 0.5f + 0.5f - Mathf.Sqrt(ex * ex + ey * ey));
                        int i = row + ((cx + dx) % n + n) % n;
                        if (v > m[i]) m[i] = v;
                    }
                }
            }
        }
    }
    //</planet>
}
