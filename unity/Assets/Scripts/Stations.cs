using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ======================================================================
// Floor + signage
// ======================================================================

// A glowing floor circle. Everything interactive in the depot is "stand here".
public class Zone : MonoBehaviour
{
    public float Radius = 0.9f;
    public Color Color = Color.white;
    MeshRenderer ring, fill;
    public float Progress = -1f;   // >=0 shows a fill disc (pads)
    float pulse;

    public static Zone Make(Transform parent, Vector3 pos, float radius, Color c, string name = "zone", string number = null, string caption = "WALK HERE")
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var z = go.AddComponent<Zone>();
        z.Radius = radius; z.Color = c;
        z.ring = Kit.FloorQuad("ring", Kit.Ring, c, radius * 2f, go.transform, Vector3.zero, 0.03f);
        z.fill = Kit.FloorQuad("fill", Kit.Disc, Kit.A(c, 0.45f), 0.01f, go.transform, Vector3.zero, 0.035f);
        if (number != null)
        {
            FloorText.Make(go.transform, new Vector3(0, 0, 0.12f), number, 64, Kit.A(c, 0.55f), 0);
            if (!string.IsNullOrEmpty(caption)) FloorText.Make(go.transform, new Vector3(0, 0, -0.38f), caption, 24, Kit.A(c, 0.5f), 0);
        }
        return z;
    }

    public bool Has(Vector3 p)
    {
        var d = p - transform.position; d.y = 0;
        return d.sqrMagnitude < Radius * Radius;
    }

    public bool PlayerIn => Game.I.Player && Has(Game.I.Player.transform.position);

    void Update()
    {
        bool inside = PlayerIn;
        pulse = Mathf.MoveTowards(pulse, inside ? 1 : 0, Time.deltaTime * 6f);
        float s = Radius * 2f * (1f + pulse * 0.08f + Mathf.Sin(Time.time * 4f) * 0.015f);
        ring.transform.localScale = Vector3.one * s;
        ring.sharedMaterial.color = Kit.A(Color, 0.55f + pulse * 0.45f);
        if (Progress >= 0)
        {
            fill.enabled = true;
            fill.transform.localScale = Vector3.one * Radius * 1.75f * Mathf.Clamp01(Progress);
        }
        else
        {
            // standing in a zone lights it up
            fill.enabled = pulse > 0.01f;
            fill.transform.localScale = Vector3.one * Radius * 1.8f * pulse;
        }
    }
}

// Text painted on the floor (lane names, the depot logo, zone numbers).
public static class FloorText
{
    public static Text Make(Transform parent, Vector3 pos, string s, int size, Color c, float yaw, float width = 1200, TextAnchor align = TextAnchor.MiddleCenter)
    {
        var go = new GameObject("floortext", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = -5;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(width, size * 1.5f);
        rt.localPosition = pos + Vector3.up * 0.025f;
        rt.localRotation = Quaternion.Euler(90, yaw, 0);
        rt.localScale = Vector3.one * 0.01f;
        var t = new GameObject("t", typeof(RectTransform)).AddComponent<Text>();
        t.transform.SetParent(go.transform, false);
        var trt = t.rectTransform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
        t.font = Kit.Font; t.fontSize = size; t.alignment = align; t.color = c; t.text = s;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        return t;
    }
}

// An in-world signboard: dark card, accent stripe, small coloured title, big white value.
// Styles: Card (station status), Header (dock door), Callout (task nudges), Label (small tag).
//
// Cards and headers have two faces so the floor stays calm. The full face (title + value + bar) shows only when the
// player is within NearRange of the sign or the zone it serves, when its station raised Alert, or when it is the station
// the training step / objective arrow points at. Otherwise it folds into a title-only chip about a third as wide.
// Labels have no chip: they simply hide until the player is close. Callouts are shown and hidden by their station.
// The switch is a 0.15 s scale + fade of objects built once in Make: nothing is allocated or re-laid-out per frame.
[DefaultExecutionOrder(100)]   // after Game.LateUpdate has placed the camera, so the edge clamp uses this frame's view
public class Sign : MonoBehaviour
{
    public enum Style { Card, Header, Callout, Label }
    public Text Title, Value;
    public Image Bg, Stripe, Dot, BarBg, BarFill;
    public Color Accent;
    public float BobAmp;
    public bool Alert;                    // the station is full, empty or waiting on the player: stay expanded at any distance
    public const float Pitch = 50f;
    public const float MaxWidth = 3.2f;   // cards and headers are never wider than this (a portrait screen shows about 10 units)
    public const float NearRange = 6f;    // full card within this many units of the player
    public const float LabelRange = 4.5f, StaticRange = 3.5f;   // labels with live numbers / plain name labels
    const float FadeTime = 0.15f, Hysteresis = 0.6f, EdgeMargin = 0.14f;
    static readonly Color Ink = Kit.Hex("#0c1322");

    Style style;
    Canvas canvas;
    RectTransform rt, fullRt, chipRt;
    CanvasGroup fullCg, chipCg;
    Text chipText; Image chipDot;
    Vector3 basePos, worldBase, zoneA, zoneB;
    bool hasWorld, hasA, hasB, claimed, near, dotOn, fitDirty, barOn, barHot;
    int steps;                            // bit n set = always full while training step n is the current one
    int valueMax, valueMin;
    float valueRoom, titleRoom, halfFull, halfChip;
    float open = -1f, shown = -1f, ease = 1f, punch, lastScale, lastBob, lastSlide, barShown = -1f, barWant;
    long key = long.MinValue;
    string lastValue;

    public static Sign Make(Transform parent, Vector3 pos, float width, Color accent, string title, Style style = Style.Card)
    {
        if (style == Style.Card || style == Style.Header) width = Mathf.Min(width, MaxWidth);
        float h = style == Style.Card ? 1.32f : style == Style.Header ? 1.35f : style == Style.Callout ? 0.62f : 0.5f;
        var go = new GameObject("sign", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = style == Style.Callout ? 12 : 10;
        var s = go.AddComponent<Sign>();
        s.style = style; s.canvas = canvas;
        s.Accent = accent;
        s.rt = (RectTransform)go.transform;
        s.rt.sizeDelta = new Vector2(width * 100, h * 100);
        s.rt.localPosition = pos; s.basePos = pos;
        s.rt.localRotation = Quaternion.Euler(Pitch, 0, 0);
        s.rt.localScale = Vector3.one * 0.01f; s.lastScale = 0.01f;

        // ---- the full face
        var f = s.fullRt = Group(s.rt, "full", out s.fullCg);
        Stretch(f, 0);
        // drop shadow + card
        var sh = Img(f, Kit.RoundedSprite, new Color(0, 0, 0, 0.35f)); Stretch(sh.rectTransform, -2); sh.rectTransform.anchoredPosition = new Vector2(5, -7);
        s.Bg = Img(f, Kit.RoundedSprite, Kit.A(style == Style.Callout ? Kit.Hex("#0a0f1c") : Ink, 0.93f)); Stretch(s.Bg.rectTransform, 0);
        if (style == Style.Card || style == Style.Label)
        {
            s.Stripe = Img(f, null, accent);
            var srt = s.Stripe.rectTransform; srt.anchorMin = new Vector2(0, 0.12f); srt.anchorMax = new Vector2(0, 0.88f); srt.sizeDelta = new Vector2(style == Style.Label ? 6 : 9, 0); srt.anchoredPosition = new Vector2(style == Style.Label ? 10 : 14, 0);
        }
        if (style == Style.Header)
        {
            // hazard-striped top edge, like a dock door frame
            var top = Img(f, null, Kit.A(accent, 0.95f)); var trt = top.rectTransform;
            trt.anchorMin = new Vector2(0.03f, 1); trt.anchorMax = new Vector2(0.97f, 1); trt.sizeDelta = new Vector2(0, 8); trt.anchoredPosition = new Vector2(0, -6);
        }
        if (style == Style.Card || style == Style.Label)
        {
            // thin progress bar along the bottom edge (hidden until a station feeds it)
            s.BarBg = Img(f, null, new Color(1, 1, 1, 0.13f)); var brt = s.BarBg.rectTransform;
            brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(1, 0); brt.offsetMin = new Vector2(style == Style.Label ? 22 : 34, style == Style.Label ? 4 : 9); brt.offsetMax = new Vector2(-22, (style == Style.Label ? 4 : 9) + (style == Style.Label ? 4 : 6));
            s.BarFill = Img(brt, null, accent); var frt = s.BarFill.rectTransform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = new Vector2(0, 1); frt.offsetMin = frt.offsetMax = Vector2.zero;
            s.BarBg.gameObject.SetActive(false);
        }
        // Text may run to within a few units of the card edge; past that the font steps down (never under the minimum).
        switch (style)
        {
            case Style.Card:
                s.titleRoom = width * 100 - 38 - 40; s.valueRoom = width * 100 - 38 - 18; s.valueMax = 50; s.valueMin = 32;
                s.Title = Txt(f, title, 30, accent, TextAnchor.UpperLeft, new Vector2(34, -12));
                s.Value = Txt(f, "", 50, Color.white, TextAnchor.LowerLeft, new Vector2(34, 17));
                s.Dot = Img(f, Kit.DiscSprite, accent); var drt = s.Dot.rectTransform;
                drt.anchorMin = drt.anchorMax = new Vector2(1, 1); drt.sizeDelta = new Vector2(14, 14); drt.anchoredPosition = new Vector2(-22, -24);
                s.Dot.gameObject.SetActive(false);
                break;
            case Style.Header:
                s.titleRoom = s.valueRoom = width * 100 - 24; s.valueMax = 54; s.valueMin = 34;
                s.Title = Txt(f, title, 32, Kit.A(accent, 0.95f), TextAnchor.UpperCenter, new Vector2(0, -20));
                s.Value = Txt(f, "", 54, Color.white, TextAnchor.LowerCenter, new Vector2(0, 14));
                break;
            case Style.Callout:
                s.valueMax = s.valueMin = 40;
                s.Value = Txt(f, title, 40, Color.white, TextAnchor.MiddleCenter, Vector2.zero);
                s.BobAmp = 0.06f;
                // no wider than its words need
                width = Mathf.Min(width, (s.Value.preferredWidth + 64f) / 100f);
                s.rt.sizeDelta = new Vector2(width * 100, h * 100);
                s.valueRoom = width * 100;
                break;
            case Style.Label:
                s.valueMax = 30; s.valueMin = 26;   // was 26: about 10 pt on a phone
                s.Value = Txt(f, title, 30, accent, TextAnchor.MiddleLeft, new Vector2(26, 0));
                // a name label grows to hold its words (bin labels keep the width their spacing allows)
                width = Mathf.Max(width, (s.Value.preferredWidth + 44f) / 100f);
                s.rt.sizeDelta = new Vector2(width * 100, h * 100);
                s.valueRoom = width * 100 - 30 - 12;
                break;
        }
        if (s.Title) FitText(s.Title, style == Style.Header ? 32 : 30, 24, s.titleRoom);
        s.halfFull = width * 0.5f;

        // ---- the chip face (cards and headers): stripe + short title + the same attention dot
        if (style == Style.Card || style == Style.Header)
        {
            var c = s.chipRt = Group(s.rt, "chip", out s.chipCg);
            c.anchorMin = c.anchorMax = new Vector2(0.5f, 0.5f); c.sizeDelta = new Vector2(140, 48);
            var csh = Img(c, Kit.RoundedSprite, new Color(0, 0, 0, 0.3f)); Stretch(csh.rectTransform, -2); csh.rectTransform.anchoredPosition = new Vector2(3, -5);
            var cbg = Img(c, Kit.RoundedSprite, Kit.A(Ink, 0.86f)); Stretch(cbg.rectTransform, 0);
            var cst = Img(c, null, accent).rectTransform; cst.anchorMin = new Vector2(0, 0.2f); cst.anchorMax = new Vector2(0, 0.8f); cst.sizeDelta = new Vector2(5, 0); cst.anchoredPosition = new Vector2(9, 0);
            s.chipText = Txt(c, "", 28, accent, TextAnchor.MiddleLeft, new Vector2(14, 0));
            s.chipDot = Img(c, Kit.DiscSprite, accent); var cd = s.chipDot.rectTransform;
            cd.anchorMin = cd.anchorMax = new Vector2(1, 0.5f); cd.sizeDelta = new Vector2(10, 10); cd.anchoredPosition = new Vector2(-12, 0);
            s.chipDot.gameObject.SetActive(false);
            s.SetChip(ChipName(title));
        }
        return s;
    }

    // "04  PICK · FRONT" -> "04 PICK": what a card is called when it is folded (a station can give a shorter name in Bind)
    static string ChipName(string title)
    {
        int cut = title.IndexOf(" · ", StringComparison.Ordinal);
        return (cut > 0 ? title.Substring(0, cut) : title).Replace("  ", " ");
    }

    void SetChip(string name)
    {
        if (!chipText || string.IsNullOrEmpty(name)) return;
        chipText.text = name;
        float w = chipText.preferredWidth + 18f + 22f;   // stripe side, dot side
        chipRt.sizeDelta = new Vector2(w, 48);
        halfChip = w * 0.005f;
    }

    // A station claims its sign: the zone(s) the player stands in to use it (the full card is measured from there as well
    // as from the sign), the folded name, and the training steps during which the card must always be open.
    public Sign Bind(Transform zone, string chip = null, int trainingSteps = 0, Transform zone2 = null)
    {
        claimed = true;
        if (zone) { zoneA = zone.position; hasA = true; }
        if (zone2) { zoneB = zone2.position; hasB = true; }
        steps = trainingSteps;
        if (chip != null) SetChip(chip);
        return this;
    }
    public static int Step(TutStep a) => 1 << (int)a;
    public static int Step(TutStep a, TutStep b) => 1 << (int)a | 1 << (int)b;

    public void SetTitle(string title)
    {
        if (!Title || Title.text == title) return;
        Title.text = title;
        FitText(Title, style == Style.Header ? 32 : 30, 24, titleRoom);
    }

    static RectTransform Group(Transform p, string name, out CanvasGroup cg)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(p, false);
        cg = go.AddComponent<CanvasGroup>(); cg.interactable = false; cg.blocksRaycasts = false;
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform r, float inset) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset); }

    static Image Img(Transform p, Sprite sp, Color c)
    {
        var go = new GameObject("img", typeof(RectTransform)); go.transform.SetParent(p, false);
        var i = go.AddComponent<Image>(); i.sprite = sp; i.color = c; i.raycastTarget = false;
        if (sp == Kit.RoundedSprite) i.type = Image.Type.Sliced;
        return i;
    }

    static Text Txt(Transform p, string s, int size, Color c, TextAnchor a, Vector2 off)
    {
        var go = new GameObject("txt", typeof(RectTransform)); go.transform.SetParent(p, false);
        var t = go.AddComponent<Text>();
        var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(Mathf.Max(0, off.x) + 4, Mathf.Max(0, off.y) + 2); r.offsetMax = new Vector2(-Mathf.Max(0, off.x) - 4, Mathf.Min(0, off.y) - 2);
        t.font = Kit.Font; t.fontSize = size; t.color = c; t.alignment = a; t.text = s; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    // One-line text overflows instead of clipping. Drop the font (never under min) until the string fits. Runs when a
    // string changes, never per frame.
    static void FitText(Text t, int max, int min, float room)
    {
        if (t.fontSize != max) t.fontSize = max;
        if (room <= 0 || min >= max) return;
        float pw = t.preferredWidth;
        if (pw > room) t.fontSize = Mathf.Max(min, Mathf.FloorToInt(max * room / pw));
    }

    // True when the numbers a card is written from have changed since the last ask. Stations build their strings only
    // then, so a quiet floor allocates nothing.
    public bool Changed(long k) { if (k == key) return false; key = k; return true; }

    public void Set(string value, bool flashDot)
    {
        Set(value);
        Flash(flashDot);
    }

    public void Set(string value)
    {
        if (!Value || value == lastValue) return;
        if (lastValue != null && open > 0.5f) punch = 1f;   // folded cards don't twitch when a far counter ticks
        Value.text = value; lastValue = value;
        if (open != 0f) FitText(Value, valueMax, valueMin, valueRoom); else fitDirty = true;   // a folded card is fitted when it opens
    }

    // the pulsing "something for you here" dot, on the card and on its chip
    public void Flash(bool on)
    {
        if (dotOn == on) return;
        dotOn = on;
        if (Dot) Dot.gameObject.SetActive(on);
        if (chipDot) chipDot.gameObject.SetActive(on);
    }

    // 0..1 fill along the bottom; eases toward the target so counters feel alive
    public void Bar(float v)
    {
        if (!BarBg) return;
        barWant = Mathf.Clamp01(v);
        if (!barOn) { barOn = true; BarBg.gameObject.SetActive(true); }
    }

    public bool Visible { get => gameObject.activeSelf; set { if (gameObject.activeSelf != value) gameObject.SetActive(value); } }

    // ---- once a frame for all signs: the player, the camera edges, the training step, the objective arrow
    static int frame = -1, tutStep;
    static bool hasCam, hasPlayer, hasArrow;
    static Vector3 camPos, camRight, camFwd, playerPos, arrow;
    static float tanHalfW;

    static void Frame()
    {
        if (frame == Time.frameCount) return;
        frame = Time.frameCount;
        var g = Game.I;
        var cam = g ? g.Cam : null;
        hasCam = cam;
        if (hasCam)
        {
            var t = cam.transform; camPos = t.position; camRight = t.right; camFwd = t.forward;
            tanHalfW = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect;
        }
        hasPlayer = g && g.Player;
        if (hasPlayer) playerPos = g.Player.transform.position;
        tutStep = g && g.Save != null ? g.Save.tut : 99;
        hasArrow = g && g.ArrowTarget.HasValue;
        if (hasArrow) arrow = g.ArrowTarget.Value;
    }

    static float Flat2(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z; }

    // should the full face be up?
    bool Wanted()
    {
        float range = style == Style.Label ? (claimed ? LabelRange : StaticRange) : NearRange;
        if (near) range += Hysteresis;   // no flicker on the boundary
        near = false;
        if (hasPlayer)
        {
            float d = Flat2(playerPos, worldBase);
            if (hasA) d = Mathf.Min(d, Flat2(playerPos, zoneA));
            if (hasB) d = Mathf.Min(d, Flat2(playerPos, zoneB));
            near = d <= range * range;
        }
        // labels: live ones (bins) when close; plain name labels only for a first-timer on the guided first loop
        if (style == Style.Label) return near && (claimed || tutStep < (int)TutStep.Buy);
        if (near || Alert) return true;
        if (tutStep < 31 && (steps >> tutStep & 1) != 0) return true;   // the station this training step is about
        return hasArrow && hasA && Flat2(arrow, zoneA) < 0.05f;         // the station the objective arrow points at
    }

    // How far to slide along the camera's right so a card of this half-width is not cut by a screen edge. Signs face the
    // camera, so one depth holds for the whole card. A card that is at least a third on screen is brought fully in; past
    // that the slide runs back to nothing by the point the card would be wholly off screen, so a station out of view
    // keeps its sign out of view and nothing pops on the way.
    float EdgeSlide(Vector3 pos, float half)
    {
        if (!hasCam) return 0f;
        float rx = pos.x - camPos.x, ry = pos.y - camPos.y, rz = pos.z - camPos.z;
        float depth = rx * camFwd.x + ry * camFwd.y + rz * camFwd.z;
        if (depth < 1f) return 0f;
        float x = rx * camRight.x + ry * camRight.y + rz * camRight.z;
        float lim = Mathf.Max(0f, depth * tanHalfW - half - EdgeMargin);
        float d = Mathf.Abs(x) - lim;
        if (d <= 0f) return 0f;
        float s = Mathf.Min(d, Mathf.Max(0f, (half * 2f - d) * 2f));
        return x > 0f ? -s : s;
    }

    // one step of the fold: fade and scale the two faces, and switch off whichever is fully hidden
    void Face()
    {
        bool opening = shown <= 0f && open > 0f;
        shown = open;
        ease = open * open * (3f - 2f * open);
        bool fullOn = open > 0f;
        if (style == Style.Label) { if (canvas.enabled != fullOn) canvas.enabled = fullOn; }
        else if (fullRt.gameObject.activeSelf != fullOn) fullRt.gameObject.SetActive(fullOn);
        if (fullOn)
        {
            if (opening)
            {
                if (fitDirty) { fitDirty = false; FitText(Value, valueMax, valueMin, valueRoom); }
                barShown = -1f;   // the bar opens on the current number instead of sweeping up from a stale one
            }
            fullCg.alpha = ease;
            fullRt.localScale = Vector3.one * Mathf.Lerp(chipRt ? 0.5f : 0.7f, 1f, ease);
        }
        if (chipRt)
        {
            bool chipOn = open < 1f;
            if (chipRt.gameObject.activeSelf != chipOn) chipRt.gameObject.SetActive(chipOn);
            if (chipOn) { chipCg.alpha = 1f - ease; chipRt.localScale = Vector3.one * Mathf.Lerp(1f, 1.35f, ease); }
        }
    }

    void LateUpdate()
    {
        Frame();
        float dt = Time.deltaTime;
        if (!hasWorld) { hasWorld = true; worldBase = rt.parent ? rt.parent.TransformPoint(basePos) : basePos; }

        // which face
        float want = style == Style.Callout || Wanted() ? 1f : 0f;
        if (open < 0f) open = want;   // first frame: no animation
        else if (open != want) open = Mathf.MoveTowards(open, want, dt / FadeTime);
        if (open != shown) Face();
        if (open <= 0f && !chipRt) return;   // a hidden label

        // punch on a new value
        if (punch > 0f) punch = Mathf.MoveTowards(punch, 0f, dt * 4f);
        float sc = 0.01f * (1f + punch * 0.06f);
        if (sc != lastScale) { lastScale = sc; rt.localScale = Vector3.one * sc; }

        // place: bob (callouts) + slide in from a screen edge
        float bob = BobAmp > 0f ? Mathf.Sin(Time.time * 3f) * BobAmp : 0f;
        var pos = worldBase; pos.y += bob;
        float slide = EdgeSlide(pos, chipRt ? Mathf.Lerp(halfChip, halfFull, ease) : halfFull);
        if (bob != lastBob || slide != lastSlide)
        {
            lastBob = bob; lastSlide = slide;
            rt.position = pos + camRight * slide;
        }

        // live bits (renderer alpha: no mesh is rebuilt for a pulse)
        if (dotOn)
        {
            float a = 0.4f + 0.6f * Mathf.PingPong(Time.time * 2f, 1f);
            if (Dot && open > 0f) Dot.canvasRenderer.SetAlpha(a);
            if (chipDot && open < 1f) chipDot.canvasRenderer.SetAlpha(a);
        }
        if (barOn && open > 0f)
        {
            float b = barShown < 0f ? barWant : Mathf.Lerp(barShown, barWant, 1f - Mathf.Exp(-dt * 8f));
            if (Mathf.Abs(b - barWant) < 0.002f) b = barWant;
            if (b != barShown) { barShown = b; BarFill.rectTransform.anchorMax = new Vector2(b, 1); }
            bool hot = barShown > 0.98f;
            if (hot) BarFill.color = Color.Lerp(Accent, Color.white, Mathf.PingPong(Time.time * 2f, 1f) * 0.5f);
            else if (barHot) BarFill.color = Accent;
            barHot = hot;
        }
    }
}

// ======================================================================
// Space trucks: both docks fly the same arc. Straight up off the pad first, then up and away, and the same arc back
// down to land. u is how far out the truck is (0 docked, 1 away); each dock keeps its own clock and easing, so when a
// truck arrives, unloads or is gone is exactly as before. This only shapes where it is drawn on the way.
// ======================================================================
public static class TruckLift
{
    const float Rise = 6f, Tilt = 13f;

    public static void Place(Transform truck, Quaternion rest, Vector3 dock, Vector3 away, float u)
    {
        u = Mathf.Clamp01(u);
        var p = Vector3.LerpUnclamped(dock, away, u * u);   // pulls away late...
        p.y += Rise * (1f - (1f - u) * (1f - u));           // ...because it climbs first
        truck.position = p;
        // the leading end lifts as it climbs; on the way back it comes down tail first on its thrusters
        var dir = away - dock; dir.y = 0;
        float tilt = Tilt * Mathf.SmoothStep(0f, 1f, u * 4f);
        truck.rotation = Quaternion.AngleAxis(-tilt, Vector3.Cross(Vector3.up, dir.normalized)) * rest;
    }

    // one burst at a thruster on the dock-facing end (side -1 / +1)
    public static void Thrust(Transform truck, Vector3 dock, Vector3 away, int side)
    {
        var dir = away - dock; dir.y = 0; dir.Normalize();
        Fx.Puff(truck.position + Vector3.up * 0.35f - dir * 1.5f + Vector3.Cross(Vector3.up, dir) * (0.45f * side));
    }

    // bursts on a beat while the thrusters burn, alternating sides; returns the new countdown
    public static float Burn(Transform truck, Vector3 dock, Vector3 away, float t, float dt, float every, ref int side)
    {
        if ((t -= dt) > 0f) return t;
        side = side > 0 ? -1 : 1;
        Thrust(truck, dock, away, side);
        return every;
    }

    // both thrusters at once: the kick of a lift-off
    public static void Ignite(Transform truck, Vector3 dock, Vector3 away) { Thrust(truck, dock, away, -1); Thrust(truck, dock, away, 1); }

    // settling back on the pad
    public static void Land(Transform truck, Quaternion rest, Vector3 dock, Vector3 away)
    {
        truck.rotation = rest;
        var dir = away - dock; dir.y = 0;
        Fx.Dust(dock - dir.normalized * 1.2f, 1.4f);
    }
}

// ======================================================================
// 01 Inbound dock: space trucks drop loose cartons, the dock crew builds pallets of 8.
// ======================================================================
public class InboundDock : MonoBehaviour
{
    public ItemStack Loose, Ready;
    public Transform BuildSpot, Truck, Crew;
    public Zone Zone;
    public Sign Header, BuildSign, ReadySign;
    public Vector3 TruckDock, TruckAway;
    public int LooseCap = 12;
    Transform building; Payload buildLoad; int buildTaken, buildLanded;
    float buildT, truckT = 1.5f, unloadT;
    int truckState, toUnload;     // 0 away, 1 arriving, 2 unloading, 3 leaving
    float truckK, puffT;
    int puffSide;
    Quaternion truckRest;

    void Start()
    {
        // one station, three signs: all open for the "take a pallet" training step
        int step = Sign.Step(TutStep.TakePallet);
        Header.Bind(Zone.transform, "DOCK 01", step);
        BuildSign.Bind(Zone.transform, "ELI", step);
        ReadySign.Bind(Zone.transform, "01 PALLETS", step);
        if (Truck) truckRest = Truck.rotation;
    }

    public float BuildInterval => 0.75f / Game.I.CrewSpeed;
    public int ReadyBoxes { get { int n = 0; for (int i = 0; i < Ready.Count; i++) n += Ready.At(i).GetComponent<Payload>().Count; return n; } }

    void Update()
    {
        float dt = Time.deltaTime;
        TruckCycle(dt);

        // the crew palletises loose cartons
        if (!building && Ready.Count < Ready.Capacity && !Loose.Empty)
        {
            building = ItemPool.Get(Item.Pallet);
            building.position = BuildSpot.position; building.rotation = BuildSpot.rotation;
            buildLoad = building.GetComponent<Payload>(); buildLoad.Set(0);
            buildTaken = buildLanded = 0;
        }
        if (building && !Loose.Empty && buildTaken < 8 && (buildT += dt) >= BuildInterval)
        {
            buildT = 0;
            var t = Loose.Pop(out _);
            var load = buildLoad;
            int n = buildTaken++;
            // the carton flies onto the pallet; its slot fills in when it lands
            Fly.To(t, building, new Vector3((n % 4 % 2 - 0.5f) * 0.48f, 0.14f + (n / 4) * 0.4f, (n % 4 / 2 - 0.5f) * 0.48f), 0.22f, () =>
            {
                ItemPool.Release(Item.Carton, t);
                if (load == buildLoad) { buildLanded++; load.Set(buildLanded); }
            });
        }
        if (building && buildLanded >= 8 && (buildT += dt) > 0.35f)
        {
            buildT = 0;
            buildLoad.Set(8);
            Ready.Push(Item.Pallet, building);
            building = null; buildLoad = null;
            Sfx.I.Drop(false);
        }

        // player picks up a pallet
        var p = Game.I.Player;
        if (Zone.PlayerIn)
        {
            if (TakePallet(p.Stack, p)) Game.I.Tutorial(TutStep.TakePallet);
            else if (p.Stack.Empty && !Ready.Empty && Game.I.Bulk.Slots.Full) Game.I.Blocked(Zone, "Storage is full! Take boxes off a stack first");
        }

        // signs: strings are rebuilt only when their number changes, and kept short enough for a 3.2-unit card
        if (Header.Changed(Loose.Count)) Header.Set(Loose.Count + (Loose.Count == 1 ? " CARTON" : " CARTONS"));
        int built = building ? buildLanded : Ready.Count >= Ready.Capacity ? -1 : -2;
        if (BuildSign.Changed(built)) BuildSign.Set(built >= 0 ? "BUILDING " + built + " / 8" : built == -1 ? "PALLETS FULL" : "WAITING");
        BuildSign.Bar(building ? buildLanded / 8f : 0f);
        if (ReadySign.Changed(Ready.Count)) ReadySign.Set(Ready.Count + (Ready.Count == 1 ? " PALLET" : " PALLETS"));
        ReadySign.Flash(Ready.Count > 0);
        ReadySign.Alert = Ready.Count >= Ready.Capacity;   // the dock is jammed until someone takes one
        ReadySign.Bar(Ready.Count / (float)Ready.Capacity);
    }

    public bool TakePallet(ItemStack into, Player who = null)
    {
        if (Ready.Empty || !into.CanAccept(Item.Pallet)) return false;
        if (who && (Game.I.Bulk.Slots.Full || !who.Tick())) return false;   // nowhere to put it: leave the player's hands free
        Ready.TransferTo(into);
        Sfx.I.Pop(who);
        return true;
    }

    void TruckCycle(float dt)
    {
        if (!Truck) return;
        switch (truckState)
        {
            case 0:
                if ((truckT -= dt) <= 0 && Loose.Count <= LooseCap - 6)
                {
                    truckState = 1; truckK = 0; puffT = 0;
                    TruckLift.Place(Truck, truckRest, TruckDock, TruckAway, 1f);
                    Truck.gameObject.SetActive(true); Sfx.I.Whoosh();
                }
                break;
            case 1:
                // drops in from high and far, then settles straight down on its thrusters
                truckK += dt / 1.6f;
                TruckLift.Place(Truck, truckRest, TruckDock, TruckAway, Mathf.Pow(1f - Mathf.Clamp01(truckK), 3));
                if (truckK > 0.3f && truckK < 0.95f) puffT = TruckLift.Burn(Truck, TruckDock, TruckAway, puffT, dt, 0.24f, ref puffSide);
                if (truckK >= 1f)
                {
                    truckState = 2; toUnload = UnityEngine.Random.Range(6, 9) + Game.I.TruckBonus; unloadT = 0.2f;
                    TruckLift.Land(Truck, truckRest, TruckDock, TruckAway);
                }
                break;
            case 2:
                Truck.position = TruckDock + Vector3.up * Mathf.Abs(Mathf.Sin(Time.time * 12f)) * 0.03f;
                if ((unloadT -= dt) <= 0)
                {
                    unloadT = 0.16f;
                    if (toUnload > 0 && Loose.Count < LooseCap) { Loose.Add(Item.Carton, Truck.position + Vector3.up * 1.4f); toUnload--; Sfx.I.Pop(false); }
                    else { truckState = 3; truckK = 0; puffT = 0.18f; Sfx.I.Whoosh(); TruckLift.Ignite(Truck, TruckDock, TruckAway); }
                }
                break;
            case 3:
                // lifts off the pad, then up and away
                truckK += dt / 1.4f;
                TruckLift.Place(Truck, truckRest, TruckDock, TruckAway, Mathf.Pow(Mathf.Clamp01(truckK), 2));
                if (truckK < 0.6f) puffT = TruckLift.Burn(Truck, TruckDock, TruckAway, puffT, dt, 0.18f, ref puffSide);
                if (truckK >= 1f) { truckState = 0; truckT = Game.I.TruckInterval; Truck.rotation = truckRest; Truck.gameObject.SetActive(false); }
                break;
        }
    }
}

// ======================================================================
// 02 Bulk storage: pallets wait here; break them down into cartons for the rack.
// A rule for every station from here on: the player can always put down what they are holding, even on a full station, and
// can't pick up more for a station that is full. Hands stuck with a load nothing accepts would end the game: emptying the
// full station takes free hands. Crew wait for room as before (they never block the player).
// ======================================================================
public class BulkStorage : MonoBehaviour
{
    public ItemStack Slots;
    public Zone Zone;
    public Sign Card;
    Transform landing; float landT;   // the pallet in the air and how long until it touches down (dust puff)

    void Start() { Card.Bind(Zone.transform, "02 BULK", Sign.Step(TutStep.StorePallet, TutStep.GrabCartons)); }

    public int Boxes { get { int n = 0; for (int i = 0; i < Slots.Count; i++) n += Slots.At(i).GetComponent<Payload>().Count; return n; } }

    void Update()
    {
        var p = Game.I.Player;
        if (Zone.PlayerIn)
        {
            if (!p.Stack.Empty && p.Stack.TopType == Item.Pallet) { if (Store(p.Stack, p)) { Meta.OnPallet(); Game.I.Tutorial(TutStep.StorePallet); } }
            else
            {
                TakeCarton(p.Stack, p);
                // training: this step is done on a full load (or when storage has no more to give), not at the first carton
                bool shelfFull = Game.I.Rack.Stock + p.Stack.CountOf(Item.Carton) >= Game.I.Rack.Cap;
                if (shelfFull || (p.Stack.Has(Item.Carton) && (p.Stack.Full || Slots.Empty))) Game.I.Tutorial(TutStep.GrabCartons);
                if (shelfFull && p.Stack.Empty && !Slots.Empty) Game.I.Blocked(Zone, "The shelf is full! Pick some orders first");
            }
        }
        if (landing && (landT -= Time.deltaTime) <= 0) { Fx.Puff(landing.position); landing = null; }
        int boxes = Boxes;
        if (Card.Changed(Slots.Count * 1000L + boxes)) Card.Set(boxes + (boxes == 1 ? " BOX · " : " BOXES · ") + Slots.Count + "/" + Slots.Capacity);   // boxes, then pallet bays used
        Card.Flash(Slots.Count > 0);
        Card.Bar(boxes / (float)(Slots.Capacity * 8));
    }

    public bool Store(ItemStack from, Player who = null)
    {
        if (from.Empty || from.TopType != Item.Pallet || (Slots.Full && !who) || (who && !who.Tick())) return false;
        landing = from.Top; landT = Slots.FlyTime;
        from.TransferTo(Slots, null, who);   // a seventh pallet sits on top of the first bay
        Sfx.I.Drop(who);
        return true;
    }

    public bool TakeCarton(ItemStack into, Player who = null)
    {
        if (Slots.Empty || !into.CanAccept(Item.Carton)) return false;
        if (who && (Game.I.Rack.Stock + into.CountOf(Item.Carton) >= Game.I.Rack.Cap || !who.Tick())) return false;
        var top = Slots.Top; var load = top.GetComponent<Payload>();
        into.Add(Item.Carton, top.position + Vector3.up * (0.2f + load.Count * 0.08f));
        load.Set(load.Count - 1);
        if (load.Count <= 0)
        {
            var t = Slots.Pop(out _);
            load.Set(8);
            ItemPool.Release(Item.Pallet, t);
        }
        Sfx.I.Pop(who);
        return true;
    }
}

// ======================================================================
// 03 / 04 Pick rack: restock from the back, pick orders from the front.
// ======================================================================
public class PickRack : MonoBehaviour
{
    public Zone Back, Front;
    public Sign BackCard, FrontCard;
    public readonly List<GameObject> SlotBoxes = new List<GameObject>();
    public int Stock, Cap = 32;
    float pickT, crewT;   // the player's pick beat and the hired picker's

    void Start()
    {
        BackCard.Bind(Back.transform, "03 RESTOCK", Sign.Step(TutStep.Restock));
        FrontCard.Bind(Front.transform, "04 PICK", Sign.Step(TutStep.Pick));
    }

    void Update()
    {
        var p = Game.I.Player;
        // training: these steps are done on a whole load, not at the first item, so the arrow doesn't move on while hands are half full
        if (Back.PlayerIn)
        {
            // every carton shelved (or the rack can't take more)
            if ((Restock(p.Stack, p) && !p.Stack.Has(Item.Carton)) || Stock >= Cap) Game.I.Tutorial(TutStep.Restock);
        }
        if (Front.PlayerIn)
        {
            Pick(p.Stack, p, Time.deltaTime);
            if (p.Stack.Empty && Game.I.Pack.Overfilled) Game.I.Blocked(Front, "The belt is full! Clear the cart first");
            // hands full (or nothing left to pick)
            if (p.Stack.Has(Item.Tote) && (p.Stack.Full || Stock <= 0 || Game.I.Orders <= 0)) Game.I.Tutorial(TutStep.Pick);
        }
        for (int i = 0; i < SlotBoxes.Count; i++) { bool on = i < Stock; if (SlotBoxes[i].activeSelf != on) SlotBoxes[i].SetActive(on); }
        int orders = Game.I.Orders;
        if (BackCard.Changed(Stock * 1000L + Cap)) BackCard.Set(Stock + " / " + Cap + " IN RACK");
        BackCard.Flash(Stock < Cap / 3);
        BackCard.Alert = Stock <= 0 && orders > 0;   // orders are waiting on an empty rack
        BackCard.Bar(Stock / (float)Cap);
        // the front card is about orders; the stock count lives on the back card and on the shelves themselves
        if (FrontCard.Changed(Stock <= 0 ? -1 : orders)) FrontCard.Set(Stock <= 0 ? "RACK EMPTY" : orders <= 0 ? "NO ORDERS" : orders + (orders == 1 ? " ORDER" : " ORDERS"));
        FrontCard.Flash(orders > 0 && Stock > 0);
        FrontCard.Bar(orders / 40f);
        Front.Progress = Front.PlayerIn && pickT > 0 ? pickT / Game.I.PickTime : -1f;
    }

    public bool Restock(ItemStack from, Player who = null)
    {
        if (from.Empty || from.TopType != Item.Carton || (Stock >= Cap && !who) || (who && !who.Tick())) return false;
        var t = from.Pop(out _);
        int slot = Stock;
        Stock++;
        var target = SlotBoxes[Mathf.Min(slot, SlotBoxes.Count - 1)].transform;
        SlotBoxes[Mathf.Min(slot, SlotBoxes.Count - 1)].SetActive(false);
        Fly.To(t, target, Vector3.zero, 0.22f, () => ItemPool.Release(Item.Carton, t));
        Sfx.I.Drop(who);
        return true;
    }

    // Picking takes a beat per order: scan the slot, drop the unit in a tote.
    // The player (who set) and the hired picker each keep their own beat: on one shared timer, a player
    // standing here with full hands zeroed it every frame and the picker never finished a pick.
    public bool Pick(ItemStack into, Player who, float dt, float rate = 1f)
    {
        float t = who ? pickT : crewT;
        if (Stock <= 0 || Game.I.Orders <= 0 || !into.CanAccept(Item.Tote) || (who && Game.I.Pack.Overfilled)) t = 0;
        else t += dt * rate;
        bool done = t >= Game.I.PickTime;
        if (done) t = 0;
        if (who) pickT = t; else crewT = t;
        if (!done) return false;
        Stock--; Game.I.Orders--;
        var from = SlotBoxes[Mathf.Clamp(Stock, 0, SlotBoxes.Count - 1)].transform.position;
        into.Add(Item.Tote, from);
        Sfx.I.Scan(who);   // only the player's own picking climbs in pitch
        return true;
    }
}

// ======================================================================
// 05 Pack line: totes ride the infeed belt to the packing table; parcels ride out into a cart.
// ======================================================================
public class PackLine : MonoBehaviour
{
    class OnBelt { public Transform t; public Item type; public float u; }
    readonly List<OnBelt> infeed = new List<OnBelt>(), outfeed = new List<OnBelt>();
    public Vector3 InA, InB, OutA, OutB;   // belt ends (world)
    public ItemStack Cart;
    public Zone DropZone, PackZone, CartZone;
    public Sign DropCard, PackCard, CartCard, NeedsPacker, CartLabel;
    public Transform Screen;
    public bool PackerBot;
    public int InfeedCap = 8;
    float packT;
    bool teamFelt;   // the team-up bump has played for this visit to the table
    const float Spacing = 0.62f;
    const float TeamBoost = 1.6f;   // the boss packing beside the hired packer
    const string TeamLabel = "TEAM PACK ×1.6";

    void Start()
    {
        DropCard.Bind(DropZone.transform, "05A DROP", Sign.Step(TutStep.DropTotes));
        PackCard.Bind(PackZone.transform, "05B PACK", Sign.Step(TutStep.Pack));
        CartCard.Bind(CartZone.transform, "05C CART", Sign.Step(TutStep.TakeParcels));
        CartLabel.Visible = false;   // "CART 0/12" said what the 05C card says a few steps away
    }

    public int OnInfeed => infeed.Count;
    public int OnOutfeed => outfeed.Count;
    // The belt is full and packing can't clear it, because the cart is full too. Only then may the player drop totes past the
    // belt's limit: with room in the cart, standing at the table empties the belt, hands full or not.
    public bool Jammed => infeed.Count >= InfeedCap && Cart.Count + outfeed.Count >= Cart.Capacity;
    public bool Overfilled => infeed.Count > InfeedCap;
    public bool Packing { get; private set; }

    void Update()
    {
        float dt = Time.deltaTime;
        var p = Game.I.Player;
        // training: these steps are done on a whole load, not at the first item
        if (DropZone.PlayerIn)
        {
            // every tote on the belt (or the belt is full)
            if ((Drop(p.Stack, p) && !p.Stack.Has(Item.Tote)) || infeed.Count >= InfeedCap) Game.I.Tutorial(TutStep.DropTotes);
        }
        if (CartZone.PlayerIn)
        {
            TakeParcels(p.Stack, p);
            if (p.Stack.Empty && Cart.Count > 0 && Game.I.Sort.Chute.Full) Game.I.Blocked(CartZone, "The sorter is full! Ship a bin first");
            // hands full, or the cart is empty with nothing more on its way
            if (p.Stack.Has(Item.Parcel) && (p.Stack.Full || (Cart.Empty && outfeed.Count == 0 && infeed.Count == 0))) Game.I.Tutorial(TutStep.TakeParcels);
        }

        MoveBelt(infeed, InA, InB, dt);
        MoveBelt(outfeed, OutA, OutB, dt);
        // parcels reaching the end of the outfeed drop into the cart
        if (outfeed.Count > 0 && outfeed[0].u >= 0.999f && !Cart.Full) { var b = outfeed[0]; outfeed.RemoveAt(0); Cart.Push(Item.Parcel, b.t); Sfx.I.Drop(false); }

        // packing needs someone at the table; the boss pitching in beside the hired packer makes it a team job
        bool boss = PackZone.PlayerIn, packer = boss || PackerBot, team = boss && PackerBot;
        bool room = Cart.Count + outfeed.Count < Cart.Capacity;
        bool ready = infeed.Count > 0 && infeed[0].u >= 0.999f && room;
        Packing = packer && ready;
        if (!boss) teamFelt = false;
        else if (team && Packing && !teamFelt) { teamFelt = true; Haptic.Medium(); }   // one bump per visit, as the boost kicks in
        if (Packing)
        {
            packT += dt * Game.I.PackSpeed * (team ? TeamBoost : 1f);
            if (Screen) Screen.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 20f) * 0.02f);
            if (packT >= 1f)
            {
                packT = 0;
                var b = infeed[0]; infeed.RemoveAt(0);
                ItemPool.Release(Item.Tote, b.t);
                var parcel = ItemPool.Get(Item.Parcel);
                parcel.position = OutA;
                outfeed.Add(new OnBelt { t = parcel, type = Item.Parcel, u = 0 });
                Sfx.I.Tape();
                Fx.Puff(OutA);
                if (boss) Haptic.Medium();
                Game.I.Save.packed++; Game.I.Progress(MissionType.Pack); Meta.OnPack();
            }
        }
        else packT = Mathf.Max(0, packT - dt * 0.5f);
        // training: this step is done when the belt is clear (or the cart can take no more), not at the first parcel
        if (boss && (infeed.Count == 0 || !room)) Game.I.Tutorial(TutStep.Pack);

        if (DropCard.Changed(infeed.Count)) DropCard.Set(infeed.Count + " ON INFEED");
        DropCard.Bar(infeed.Count / (float)InfeedCap);
        PackCard.Bar(Packing ? packT : 0f);
        CartCard.Bar(Cart.Count / (float)Cart.Capacity);
        // the team-up shows for the whole run of totes, not only while one is on the table (that would flicker between totes)
        PackCard.Set(team && room && infeed.Count > 0 ? TeamLabel : Packing ? "PACKING..." : PackerBot ? "PACKER ON DUTY" : "STAND TO PACK", Packing);
        if (CartCard.Changed(Cart.Count * 1000L + Cart.Capacity)) CartCard.Set(Cart.Count + " / " + Cart.Capacity + " BOXES");
        CartCard.Flash(Cart.Full);
        CartCard.Alert = Cart.Full;   // the line stops until the cart is taken
        NeedsPacker.Visible = infeed.Count > 0 && !packer;
        PackZone.Progress = Packing ? packT : -1f;
    }

    void MoveBelt(List<OnBelt> belt, Vector3 a, Vector3 b, float dt)
    {
        float len = Vector3.Distance(a, b);
        for (int i = 0; i < belt.Count; i++)
        {
            var e = belt[i];
            float max = 1f - i * Spacing / len;
            e.u = Mathf.Min(max, e.u + dt * 1.3f / len);
            var pos = Vector3.Lerp(a, b, Mathf.Max(0, e.u));
            if (max < 0f) pos.y -= max * len / Spacing * Items.Height(e.type);   // past the end of the belt (Jammed): pile up there
            e.t.position = Vector3.Lerp(e.t.position, pos, 1f - Mathf.Exp(-dt * 18f));
            e.t.rotation = Quaternion.identity;
        }
    }

    public bool Drop(ItemStack from, Player who = null)
    {
        if (from.Empty || from.TopType != Item.Tote || (infeed.Count >= InfeedCap && !(who && Jammed)) || (who && !who.Tick())) return false;
        var t = from.Pop(out _);
        t.position = Vector3.Lerp(t.position, InA, 0.5f) + Vector3.up * 0.4f;
        infeed.Add(new OnBelt { t = t, type = Item.Tote, u = -0.15f });
        Sfx.I.Drop(who);
        return true;
    }

    public bool TakeParcels(ItemStack into, Player who = null)
    {
        if (Cart.Empty || !into.CanAccept(Item.Parcel)) return false;
        var chute = Game.I.Sort.Chute;
        if (who && (chute.Count + into.CountOf(Item.Parcel) >= chute.Capacity || !who.Tick())) return false;
        Cart.TransferTo(into);
        Sfx.I.Pop(who);
        return true;
    }

    public void Clear()
    {
        foreach (var b in infeed) ItemPool.Release(b.type, b.t);
        foreach (var b in outfeed) ItemPool.Release(b.type, b.t);
        infeed.Clear(); outfeed.Clear();
    }

    public string SaveString()
    {
        int totes = infeed.Count, parcels = outfeed.Count;
        return totes + "," + parcels;
    }
    public void Restore(int totes, int parcels)
    {
        for (int i = 0; i < totes && i < InfeedCap + 40; i++) { var t = ItemPool.Get(Item.Tote); t.position = InB; infeed.Add(new OnBelt { t = t, type = Item.Tote, u = 1 }); }
        for (int i = 0; i < parcels; i++) { var t = ItemPool.Get(Item.Parcel); t.position = OutB; outfeed.Add(new OnBelt { t = t, type = Item.Parcel, u = 1 }); }
    }
}

// ======================================================================
// 06 Sort: drop parcels in the chute, the robot arm sorts them into bins A-D; forklift full bins out.
// ======================================================================
public class Sorter : MonoBehaviour
{
    public ItemStack Chute;
    public Transform[] BinSlots = new Transform[4];
    public readonly Transform[] Bins = new Transform[4];
    public Sign[] BinLabels = new Sign[4];
    public Zone DropZone, LiftZone;
    public Sign DropCard, LiftCard, BringCart;
    public Transform Arm;
    float sortT, armSwing, liftHold; int armBin;   // liftHold: the arm pauses while a carrier waits to lift a bin
    readonly int[] inFlight = new int[4];
    static readonly string[] Names = { "A", "B", "C", "D" };

    public int InBins { get { int n = 0; foreach (var b in Bins) if (b) n += b.GetComponent<Payload>().Count; return n; } }

    void Start()
    {
        for (int i = 0; i < 4; i++) if (!Bins[i]) NewBin(i, 0);
        DropCard.Bind(DropZone.transform, "06A SORT", Sign.Step(TutStep.Sort));
        LiftCard.Bind(LiftZone.transform, "06B BINS", Sign.Step(TutStep.TakeBin));
        // bin counts are live, so they stay, but only while the player is by the bins (measured to both ends of the row)
        for (int i = 0; i < 4; i++) BinLabels[i].Bind(BinSlots[0], null, 0, BinSlots[3]);
    }

    public void NewBin(int i, int count)
    {
        var g = ItemPool.Get(Item.Gaylord);
        g.SetParent(BinSlots[i], false);
        g.localPosition = Vector3.zero; g.localRotation = Quaternion.identity; g.localScale = Vector3.one;
        g.GetComponent<Payload>().Set(count);
        Bins[i] = g;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        var p = Game.I.Player;
        if (DropZone.PlayerIn)
        {
            // training: this step is done when every parcel is in the chute (or the chute is full), not at the first one
            if ((Drop(p.Stack, p) && !p.Stack.Has(Item.Parcel)) || Chute.Full) Game.I.Tutorial(TutStep.Sort);
        }
        if (LiftZone.PlayerIn && TakeBin(p.Stack, p)) Game.I.Tutorial(TutStep.TakeBin);

        // the robot arm tops up the fullest bin that still has room (ties go to the lowest letter), so one bin is worth
        // shipping before the next is started. Dealt round robin, a first load of 4 landed one per bin and shipped as 1 box.
        if (liftHold > 0) liftHold -= dt;
        else if (!Chute.Empty && (sortT += dt) >= Game.I.SortTime)
        {
            int i = -1, most = -1;
            for (int k = 0; k < 4; k++)
            {
                if (!Bins[k]) continue;
                var pl = Bins[k].GetComponent<Payload>();
                int n = pl.Count + inFlight[k];
                if (n < pl.Max && n > most) { most = n; i = k; }
            }
            if (i >= 0)
            {
                sortT = 0; armBin = i;
                var load = Bins[i].GetComponent<Payload>();
                var t = Chute.Pop(out _);
                inFlight[i]++;
                int bin = i;
                Fly.To(t, Bins[i], new Vector3(0, 0.6f, 0), 0.3f, () =>
                {
                    ItemPool.Release(Item.Parcel, t);
                    inFlight[bin] = Mathf.Max(0, inFlight[bin] - 1);
                    if (load) load.Set(load.Count + 1);   // the floor may have been rebuilt for a new depot while the box was in the air
                });
                armSwing = 1f;
                Sfx.I.Scan(false);   // the arm beeps all day: a climbing run would sit at the top note
            }
        }
        if (Arm)
        {
            armSwing = Mathf.MoveTowards(armSwing, 0, dt * 3f);
            Arm.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * 6f) * 40f * armSwing + armBin * 30f - 45f, 0);
        }

        if (DropCard.Changed(Chute.Count)) DropCard.Set(Chute.Count + " TO SORT");
        DropCard.Bar(Chute.Count / (float)Chute.Capacity);
        int total = 0, fullest = 0;
        for (int i = 0; i < 4; i++)
        {
            int c = Bins[i] ? Bins[i].GetComponent<Payload>().Count : 0;
            total += c; if (c > fullest) fullest = c;
            if (BinLabels[i].Changed(c)) BinLabels[i].Set(Names[i] + "  " + c + "/16");
            BinLabels[i].Bar(c / 16f);
        }
        if (LiftCard.Changed(total)) LiftCard.Set(total + " IN BINS");
        LiftCard.Flash(fullest >= 8);
        LiftCard.Alert = fullest >= 16;   // a bin is full and waiting for the forklift
        LiftCard.Bar(fullest / 16f);
        // nudge: parcels are piling up in the cart while the sorter sits idle
        BringCart.Visible = Game.I.Save.tut > (int)TutStep.TakeParcels && Chute.Empty && Game.I.Pack.Cart.Count >= 6 && (p.Stack.Empty || p.Stack.TopType != Item.Parcel);
    }

    int FullestCount() { int m = 0; foreach (var b in Bins) if (b) m = Mathf.Max(m, b.GetComponent<Payload>().Count); return m; }

    public bool Drop(ItemStack from, Player who = null)
    {
        if (from.Empty || from.TopType != Item.Parcel || (Chute.Full && !who) || (who && !who.Tick())) return false;
        from.TransferTo(Chute, null, who);
        Sfx.I.Drop(who);
        return true;
    }

    public bool TakeBin(ItemStack into, Player who = null)
    {
        if (!into.CanAccept(Item.Gaylord)) return false;
        int best = -1, bc = 0;
        for (int i = 0; i < 4; i++) { int c = Bins[i] ? Bins[i].GetComponent<Payload>().Count : 0; if (c > bc) { bc = c; best = i; } }
        if (best < 0) return false;
        // a bin never leaves with a parcel still in the air. The arm now keeps feeding the fullest bin, the one we want,
        // so it would nearly always have one: pause the arm (longer than the forklift's retry beat) and lift once it lands
        if (inFlight[best] > 0) { liftHold = 0.5f; return false; }
        if (who && !who.Tick()) return false;
        var g = Bins[best];
        g.SetParent(null, true);
        into.Push(Item.Gaylord, g);
        NewBin(best, 0);
        liftHold = 0;
        Fx.Puff(BinSlots[best].position);   // the fresh bin drops into the slot
        Sfx.I.Lift();
        return true;
    }
}

// ======================================================================
// 07 Outbound dock: load bins on the space truck and get paid per box.
// ======================================================================
public class OutboundDock : MonoBehaviour
{
    public Zone Zone;
    public CashPile Cash;
    public Sign Header, Card;
    public Transform Truck, Bay;
    public Vector3 TruckDock, TruckAway;
    int loaded; float leaveT; int state;   // 0 docked, 1 leaving, 2 returning
    float puffT; int puffSide, shownShipped = -1, manifestN = -1;
    double shownPrice = -1;
    Quaternion truckRest;

    // What is in the bin and where it is going: flavour for the pay line. One table of goods and one of destinations
    // per depot (Game.I.DepotIndex: 0 Luna, 1 Mars, 2 Europa). Goods stay under 18 characters so the line fits.
    static readonly string[][] Goods =
    {
        new[] { "HELMETS", "MOON-ROCK MAGNETS", "ZERO-G SOCKS", "CRATER CHEESE", "MOON PIES", "BOUNCY BOOTS", "STAR MAPS", "LUNAR LEMONADE", "ROVER PLUSHIES", "TELESCOPES" },
        new[] { "DUST FILTERS", "GREENHOUSE SEEDS", "ROVER TYRES", "DUST GLOBES", "CANYON KITES", "SUNSCREEN SPF 900", "POTATO PLANTERS", "WIPER BLADES", "SAND BUCKETS", "RED WELLIES" },
        new[] { "ICE CORES", "SUBMARINE PARTS", "THERMAL MUGS", "WOOLLY HATS", "ICE SKATES", "HOT COCOA", "SQUID SWEATERS", "SNORKELS", "HAND WARMERS", "PENGUIN PYJAMAS" },
    };
    static readonly string[][] Destinations =
    {
        new[] { "TITAN", "EARTH", "FAR SIDE", "LOW ORBIT", "CRATER COVE", "MOONBASE 9", "GRANDMA'S", "TRANQUILITY" },
        new[] { "PHOBOS", "DEIMOS", "OLYMPUS MONS", "CANYON CITY", "DUSTY SPRINGS", "RED ROCK DINER", "POLAR CAMP", "ROVER REST STOP" },
        new[] { "GANYMEDE", "CALLISTO", "IO", "JUPITER STATION", "THE ICE RINK", "DEEP SEA BASE", "GEYSER GARDENS", "AURORA BAY" },
    };
    const int ManifestSize = 32;   // the pay stays at the float's full size; the manifest rides behind it, smaller

    // "+$128 · 16 × ZERO-G SOCKS › TITAN". Money first and biggest. LilitaOne has "×", "·" and "›" but no arrow glyph.
    // Goods and destinations step through their tables on strides that share no factor with the table sizes, so every
    // one comes up before any repeats; the destinations slip one place every 40 bins so all 80 pairings turn up in time.
    // It draws nothing from the game's random numbers.
    string Manifest(double pay, int boxes)
    {
        int d = Game.I.DepotIndex % Goods.Length; if (d < 0) d += Goods.Length;
        if (manifestN < 0) manifestN = Game.I.Save.shipped & 0xffff;   // a different start each session
        int n = manifestN++;
        string[] goods = Goods[d], dests = Destinations[d];
        return "+" + Kit.Money(pay) + " <size=" + ManifestSize + ">· " + boxes + " × " + goods[n * 7 % goods.Length] + " › " + dests[(n * 3 + n / 40) % dests.Length] + "</size>";
    }

    void Start()
    {
        int step = Sign.Step(TutStep.Ship);
        Header.Bind(Zone.transform, "DOCK 07", step);
        Header.Set("BIN OUT = GET PAID");
        Card.Bind(Zone.transform, "07 SHIP", step);
        if (Truck) truckRest = Truck.rotation;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        var p = Game.I.Player;
        if (Zone.PlayerIn && Ship(p.Stack, p)) Game.I.Tutorial(TutStep.Ship);
        // the running total moved up into the title so the price stands alone in a 3.2-unit card
        if (shownShipped != Game.I.Save.shipped) { shownShipped = Game.I.Save.shipped; Card.SetTitle("07  SHIPPED · " + shownShipped); }
        double price = Game.I.BoxPrice;
        if (price != shownPrice) { shownPrice = price; Card.Set(Kit.Money(price) + " / BOX"); }

        if (Truck)
        {
            switch (state)
            {
                case 0:
                    Truck.position = Vector3.Lerp(Truck.position, TruckDock, 1f - Mathf.Exp(-dt * 6f));
                    if (loaded >= 4) { state = 1; leaveT = 0; puffT = 0.18f; Sfx.I.Horn(); Sfx.I.Whoosh(); TruckLift.Ignite(Truck, TruckDock, TruckAway); }
                    break;
                case 1:
                    // full truck: lifts off the pad, then up and away (same 1.3 s as the old flat slide)
                    leaveT += dt / 1.3f;
                    TruckLift.Place(Truck, truckRest, TruckDock, TruckAway, leaveT * leaveT);
                    if (leaveT < 0.6f) puffT = TruckLift.Burn(Truck, TruckDock, TruckAway, puffT, dt, 0.18f, ref puffSide);
                    if (leaveT >= 1f) { state = 2; leaveT = 0; puffT = 0; loaded = 0; }
                    break;
                case 2:
                    // the empty one drops back in and settles on its thrusters
                    leaveT += dt / 1.5f;
                    TruckLift.Place(Truck, truckRest, TruckDock, TruckAway, Mathf.Pow(1f - Mathf.Clamp01(leaveT), 3));
                    if (leaveT > 0.3f && leaveT < 0.95f) puffT = TruckLift.Burn(Truck, TruckDock, TruckAway, puffT, dt, 0.24f, ref puffSide);
                    if (leaveT >= 1f) { state = 0; TruckLift.Land(Truck, truckRest, TruckDock, TruckAway); }
                    break;
            }
        }
    }

    public bool Ship(ItemStack from, Player who = null)
    {
        if (from.Empty || from.TopType != Item.Gaylord || (who && !who.Tick())) return false;
        var t = from.Pop(out _);
        var load = t.GetComponent<Payload>();
        int boxes = load.Count;
        double pay = boxes * Game.I.BoxPrice;
        var bay = Bay.position;
        Fly.To(t, Bay, Vector3.up * 0.5f, 0.35f, () => { load.Set(0); ItemPool.Release(Item.Gaylord, t); Fx.Puff(bay); });
        Cash.Deposit(pay, bay + Vector3.up);
        Game.I.Save.shipped += boxes;
        Game.I.Shipped(boxes, pay);
        Meta.OnShip(boxes, who, Game.I.RushLeft > 0);
        loaded++;
        Sfx.I.Register();
        Fx.Coins(bay + Vector3.up, 4 + boxes);
        if (who) { Haptic.Medium(); Game.I.CamKick(); }   // the boss feels the payday (a buzz and a camera nudge); the forklift's runs stay quiet
        UI.I.FloatText(bay + Vector3.up * 2f, Manifest(pay, boxes), Kit.Hex("#8cff9e"), 50);
        return true;
    }
}

// ======================================================================
// Power Pack: a bonus station. Stand on it when it's charged for 60 s of double-speed packing and double pay.
// ======================================================================
public class PowerPack : MonoBehaviour
{
    public Zone Zone;
    public Sign Card;
    float stay;
    bool armed;   // only a fresh walk onto the pad counts, not being on it when it unlocks or recharges

    void Start() { Card.Bind(Zone.transform, "POWER PACK"); }

    void Update()
    {
        var g = Game.I;
        if (!Zone.PlayerIn) { stay = 0; armed = true; }
        else if (!g.PowerReady) { stay = 0; armed = false; }
        else if (armed && g.PowerReady && !UI.I.Blocking)
        {
            stay += Time.deltaTime;
            if (stay > 0.5f) { armed = false; g.RequestPower(); }
        }
        // 0 active, 1 ready and free, 2 ready for an ad, 3 ready (no ads in this build), 4 recharging; rewritten once a second at most
        bool ready = g.PowerReady;
        int mode = g.PowerLeft > 0 ? 0 : ready ? (WebBridge.AdsAvailable ? (WebBridge.AdFree || g.PowerFree ? 1 : 2) : 3) : 4;
        int secs = mode == 0 ? Mathf.CeilToInt(g.PowerLeft) : mode == 4 ? Mathf.Max(0, Mathf.CeilToInt(g.PowerCooldown)) : 0;
        if (Card.Changed(mode * 100000L + secs))
            Card.Set(mode == 0 ? "ACTIVE  " + secs + "s" : mode == 1 ? "BONUS · FREE" : mode == 2 ? "BONUS READY · AD" : mode == 3 ? "BONUS READY" : "RECHARGING " + UI.Clock(g.PowerCooldown));
        Card.Flash(ready);
        Card.Alert = ready;   // a bonus waiting to be claimed keeps its card open
        Zone.Color = g.PowerLeft > 0 ? Kit.Hex("#8cff9e") : Kit.Hex("#ff5c9a");
    }
}

// ======================================================================
// Shared: cash pile, unlock pad, upgrade terminal
// ======================================================================
public class CashPile : MonoBehaviour
{
    public ItemStack Pile;
    public Zone Zone;
    double value;
    const int MaxBills = 48;

    public void Deposit(double amount, Vector3 from)
    {
        if (Game.I.AutoBank) { Game.I.AddMoney(amount, true); Sfx.I.Coin(); return; }
        value += amount;
        int bills = Mathf.Clamp(Mathf.CeilToInt((float)(amount / Game.I.BillValue)), 1, 6);
        for (int i = 0; i < bills && Pile.Count < MaxBills; i++) Pile.Add(Item.Cash, from, i * 0.05f);
        if (Pile.Empty) Pile.Add(Item.Cash, from);
    }

    void Update()
    {
        var p = Game.I.Player;
        if (Zone.PlayerIn && !Pile.Empty && p.CashTick())
        {
            int n = Pile.Count;
            double share = value / n;
            value -= share;
            var t = Pile.Pop(out _);
            Fly.To(t, p.transform, new Vector3(0, 0.8f, 0), 0.25f, () => ItemPool.Release(Item.Cash, t));
            Game.I.AddMoney(share, true);
            Sfx.I.Coin();
            UI.I.CashFly(p.transform.position);
            WebBridge.Vibrate(8);
            // training: this step is done when the whole payday is in the wallet, so the first build is affordable when the arrow moves on
            if (Pile.Empty) { value = 0; Game.I.Tutorial(TutStep.Collect); }
        }
    }

    public double Value => value;
}

public class Pad : MonoBehaviour
{
    public string Id;
    public double Cost, Paid;
    public string Label;
    public Action OnDone;
    public Zone Zone;
    public WorldTag Tag;
    float stay, coinT;
    double tagLeft = -1; string tagLabel;
    public bool Done;

    void Update()
    {
        if (Done) return;
        Zone.Progress = (float)(Paid / Cost);
        if (Tag != null)
        {
            double left = Math.Ceiling(Cost - Paid);
            if (left != tagLeft || !ReferenceEquals(Label, tagLabel)) { tagLeft = left; tagLabel = Label; Tag.Set(Label, Kit.Money(left)); }
            Tag.Progress = (float)(Paid / Cost);
        }
        if (!Zone.PlayerIn) { stay = 0; return; }
        if (UI.I.Blocking) return;   // never spend behind the title, a card or the pause menu
        stay += Time.deltaTime;
        if (stay < 0.25f || Game.I.Money < 1) return;

        double rate = Math.Max(Cost * Time.deltaTime / 1.4, 1.0);
        double pay = Math.Min(Math.Min(rate, Game.I.Money), Cost - Paid);
        Game.I.AddMoney(-pay, false);
        Paid += pay;
        coinT -= Time.deltaTime;
        if (coinT <= 0)
        {
            coinT = 0.06f;
            var t = ItemPool.Get(Item.Cash);
            t.position = Game.I.Player.transform.position + Vector3.up * 1.2f;
            Fly.To(t, transform, Vector3.up * 0.1f, 0.3f, () => ItemPool.Release(Item.Cash, t));
            Sfx.I.Coin();
        }
        Game.I.SavePad(Id, Paid);
        if (Paid >= Cost - 0.001)
        {
            Done = true;
            Game.I.CompletePad(this);
        }
    }
}

public class Terminal : MonoBehaviour
{
    public Zone Zone;
    float stay; bool opened;
    void Update()
    {
        if (Zone.PlayerIn)
        {
            if (UI.I.Blocking) return;   // opening the panel would close a welcome-back or daily card
            stay += Time.deltaTime;
            if (stay > 0.35f && !opened) { opened = true; UI.I.OpenUpgrades(); }
        }
        else
        {
            if (opened) UI.I.CloseUpgrades();
            stay = 0; opened = false;
        }
    }
}
