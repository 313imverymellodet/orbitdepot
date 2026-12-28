using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// A label pinned to a world position: crew names, the carry count over the player, unlock pad prices.
public class WorldTag
{
    public enum Kind { Card, Name, Carry, Pad }
    public Kind Style = Kind.Card;
    public RectTransform Rt;
    public Image Bg, Rim, IconImg, Fill, FillBg;
    public Text Title, Value;
    public Transform Follow;
    public Vector3 Offset;
    public bool Visible = true;
    public bool Alive = true;
    public float Progress = -1f;
    public bool Small { set { if (value) Style = Kind.Name; } }
    // Scratch for UI's tag loop (it owns these): the pop-in, "is near the player", and this frame's screen box.
    public float Shown;
    public bool Near, On;
    public float Sx, Sy, Hw, Hh, Ny, Lift;   // Ny: where it would sit untouched; Lift: how far the push-apart has raised it
    public int Rank;   // who gives way when two tags collide: 0 crew name, 1 pad price, 2 the player's own (never moves)

    public void Set(string title, string value)
    {
        if (Title) { Title.text = title ?? ""; Title.gameObject.SetActive(!string.IsNullOrEmpty(title)); }
        if (Value) Value.text = value ?? "";
    }
    public void SetIcon(Sprite s) { if (!IconImg) return; IconImg.sprite = s; IconImg.gameObject.SetActive(s != null); }
    public void Destroy() { Alive = false; if (Rt) UnityEngine.Object.Destroy(Rt.gameObject); }
}

// ORBIT DEPOT HUD: an "ops console" look that matches the floor signage. Dark glass panels, accent rims,
// rolling numbers, cash that flies into the wallet, an objective banner that names the station, celebration banners.
public partial class UI : MonoBehaviour
{
    public static UI I;
    Canvas canvas; CanvasScaler scaler;
    RectTransform root, safe, hud, tagLayer, fx;
    Font F => Kit.Font;

    public static readonly Color Panel = new Color(0.047f, 0.07f, 0.13f, 0.9f), Ink = Kit.Hex("#0c1322"),
        Gold = Kit.Hex("#ffc93c"), Cyan = Kit.Hex("#3cc7ff"), Green = Kit.Hex("#6dff9a"), Pink = Kit.Hex("#ff5c9a"), Orange = Kit.Hex("#ff8a3c"), Soft = new Color(1, 1, 1, 0.62f);

    // joystick
    public Vector2 Joy { get; private set; }
    RectTransform joyBase, joyKnob;
    int joyId = -99; Vector2 joyOrigin; bool joyMouse;
    const float JoyRadius = 110f;

    // hud
    RectTransform wallet, walletIcon, depotPanel, questCard, objective, objChip, arrowRt, powerChip, peakChip, soundBtn;
    Text moneyText, rateText, depotText, expText, questText, questCount, objText, objCode, arrowDist, powerText, peakText, soundText;
    Image objChipImg, arrowImg, arrowGlow;
    HudBar expBar, questBar;
    float moneyPunch, questPunch, objShown; double shownMoney;
    string lastHint, lastQuest;
    public bool Blocking => (modal != null && modalBlocks) || Paused || TitleUp;
    bool modalBlocks;
    RectTransform modal;
    Action modalBack;

    // pause (Play build only): the HUD button, Android back, and leaving the app
    public bool Paused { get; private set; }
    RectTransform pauseUI;
    Text pauseSound, pauseHaptics, removeAdsLabel;
    Button removeAdsBtn, restoreBtn, privacyBtn;

    readonly List<WorldTag> tags = new List<WorldTag>();

    public void Init()
    {
        I = this;
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>();
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        gameObject.AddComponent<GraphicRaycaster>();
        root = (RectTransform)transform;

        tagLayer = Fill("tags", root);
        safe = Fill("safe", root); safe.gameObject.AddComponent<SafeArea>();   // notches, punch-holes, the gesture bar
        hud = Fill("hud", safe);
        BuildHud();
        fx = Fill("fx", root);

        joyBase = (RectTransform)Img(root, HudArt.RingS, Vector2.zero, Vector2.zero, new Vector2(JoyRadius * 2.2f, JoyRadius * 2.2f)).transform;
        joyBase.GetComponent<Image>().color = new Color(1, 1, 1, 0.35f);
        var jg = Img(joyBase, HudArt.Disc, new Vector2(.5f, .5f), Vector2.zero, new Vector2(JoyRadius * 2f, JoyRadius * 2f)); jg.color = new Color(0.4f, 0.7f, 1f, 0.08f);
        joyKnob = (RectTransform)Img(joyBase, HudArt.Disc, new Vector2(.5f, .5f), Vector2.zero, new Vector2(112, 112)).transform;
        joyKnob.GetComponent<Image>().color = new Color(1, 1, 1, 0.88f);
        var kr = Img(joyKnob, HudArt.RingS, new Vector2(.5f, .5f), Vector2.zero, new Vector2(112, 112)); kr.color = Kit.A(Cyan, 0.7f);
        joyBase.gameObject.SetActive(false);

        if (Mobile.Native) BuildPause();
        RefreshSound();
        if (Mobile.Native) ShowTitle(); else StartCoroutine(Intro());   // phones get a title screen; the web build drops straight in
    }

    // ---------------- building blocks ----------------
    RectTransform Rect(string n, Transform p, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(p, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    RectTransform Fill(string n, Transform p)
    {
        var rt = Rect(n, p, Vector2.zero, Vector2.zero, Vector2.zero);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    Image Sliced(Transform p, Sprite s, Color c, float inset = 0)
    {
        var rt = Fill("s", p); rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
        var i = rt.gameObject.AddComponent<Image>(); i.sprite = s; i.type = Image.Type.Sliced; i.color = c; i.raycastTarget = false;
        return i;
    }

    // A dark glass panel with a drop shadow and a coloured rim.
    RectTransform PanelBox(Transform p, Vector2 anchor, Vector2 pos, Vector2 size, Color rim, float alpha = 0.9f, Color? fill = null)
    {
        var rt = Rect("panel", p, anchor, pos, size);
        var sh = Sliced(rt, HudArt.Round, new Color(0, 0, 0, 0.4f), -6); sh.rectTransform.anchoredPosition = new Vector2(0, -6);
        Sliced(rt, HudArt.Round, fill ?? Kit.A(Panel, alpha));
        Sliced(rt, HudArt.Rim, rim);
        return rt;
    }

    // kept for callers that want a plain rounded box
    RectTransform Box(Transform p, Vector2 anchor, Vector2 pos, Vector2 size, Color c)
    {
        var rt = Rect("box", p, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = HudArt.Round; img.type = Image.Type.Sliced; img.color = c; img.raycastTarget = false;
        return rt;
    }

    Image Img(Transform p, Sprite s, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = Rect("img", p, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s; img.preserveAspect = true; img.raycastTarget = false;
        return img;
    }

    Text Txt(Transform p, string s, int size, Vector2 anchor, Vector2 pos, Color c, TextAnchor align = TextAnchor.MiddleCenter, float w = 600)
    {
        size = Mathf.Max(size, 24);
        var rt = Rect("txt", p, anchor, pos, new Vector2(w, size * 1.4f));
        var t = rt.gameObject.AddComponent<Text>();
        t.font = F; t.fontSize = size; t.fontStyle = FontStyle.Normal; t.alignment = align; t.color = c; t.text = s;
        t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    static void Shadow(Text t, float d = 3) { var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.6f); o.effectDistance = new Vector2(d, -d); }

    // One-line labels overflow instead of clipping, so a long string runs into its neighbour. This drops the font
    // (never under `min`) until the string fits `w`. Call it again whenever the string changes.
    static void FitWidth(Text t, int size, float w, int min = 24)
    {
        t.fontSize = size;
        float pw = t.preferredWidth;
        if (pw > w) t.fontSize = Mathf.Max(min, Mathf.FloorToInt(size * w / pw));
    }

    // Apple's 44 pt minimum tap target is about 122 of these units on a 393 pt wide phone.
    const float MinTap = 124f;

    Button Button(Transform p, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color bg, Color fg, Action onClick, out Text text)
    {
        // shadow, face and gloss are all children so the shadow sits under the face (a parent Image would draw first)
        var rt = Rect("btn", p, anchor, pos, size);
        var sh = Sliced(rt, HudArt.Round, new Color(0, 0, 0, 0.3f), -3); sh.rectTransform.anchoredPosition = new Vector2(0, -7);
        var img = Sliced(rt, HudArt.Round, bg); img.raycastTarget = true;
        // a button drawn smaller than MinTap keeps its look and takes taps from an invisible margin (negative padding grows the hit area)
        float px = Mathf.Max(0, (MinTap - size.x) * 0.5f), py = Mathf.Max(0, (MinTap - size.y) * 0.5f);
        img.raycastPadding = new Vector4(-px, -py, -px, -py);
        Sliced(rt, HudArt.GlossRound, new Color(1, 1, 1, 0.55f));
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(() => { Sfx.I.Click(); WebBridge.Vibrate(10); onClick(); });
        rt.gameObject.AddComponent<Press>();
        text = Txt(rt, label, 44, new Vector2(.5f, .5f), Vector2.zero, fg, TextAnchor.MiddleCenter, size.x);
        return b;
    }

    // ---------------- HUD ----------------
    void BuildHud()
    {
        // wallet: cash, income rate
        wallet = PanelBox(hud, new Vector2(0, 1), new Vector2(40 + 190, -72), new Vector2(380, 112), Kit.A(Green, 0.35f));
        walletIcon = (RectTransform)Img(wallet, Kit.CashSprite, new Vector2(0, .5f), new Vector2(64, 4), new Vector2(84, 44)).transform;
        walletIcon.localRotation = Quaternion.Euler(0, 0, 10);
        var wg = Img(wallet, HudArt.Glow, new Vector2(0, .5f), new Vector2(64, 4), new Vector2(150, 150)); wg.color = Kit.A(Green, 0.18f); wg.transform.SetAsFirstSibling();
        moneyText = Txt(wallet, "0", 56, new Vector2(0, .5f), new Vector2(124, 14), Color.white, TextAnchor.MiddleLeft, 260);
        moneyText.rectTransform.pivot = new Vector2(0, .5f); Shadow(moneyText, 2);
        rateText = Txt(wallet, "", 26, new Vector2(0, .5f), new Vector2(126, -30), Kit.A(Green, 0.95f), TextAnchor.MiddleLeft, 260);
        rateText.rectTransform.pivot = new Vector2(0, .5f);

        // depot + expansion progress
        depotPanel = PanelBox(hud, new Vector2(.5f, 1), new Vector2(0, -72), new Vector2(400, 112), Kit.A(Gold, 0.35f));
        depotText = Txt(depotPanel, "", 34, new Vector2(.5f, 1), new Vector2(0, -32), Color.white, TextAnchor.MiddleCenter, 380); Shadow(depotText, 2);
        expBar = new HudBar(depotPanel, new Vector2(.5f, 0), new Vector2(0, 28), new Vector2(330, 22), Gold, Kit.Hex("#fff3c4"), 0, 0, F);
        expText = Txt(depotPanel, "", 24, new Vector2(.5f, 0), new Vector2(0, 54), Kit.A(Gold, 0.9f), TextAnchor.MiddleCenter, 380);

        // sound (on the phone this corner is the pause button; sound and vibration live in the pause menu)
        soundBtn = (RectTransform)Button(hud, "", new Vector2(1, 1), new Vector2(-92, -72), new Vector2(124, 112), Kit.A(Panel, 0.95f), Color.white, () =>
        {
            if (Mobile.Native) { Pause(); return; }
            ToggleSound();
        }, out soundText).transform;
        soundText.fontSize = Mobile.Native ? 48 : 26;

        // quest card
        questCard = PanelBox(hud, new Vector2(0, 1), new Vector2(40 + 240, -214), new Vector2(480, 128), Kit.A(Gold, 0.3f));
        var qs = Img(questCard, null, new Vector2(0, .5f), new Vector2(14, 0), new Vector2(8, 96)); qs.color = Gold;
        Txt(questCard, "QUEST", 24, new Vector2(0, 1), new Vector2(36 + 60, -26), Gold, TextAnchor.MiddleLeft, 200).rectTransform.pivot = new Vector2(0, .5f);
        questText = Txt(questCard, "", 32, new Vector2(0, .5f), new Vector2(36, 6), Color.white, TextAnchor.MiddleLeft, 430);
        questText.rectTransform.pivot = new Vector2(0, .5f);
        questBar = new HudBar(questCard, new Vector2(0, 0), new Vector2(36 + 160, 26), new Vector2(320, 20), Gold, Kit.Hex("#fff3c4"), 0, 0, F);
        questCount = Txt(questCard, "", 24, new Vector2(1, 0), new Vector2(-24, 26), Soft, TextAnchor.MiddleRight, 120);
        questCount.rectTransform.pivot = new Vector2(1, .5f);

        // status chips
        powerChip = Chip(new Vector2(40 + 160, -320), Pink, out powerText);
        peakChip = Chip(new Vector2(40 + 160, -400), Orange, out peakText);

        // objective banner (bottom): station code chip + what to do
        objective = PanelBox(hud, new Vector2(.5f, 0), new Vector2(0, 250), new Vector2(760, 104), Kit.A(Gold, 0.45f), 0.94f);
        objChip = Rect("chip", objective, new Vector2(0, .5f), new Vector2(70, 0), new Vector2(104, 76));
        objChipImg = objChip.gameObject.AddComponent<Image>(); objChipImg.sprite = HudArt.Round; objChipImg.type = Image.Type.Sliced; objChipImg.raycastTarget = false;
        objCode = Txt(objChip, "", 34, new Vector2(.5f, .5f), Vector2.zero, Ink, TextAnchor.MiddleCenter, 104);
        objText = Txt(objective, "", 36, new Vector2(0, .5f), new Vector2(140, 0), Color.white, TextAnchor.MiddleLeft, 600);
        objText.rectTransform.pivot = new Vector2(0, .5f);

        BuildDailyButtons();
        BuildLevelButton();

        // objective arrow
        arrowRt = Rect("arrow", fx == null ? hud : hud, Vector2.zero, Vector2.zero, new Vector2(96, 96));
        arrowGlow = Img(arrowRt, HudArt.Glow, new Vector2(.5f, .5f), Vector2.zero, new Vector2(170, 170)); arrowGlow.color = Kit.A(Gold, 0.35f);
        arrowImg = Img(arrowRt, Sprite.Create(Kit.Arrow, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f)), new Vector2(.5f, .5f), Vector2.zero, new Vector2(90, 90));
        arrowImg.color = Gold;
        arrowDist = Txt(arrowRt, "", 26, new Vector2(.5f, .5f), new Vector2(0, -66), Color.white, TextAnchor.MiddleCenter, 160); Shadow(arrowDist, 2);
    }

    RectTransform Chip(Vector2 pos, Color c, out Text t)
    {
        var rt = PanelBox(hud, new Vector2(0, 1), pos, new Vector2(320, 64), Kit.A(c, 0.6f), 0.92f);
        var d = Img(rt, HudArt.Disc, new Vector2(0, .5f), new Vector2(34, 0), new Vector2(20, 20)); d.color = c;
        t = Txt(rt, "", 30, new Vector2(0, .5f), new Vector2(58, 0), c, TextAnchor.MiddleLeft, 260);
        t.rectTransform.pivot = new Vector2(0, .5f);
        rt.gameObject.SetActive(false);
        return rt;
    }

    void ToggleSound() { Game.I.Save.muted = !Game.I.Save.muted; Sfx.I.SetMuted(Game.I.Save.muted); RefreshSound(); }

    public void RefreshSound()
    {
        soundText.text = Mobile.Native ? "II" : Game.I.Save.muted ? "SOUND\nOFF" : "SOUND\nON";
        if (pauseSound) pauseSound.text = Game.I.Save.muted ? "SOUND: OFF" : "SOUND: ON";
        if (pauseHaptics) pauseHaptics.text = PlayerPrefs.GetInt("haptics_off", 0) == 1 ? "VIBRATION: OFF" : "VIBRATION: ON";
    }

    // ---------------- world tags ----------------
    public WorldTag Tag(Transform follow, Vector3 offset, bool icon)
    {
        var t = new WorldTag { Follow = follow, Offset = offset };
        t.Rt = Rect("tag", tagLayer, Vector2.zero, Vector2.zero, new Vector2(220, 96));
        var sh = Sliced(t.Rt, HudArt.Round, new Color(0, 0, 0, 0.35f), -4); sh.rectTransform.anchoredPosition = new Vector2(0, -5);
        t.Bg = Sliced(t.Rt, HudArt.Round, Panel);
        t.Rim = Sliced(t.Rt, HudArt.Rim, Kit.A(Gold, 0.4f));
        t.Title = Txt(t.Rt, "", 22, new Vector2(.5f, .5f), new Vector2(0, 22), Gold, TextAnchor.MiddleCenter, 300);
        t.Value = Txt(t.Rt, "", 38, new Vector2(.5f, .5f), new Vector2(0, -10), Color.white, TextAnchor.MiddleCenter, 300);
        t.FillBg = Img(t.Rt, null, new Vector2(.5f, 0), new Vector2(0, 12), new Vector2(160, 8)); t.FillBg.color = new Color(1, 1, 1, 0.12f); t.FillBg.preserveAspect = false;
        t.Fill = Img(t.FillBg.rectTransform, null, new Vector2(0, .5f), Vector2.zero, new Vector2(0, 8)); t.Fill.color = Gold; t.Fill.preserveAspect = false;
        t.Fill.rectTransform.pivot = new Vector2(0, .5f);
        if (icon) { t.IconImg = Img(t.Rt, null, new Vector2(.5f, .5f), new Vector2(-38, 0), new Vector2(66, 66)); t.IconImg.gameObject.SetActive(false); }
        t.Title.gameObject.SetActive(false);
        tags.Add(t);
        return t;
    }

    // ---------------- floating text ----------------
    // Labels and bills are pooled and stepped from LateUpdate (TickFx): nothing is created or destroyed per call
    // once the pools have warmed up, and there is no coroutine per label.
    class FloatItem { public RectTransform rt; public Image bg; public Text t; public Vector3 world; public Color c; public float k, fit; public int born; }
    readonly List<FloatItem> floats = new List<FloatItem>();
    readonly Stack<FloatItem> floatPool = new Stack<FloatItem>();

    public void FloatText(Vector3 world, string s, Color c, int size = 48)
    {
        FloatItem f;
        if (floatPool.Count > 0)
        {
            f = floatPool.Pop();
            int fs = Mathf.Max(size, 24);   // the floor Txt applies
            f.rt.gameObject.SetActive(true); f.rt.SetAsLastSibling();   // newest on top, as when each label was a new object
            f.t.fontSize = fs; f.t.rectTransform.sizeDelta = new Vector2(1000, fs * 1.4f); f.t.text = s;
        }
        else
        {
            f = new FloatItem();
            f.rt = Rect("float", fx, Vector2.zero, Vector2.zero, new Vector2(200, size * 1.6f));
            f.bg = Sliced(f.rt, HudArt.Round, new Color(0.03f, 0.05f, 0.1f, 0.78f));
            f.t = Txt(f.rt, s, size, new Vector2(.5f, .5f), Vector2.zero, c, TextAnchor.MiddleCenter, 1000);
            Shadow(f.t, 2);
        }
        f.rt.sizeDelta = new Vector2(f.t.preferredWidth + 48, size * 1.55f);
        f.fit = Mathf.Min(1f, (root.rect.width - 32f) / f.rt.sizeDelta.x);   // a line wider than the screen is scaled to fit it
        f.world = world; f.c = c; f.k = 0; f.born = Time.frameCount;
        StepFloat(f);
        floats.Add(f);
    }

    // one frame of a label: rises 150 units over 1.3 s, pops in, fades over the last third
    void StepFloat(FloatItem f)
    {
        f.k += Time.unscaledDeltaTime / 1.3f;
        float k = f.k;
        var sp = Game.I.Cam.WorldToScreenPoint(f.world);
        // a long line (a shipping manifest) that would be cut by a screen edge slides inward
        sp.x = EdgeSlide(sp.x, f.rt.sizeDelta.x * 0.5f * f.fit * canvas.scaleFactor + 8f);
        f.rt.position = sp + Vector3.up * (Mathf.Sqrt(k) * 150f * canvas.scaleFactor);
        float s = k < 0.12f ? Mathf.Lerp(0.4f, 1.12f, k / 0.12f) : Mathf.Lerp(1.12f, 1f, (k - 0.12f) * 4f);
        f.rt.localScale = Vector3.one * (s * f.fit);
        float a = Mathf.Clamp01((1f - k) * 3f);
        f.t.color = Kit.A(f.c, a); f.bg.color = new Color(0.03f, 0.05f, 0.1f, 0.78f * a);
    }

    // Bills collected at the cash pile fly up into the wallet.
    class FlyItem { public RectTransform rt; public Vector3 from, mid; public float k, spin, wait; public int born; }
    readonly List<FlyItem> flies = new List<FlyItem>();
    readonly Stack<FlyItem> flyPool = new Stack<FlyItem>();
    RectTransform fxTop;   // bills from a claim button fly over the open card; made on first use
    float lastFly;
    public void CashFly(Vector3 world)
    {
        if (Time.unscaledTime - lastFly < 0.045f) return;
        lastFly = Time.unscaledTime;
        SpawnFly(fx, Game.I.Cam.WorldToScreenPoint(world + Vector3.up), 0);
    }

    // The same bills from a point on screen (a claim button): `count` of them leave a beat apart and land in the wallet.
    public void CashBurst(Vector3 screen, int count = 8)
    {
        if (!fxTop) fxTop = Fill("fxTop", root);
        fxTop.SetAsLastSibling();   // above the card that is open, or the one that just rebuilt
        for (int i = 0; i < count; i++) SpawnFly(fxTop, screen, i * 0.045f);
    }

    void SpawnFly(RectTransform layer, Vector3 from, float wait)
    {
        FlyItem f;
        if (flyPool.Count > 0)
        {
            f = flyPool.Pop();
            if (f.rt.parent != layer) f.rt.SetParent(layer, false);
            f.rt.gameObject.SetActive(true); f.rt.SetAsLastSibling();
        }
        else
        {
            f = new FlyItem();
            f.rt = Img(layer, Kit.CashSprite, Vector2.zero, Vector2.zero, new Vector2(64, 34)).rectTransform;
        }
        f.from = from; f.k = 0; f.wait = wait; f.born = Time.frameCount;
        f.spin = UnityEngine.Random.Range(-200f, 200f);
        f.mid = from + new Vector3(UnityEngine.Random.Range(-120f, 120f), UnityEngine.Random.Range(60f, 200f), 0) * canvas.scaleFactor;
        if (wait > 0) f.rt.localScale = Vector3.zero; else StepFly(f);   // a bill that is waiting its turn stays hidden
        flies.Add(f);
    }

    // one frame of a bill: an arc from where it started, over `mid`, into the wallet icon in 0.55 s
    void StepFly(FlyItem f)
    {
        f.k += Time.unscaledDeltaTime / 0.55f;
        float k = f.k, e = k * k * (3f - 2f * k);
        var to = walletIcon.position;
        var a = Vector3.Lerp(f.from, f.mid, e); var b = Vector3.Lerp(f.mid, to, e);
        f.rt.position = Vector3.Lerp(a, b, e);
        f.rt.localRotation = Quaternion.Euler(0, 0, f.spin * k);
        f.rt.localScale = Vector3.one * Mathf.Lerp(1.15f, 0.7f, e);
    }

    // Steps every live label and bill once a frame. Each took its first step when it spawned, and goes back to its
    // pool on the frame after it finishes: the same frames the old coroutines drew.
    void TickFx()
    {
        int frame = Time.frameCount;
        for (int i = floats.Count - 1; i >= 0; i--)
        {
            var f = floats[i];
            if (f.born == frame) continue;
            if (f.k < 1f) { StepFloat(f); continue; }
            f.rt.gameObject.SetActive(false);
            floats[i] = floats[floats.Count - 1]; floats.RemoveAt(floats.Count - 1);
            floatPool.Push(f);
        }
        for (int i = flies.Count - 1; i >= 0; i--)
        {
            var f = flies[i];
            if (f.born == frame) continue;
            if (f.wait > 0) { f.wait -= Time.unscaledDeltaTime; if (f.wait > 0) continue; }
            if (f.k < 1f) { StepFly(f); continue; }
            f.rt.gameObject.SetActive(false);
            flies[i] = flies[flies.Count - 1]; flies.RemoveAt(flies.Count - 1);
            flyPool.Push(f);
            moneyPunch = 1f;   // the wallet bumps as each bill lands
        }
    }

    // ---------------- celebration banner (unlocks, hires, new depot) ----------------
    readonly Queue<(string kicker, string title, string sub, Color c)> celebrations = new Queue<(string, string, string, Color)>();
    bool celebrating;
    public void Celebrate(string kicker, string title, string sub, Color c)
    {
        celebrations.Enqueue((kicker, title, sub, c));
        if (!celebrating) StartCoroutine(RunCelebrations());
    }

    System.Collections.IEnumerator RunCelebrations()
    {
        celebrating = true;
        while (celebrations.Count > 0)
        {
            var (kicker, title, sub, c) = celebrations.Dequeue();
            var rt = PanelBox(fx, new Vector2(.5f, .5f), new Vector2(0, 380), new Vector2(820, 230), Kit.A(c, 0.85f), 0.96f);
            var glow = Img(rt, HudArt.Glow, new Vector2(.5f, .5f), Vector2.zero, new Vector2(1200, 520)); glow.color = Kit.A(c, 0.22f); glow.transform.SetAsFirstSibling();
            var bar = Img(rt, null, new Vector2(.5f, 1), new Vector2(0, -8), new Vector2(740, 8)); bar.color = c; bar.preserveAspect = false;
            var k1 = Txt(rt, kicker, 28, new Vector2(.5f, 1), new Vector2(0, -46), c);
            var t1 = Txt(rt, title, 66, new Vector2(.5f, .5f), new Vector2(0, 2), Color.white); Shadow(t1, 3);
            var s1 = Txt(rt, sub, 30, new Vector2(.5f, 0), new Vector2(0, 42), Soft);
            var shine = Img(rt, HudArt.Shine, new Vector2(0, .5f), Vector2.zero, new Vector2(140, 300)); shine.color = new Color(1, 1, 1, 0.25f); shine.rectTransform.localRotation = Quaternion.Euler(0, 0, -20);
            float k = 0;
            while (k < 2.6f && rt)
            {
                k += Time.unscaledDeltaTime;
                float pop = Mathf.Clamp01(k / 0.35f), fade = Mathf.Clamp01((2.6f - k) / 0.35f);
                rt.SetAsLastSibling();   // crew chatter that starts meanwhile goes behind the banner
                rt.localScale = Vector3.one * Kit.EaseOutBack(pop) * Mathf.Lerp(0.9f, 1f, fade);
                rt.anchoredPosition = new Vector2(0, 380 + (1f - fade) * 60f);
                foreach (var g in rt.GetComponentsInChildren<Graphic>()) { var col = g.color; if (g != glow && g != shine) g.canvasRenderer.SetAlpha(fade); }
                glow.canvasRenderer.SetAlpha(fade);
                shine.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-100f, 920f, Mathf.Clamp01((k - 0.25f) / 0.6f)), 0);
                shine.canvasRenderer.SetAlpha(fade);
                yield return null;
            }
            if (rt) Destroy(rt.gameObject);
        }
        celebrating = false;
    }

    // ---------------- brand intro ----------------
    System.Collections.IEnumerator Intro()
    {
        var o = Fill("intro", root);
        var bg = o.gameObject.AddComponent<Image>(); bg.color = new Color(0.02f, 0.035f, 0.08f, 1f); bg.raycastTarget = false;
        var glow = Img(o, HudArt.Glow, new Vector2(.5f, .55f), Vector2.zero, new Vector2(1300, 900)); glow.color = Kit.A(Cyan, 0.18f);
        var a = Txt(o, "ORBIT", 170, new Vector2(.5f, .55f), new Vector2(0, 90), Color.white); Shadow(a, 6);
        var b = Txt(o, "DEPOT", 170, new Vector2(.5f, .55f), new Vector2(0, -80), Cyan); Shadow(b, 6);
        var c = Txt(o, "RECEIVE · PICK · PACK · SHIP", 38, new Vector2(.5f, .55f), new Vector2(0, -210), Soft);
        float k = 0;
        while (k < 1.9f)
        {
            k += Time.unscaledDeltaTime;
            if (k > 0.4f && (Input.anyKeyDown || Input.touchCount > 0)) k = Mathf.Max(k, 1.5f);
            float inn = Mathf.Clamp01(k / 0.5f), outt = Mathf.Clamp01((1.9f - k) / 0.4f);
            a.rectTransform.localScale = b.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, Kit.EaseOutBack(inn));
            foreach (var g in o.GetComponentsInChildren<Graphic>()) g.canvasRenderer.SetAlpha(outt * (g == bg ? 1f : inn));
            yield return null;
        }
        Destroy(o.gameObject);
    }

    // ---------------- modal panels ----------------
    RectTransform upgrades;
    readonly List<Action> upgradeRefresh = new List<Action>();

    RectTransform Modal(float h, bool blocking = true, Action back = null)
    {
        CloseModal();
        modal = Fill("modal", root);
        modalBlocks = blocking; modalBack = back;
        if (blocking) { var shade = modal.gameObject.AddComponent<Image>(); shade.color = new Color(0.01f, 0.02f, 0.06f, 0.62f); }
        var ms = Fill("safe", modal); ms.gameObject.AddComponent<SafeArea>();
        if (pauseUI) pauseUI.SetAsLastSibling();   // a card that opens while paused waits under the pause menu
        var card = PanelBox(ms, blocking ? new Vector2(.5f, .5f) : new Vector2(.5f, 0), blocking ? new Vector2(0, -40) : new Vector2(0, h * 0.5f + 60), new Vector2(940, h), Kit.A(Cyan, 0.4f), 0.97f);
        var bgImg = card.GetComponentsInChildren<Image>()[1]; bgImg.raycastTarget = true;
        var top = Img(card, null, new Vector2(.5f, 1), new Vector2(0, -8), new Vector2(860, 6)); top.color = Kit.A(Cyan, 0.8f); top.preserveAspect = false;
        StartCoroutine(PopIn(card));
        return card;
    }

    System.Collections.IEnumerator PopIn(RectTransform r)
    {
        float k = 0;
        while (k < 1f && r) { k += Time.unscaledDeltaTime / 0.25f; r.localScale = Vector3.one * Kit.EaseOutBack(Mathf.Clamp01(k)); yield return null; }   // the card can close mid-pop
    }

    public void CloseModal()
    {
        if (modal) Destroy(modal.gameObject);
        modal = null; upgrades = null; progress = null; modalBack = null;
        upgradeRefresh.Clear();
    }

    // A stat as Game's own formula gives it at another upgrade level: set the saved level, read it, put the level back.
    static double StatAt(ref int lv, int at, Func<double> read) { int was = lv; lv = at; double v = read(); lv = was; return v; }
    const string Then = " › ";   // "now › next" (the font has no arrow glyph)

    public void OpenUpgrades()
    {
        var g = Game.I;
        // pre + at(level) + post reads "Walk 4.6 m/s"; a row shows this level and the next one
        var rows = new List<(string code, string name, string pre, Func<int, string> at, string post, Color c, Func<int> lv, int max, Func<double> cost, Action buy)>
        {
            (">>", "SPEED", "Walk ", l => StatAt(ref g.Save.lvSpeed, l, () => g.MoveSpeed).ToString("0.0"), " m/s", Cyan, () => g.Save.lvSpeed, 6, () => g.UpgradeCost(0), () => g.Save.lvSpeed++),
            ("+2", "CAPACITY", "Carry ", l => StatAt(ref g.Save.lvCap, l, () => g.Capacity).ToString("0"), " boxes", Gold, () => g.Save.lvCap, 8, () => g.UpgradeCost(1), () => g.Save.lvCap++),
            // the bonus over an un-upgraded box, so depot, express and power-pack multipliers cancel out
            ("$", "PROFIT", "Pay ", l => "+" + Math.Round((StatAt(ref g.Save.lvProfit, l, () => g.BoxPrice) / StatAt(ref g.Save.lvProfit, 0, () => g.BoxPrice) - 1) * 100) + "%", " per box", Green, () => g.Save.lvProfit, 10, () => g.UpgradeCost(2), () => g.Save.lvProfit++),
        };
        if (g.StaffCount > 0) rows.Add(("x2", "CREW", "Crew speed ", l => "×" + StatAt(ref g.Save.lvStaff, l, () => g.StaffSpeed).ToString("0.0"), "", Pink, () => g.Save.lvStaff, 6, () => g.UpgradeCost(3), () => g.Save.lvStaff++));

        var card = Modal(250 + rows.Count * 168, false);
        upgrades = card;
        Txt(card, "OPS TERMINAL", 26, new Vector2(.5f, 1), new Vector2(0, -50), Cyan);
        var title = Txt(card, "UPGRADES", 60, new Vector2(.5f, 1), new Vector2(0, -100), Color.white); Shadow(title, 3);
        Button(card, "X", new Vector2(1, 1), new Vector2(-70, -74), new Vector2(84, 84), new Color(1, 1, 1, 0.1f), Color.white, CloseUpgrades, out _);
        var buyCol = Kit.Hex("#35C46A");
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            float y = -220 - i * 168;
            var row = PanelBox(card, new Vector2(.5f, 1), new Vector2(0, y), new Vector2(860, 148), Kit.A(r.c, 0.25f), 0.9f);
            var badge = Img(row, HudArt.Disc, new Vector2(0, .5f), new Vector2(76, 0), new Vector2(104, 104)); badge.color = Kit.A(r.c, 0.18f);
            var ring = Img(row, HudArt.RingS, new Vector2(0, .5f), new Vector2(76, 0), new Vector2(104, 104)); ring.color = r.c;
            Txt(row, r.code, 40, new Vector2(0, .5f), new Vector2(76, 0), r.c, TextAnchor.MiddleCenter, 104);
            var nm = Txt(row, r.name, 40, new Vector2(0, .5f), new Vector2(150, 30), Color.white, TextAnchor.MiddleLeft, 340); nm.rectTransform.pivot = new Vector2(0, .5f);
            var st = Txt(row, "", 30, new Vector2(0, .5f), new Vector2(150, -8), Color.white, TextAnchor.MiddleLeft, 440); st.rectTransform.pivot = new Vector2(0, .5f);
            // level pips
            var pips = new List<Image>();
            for (int k = 0; k < r.max; k++)
            {
                var pip = Img(row, HudArt.Round, new Vector2(0, .5f), new Vector2(160 + k * 30, -42), new Vector2(22, 14)); pip.type = Image.Type.Sliced; pip.preserveAspect = false;
                pips.Add(pip);
            }
            Text costText = null; Button btn = null;
            int shownLv = -1; double shownMult = 0, cost = 0; float pop = 0;
            btn = Button(row, "", new Vector2(1, .5f), new Vector2(-140, 0), new Vector2(230, 116), buyCol, Color.white, () =>
            {
                if (r.lv() >= r.max) return;
                double c = r.cost();
                if (g.Money < c) { Sfx.I.Deny(); return; }
                g.AddMoney(-c, false);
                r.buy(); g.Progress(MissionType.Buy); Meta.OnUpgrade();
                g.Persist();
                Sfx.I.LevelUp(); Haptic.Medium();
                pop = 1f;
                foreach (var a in upgradeRefresh) a();
            }, out costText);
            costText.fontSize = 38;
            Action refresh = () =>
            {
                int lv = r.lv();
                bool max = lv >= r.max;
                double mult = g.DepotMult;
                if (lv != shownLv || mult != shownMult)   // this runs every frame while the card is up: build the strings only when the level moves
                {
                    shownLv = lv; shownMult = mult;
                    cost = max ? 0 : r.cost();
                    for (int k = 0; k < pips.Count; k++) pips[k].color = k < lv ? r.c : new Color(1, 1, 1, 0.12f);
                    costText.text = max ? "MAX" : Kit.Money(cost);
                    st.text = r.pre + r.at(lv) + (max ? "" : Then + "<color=#6dff9a>" + r.at(lv + 1) + "</color>") + r.post;   // the next value in Green
                    FitWidth(st, 30, 440);   // from x 150 to the button's left edge at 605, less a gap
                }
                bool afford = !max && g.Money >= cost;
                ((Image)btn.targetGraphic).color = max ? new Color(1, 1, 1, 0.12f) : afford ? buyCol : new Color(1, 1, 1, 0.1f);
                costText.color = afford || max ? Color.white : new Color(1, 1, 1, 0.45f);
                if (pop > 0)   // just bought: the lit pips jump, the new one most
                {
                    pop = Mathf.MoveTowards(pop, 0, Time.unscaledDeltaTime * 4f);
                    for (int k = 0; k < pips.Count; k++) pips[k].rectTransform.localScale = Vector3.one * (1f + pop * (k == lv - 1 ? 0.9f : k < lv ? 0.3f : 0f));
                }
            };
            upgradeRefresh.Add(refresh);
            refresh();
        }
        WebBridge.Event("open_upgrades");
    }

    public void CloseUpgrades() { if (upgrades) CloseModal(); }

    public void Confirm(string title, string body, string ok, Action onOk, string ad = null, Action onAd = null, string cancel = null)
    {
        // Android back on a prompt: the cancel button if there is one, otherwise the plain OK (never the ad)
        var card = Modal(ad != null || cancel != null ? 660 : 540, true, cancel != null ? null : onOk);
        var t = Txt(card, title, 60, new Vector2(.5f, 1), new Vector2(0, -92), Color.white); Shadow(t, 3);
        var b = Txt(card, body, 36, new Vector2(.5f, 1), new Vector2(0, -220), Soft, TextAnchor.MiddleCenter, 820);
        b.horizontalOverflow = HorizontalWrapMode.Wrap; b.rectTransform.sizeDelta = new Vector2(820, 160);
        float y = 150;
        // labels carry amounts and depot names: each shrinks to stay inside its button
        if (ad != null) { Button(card, (WebBridge.AdFree ? "FREE: " : "WATCH AD: ") + ad, new Vector2(.5f, 0), new Vector2(0, y + 150), new Vector2(720, 120), Gold, Ink, () => { CloseModal(); onAd(); }, out var adText); FitWidth(adText, 44, 680); }
        Button(card, ok, new Vector2(.5f, 0), new Vector2(cancel != null ? 180 : 0, y - (ad != null ? 10 : 0)), new Vector2(cancel != null ? 340 : 720, 120), Kit.Hex("#35C46A"), Color.white, () => { CloseModal(); onOk?.Invoke(); }, out var okText);
        FitWidth(okText, 44, cancel != null ? 310 : 680);
        if (cancel != null) { Button(card, cancel, new Vector2(.5f, 0), new Vector2(-190, y), new Vector2(340, 120), new Color(1, 1, 1, 0.12f), Color.white, CloseModal, out var cancelText); FitWidth(cancelText, 44, 310); }
    }

    // ---------------- pause (Play build) ----------------
    void BuildPause()
    {
        pauseUI = Fill("pause", root);
        var shade = pauseUI.gameObject.AddComponent<Image>(); shade.color = new Color(0.01f, 0.02f, 0.06f, 0.86f);
        var ps = Fill("safe", pauseUI); ps.gameObject.AddComponent<SafeArea>();
        var card = PanelBox(ps, new Vector2(.5f, .5f), Vector2.zero, new Vector2(820, 1180), Kit.A(Cyan, 0.4f), 0.97f);
        Txt(card, "ORBIT DEPOT", 28, new Vector2(.5f, 1), new Vector2(0, -60), Cyan);
        var t = Txt(card, "PAUSED", 96, new Vector2(.5f, 1), new Vector2(0, -150), Color.white); Shadow(t, 4);
        Button(card, "RESUME", new Vector2(.5f, 1), new Vector2(0, -320), new Vector2(680, 150), Kit.Hex("#35C46A"), Color.white, Resume, out var rl);
        rl.fontSize = 60;
        Button(card, "", new Vector2(.5f, 1), new Vector2(0, -490), new Vector2(680, 120), new Color(1, 1, 1, 0.12f), Color.white, ToggleSound, out pauseSound);
        Button(card, "", new Vector2(.5f, 1), new Vector2(0, -630), new Vector2(680, 120), new Color(1, 1, 1, 0.12f), Color.white, () =>
        {
            PlayerPrefs.SetInt("haptics_off", PlayerPrefs.GetInt("haptics_off", 0) == 1 ? 0 : 1); PlayerPrefs.Save();
            Mobile.Vibrate(30); RefreshSound();
        }, out pauseHaptics);
        Button(card, "SHARE ORBIT DEPOT", new Vector2(.5f, 1), new Vector2(0, -770), new Vector2(680, 120), Cyan, Ink, () => Mobile.Share(ShareText(), "Share ORBIT DEPOT"), out _);
        removeAdsBtn = Button(card, "", new Vector2(.5f, 1), new Vector2(0, -905), new Vector2(300, 96), new Color(1, 1, 1, 0.1f), Gold, Ads.BuyRemoveAds, out removeAdsLabel);
        removeAdsLabel.fontSize = 28;
        restoreBtn = Button(card, "RESTORE", new Vector2(.5f, 1), new Vector2(0, -905), new Vector2(220, 96), new Color(1, 1, 1, 0.1f), Soft, Ads.RestorePurchases, out var rsl);
        rsl.fontSize = 28;
        privacyBtn = Button(card, "AD CHOICES", new Vector2(.5f, 1), new Vector2(0, -905), new Vector2(220, 96), new Color(1, 1, 1, 0.1f), Soft, Ads.ShowPrivacyOptions, out var pl);
        pl.fontSize = 28;
        // 124 under the row above (was 110), so the two MinTap hit areas meet instead of overlapping
        Button(card, "PRIVACY POLICY", new Vector2(.5f, 1), new Vector2(0, -1029), new Vector2(340, 84), new Color(1, 1, 1, 0.1f), Soft, Ads.OpenPrivacyPolicy, out var ppl);
        ppl.fontSize = 28;
        Txt(card, "Your depot saves automatically", 28, new Vector2(.5f, 0), new Vector2(0, 70), Soft);
        pauseUI.gameObject.SetActive(false);
        Ads.Changed += RefreshAds;
        RefreshAds();
    }

    // Remove Ads pass, restoring it (App Store) and the consent form (EEA/UK), from the pause menu
    void RefreshAds()
    {
        if (!removeAdsBtn) return;
        removeAdsBtn.gameObject.SetActive(!Ads.AdFree && Ads.CanBuyRemoveAds);
        removeAdsLabel.text = "NO ADS  ·  " + Ads.RemoveAdsPrice;
        restoreBtn.gameObject.SetActive(Ads.ShowRestoreButton);
        privacyBtn.gameObject.SetActive(Ads.PrivacyOptionsRequired);
        // centre whichever of the three are showing on one row
        var row = new List<Button>();
        foreach (var b in new[] { removeAdsBtn, restoreBtn, privacyBtn }) if (b.gameObject.activeSelf) row.Add(b);
        float total = -20, x;
        foreach (var b in row) total += ((RectTransform)b.transform).sizeDelta.x + 20;
        x = -total / 2;
        foreach (var b in row)
        {
            var rt = (RectTransform)b.transform;
            rt.anchoredPosition = new Vector2(x + rt.sizeDelta.x / 2, -905);
            x += rt.sizeDelta.x + 20;
        }
    }

    string ShareText()
    {
        var g = Game.I;
        return "I'm running " + g.DepotName + " in ORBIT DEPOT and have shipped " + Kit.Money(g.Save.lifetime) + " of cargo across the galaxy. Can you run a faster floor?\n"
            + (Application.platform == RuntimePlatform.IPhonePlayer ? "https://apps.apple.com/app/id6848456851" : "https://play.google.com/store/apps/details?id=com.mellovibes.orbitdepot");
    }

    public void Pause()
    {
        if (!pauseUI || Paused || TitleUp) return;   // the title screen already holds the game
        Paused = true;
        Time.timeScale = 0f; AudioListener.pause = true;
        RefreshSound();
        pauseUI.gameObject.SetActive(true);
        pauseUI.SetAsLastSibling();
        Game.I.Persist();
    }

    public void Resume()
    {
        if (!Paused) return;
        Paused = false;
        Time.timeScale = 1f; AudioListener.pause = false;
        pauseUI.gameObject.SetActive(false);
    }

    // Android back: from the pause menu to the home screen, out of any open panel, otherwise pause
    public void Back()
    {
        if (Paused) { Mobile.MoveToBack(); return; }
        if (modal != null) { var a = modalBack; CloseModal(); a?.Invoke(); return; }
        Pause();
    }

    // ---------------- per-frame ----------------
    void Update()
    {
        if (titleUI) titleUI.SetAsLastSibling();   // stays above the welcome-back card until PLAY
        hud.gameObject.SetActive(!TitleUp); tagLayer.gameObject.SetActive(!TitleUp);
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        scaler.matchWidthOrHeight = aspect > 0.75f ? 1f : 0f;
        // landscape: the canvas matches height, so scale the HUD up to a comfortable size
        float hs = root.rect.width > root.rect.height ? 1.3f : 1f;
        hud.anchorMin = hud.anchorMax = new Vector2(.5f, .5f);
        hud.sizeDelta = safe.rect.size / hs; hud.localScale = Vector3.one * hs;
        tagScale = hs > 1f ? 1.2f : 1f; tagLayer.localScale = Vector3.one * tagScale;   // world tags grow a little too (they position by screen point)
        UpdateJoystick();
        if (Game.I.Dev && Input.GetKeyDown(KeyCode.H)) canvas.enabled = !canvas.enabled;   // dev: clean frames for store art

        var g = Game.I;
        float udt = Time.unscaledDeltaTime;
        shownMoney = shownMoney + (g.Money - shownMoney) * (1f - Mathf.Exp(-udt * 10f));
        if (Math.Abs(g.Money - shownMoney) < 1) shownMoney = g.Money;
        moneyText.text = Kit.Money(shownMoney).Substring(1);
        double rate = g.IncomePerMin;
        rateText.text = rate >= 1 ? "+" + Kit.Money(rate) + " / MIN" : "SHIP BOXES TO EARN";
        moneyPunch = Mathf.MoveTowards(moneyPunch, 0, udt * 4f);
        wallet.localScale = Vector3.one * (1f + moneyPunch * 0.07f);
        walletIcon.localScale = Vector3.one * (1f + moneyPunch * 0.25f);

        depotText.text = g.DepotName;
        // narrow portrait screens: slide the depot panel right so it clears the wallet
        depotPanel.anchoredPosition = new Vector2(Mathf.Max(0, 640 - hud.sizeDelta.x * 0.5f), -72);
        expBar.Set(g.ExpansionProgress, udt);
        expText.text = "EXPANSION  " + g.PadsDone + " / " + g.PadsTotal;

        questCard.gameObject.SetActive(g.QuestVisible && !Blocking);
        if (g.QuestVisible)
        {
            if (g.QuestText != lastQuest) { lastQuest = g.QuestText; questText.text = lastQuest; FitWidth(questText, 32, 420); }   // "Ship 16 boxes · $40" has to stay on the 480 card
            questBar.Set(g.QuestProgress, udt);
            questCount.text = Mathf.RoundToInt(g.QuestProgress * 100) + "%";
            questPunch = Mathf.MoveTowards(questPunch, 0, udt * 3f);
            questCard.localScale = Vector3.one * (1f + questPunch * 0.08f);
        }
        float chipY = g.QuestVisible ? -320 : -214;
        powerChip.gameObject.SetActive(g.PowerLeft > 0);
        if (g.PowerLeft > 0) { powerText.text = "POWER PACK  " + Mathf.CeilToInt(g.PowerLeft) + "s"; powerChip.anchoredPosition = new Vector2(40 + 160, chipY); chipY -= 80; }
        peakChip.gameObject.SetActive(g.RushLeft > 0);
        if (g.RushLeft > 0) { peakText.text = "PEAK SEASON  " + Mathf.CeilToInt(g.RushLeft) + "s"; peakChip.anchoredPosition = new Vector2(40 + 160, chipY); peakChip.localScale = Vector3.one * (1f + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 0.04f); }

        // objective banner: slides up when there's something to do
        bool show = !string.IsNullOrEmpty(g.Hint) && modal == null;
        objShown = Mathf.MoveTowards(objShown, show ? 1 : 0, udt * 5f);
        objective.gameObject.SetActive(objShown > 0.01f);
        if (show && g.Hint != lastHint) { lastHint = g.Hint; objText.text = g.Hint; objective.localScale = Vector3.one * 1.06f; }
        objective.localScale = Vector3.Lerp(objective.localScale, Vector3.one, 1f - Mathf.Exp(-udt * 10f));
        float objY = Screen.width > Screen.height ? 120 : 250;
        objective.anchoredPosition = new Vector2(0, Mathf.Lerp(objY - 100, objY, Kit.EaseOutBack(objShown)));
        objCode.text = string.IsNullOrEmpty(g.HintCode) ? "GO" : g.HintCode;
        objChipImg.color = g.HintColor;
        float w = Mathf.Max(520, objText.preferredWidth + 200);
        objective.sizeDelta = new Vector2(w, 104);
        foreach (var gr in objective.GetComponentsInChildren<Graphic>()) gr.canvasRenderer.SetAlpha(objShown);

        foreach (var a in upgradeRefresh) a();
        RefreshDailyButtons();
        UpdateLevelButton(udt);
    }

    float tagScale = 1f;
    public void PunchMoney() => moneyPunch = 1f;
    public void PunchQuest() => questPunch = 1f;
    public static string Clock(float secs) { int s = Mathf.Max(0, Mathf.CeilToInt(secs)); return (s / 60) + ":" + (s % 60).ToString("00"); }

    // Screen x for something `half` pixels wide either side of x, moved in from a screen edge it would be cut by.
    // Anything at least a third on screen is brought fully in; past that the move runs back to nothing by the point
    // it would be wholly off screen, so what is out of view stays out of view and nothing pops.
    static float EdgeSlide(float x, float half)
    {
        float mid = Screen.width * 0.5f, lim = Mathf.Max(0f, mid - half);
        float d = Mathf.Abs(x - mid) - lim;
        if (d <= 0f) return x;
        float s = Mathf.Min(d, Mathf.Max(0f, (half * 2f - d) * 2f));
        return x > mid ? x - s : x + s;
    }

    const float CrewTagRange = 5f;   // crew name tags show within this many units of the player
    const float TagGap = 6f;         // breathing room between two stacked tags (reference pixels)
    static readonly Color TagNameCol = Kit.Hex("#ffe066");

    void LateUpdate()
    {
        TickFx();
        var cam = Game.I.Cam;
        var player = Game.I.Player ? Game.I.Player.transform : null;
        var boss = player ? player.position : Vector3.zero;
        bool blocked = Blocking;
        float sf = canvas.scaleFactor, udt = Time.unscaledDeltaTime, settle = Mathf.Exp(-udt * 10f);
        for (int i = tags.Count - 1; i >= 0; i--)
        {
            var t = tags[i];
            if (!t.Alive || !t.Follow) { if (t.Rt) Destroy(t.Rt.gameObject); tags.RemoveAt(i); continue; }
            var wp = t.Follow.position;
            bool mine = player && t.Follow == player;   // YOU and the carry chip
            bool want = t.Visible;
            if (t.Style == WorldTag.Kind.Name && !mine)
            {
                // a crew name is only worth reading when the boss is beside them (a little slack so it doesn't flicker)
                float dx = wp.x - boss.x, dz = wp.z - boss.z, r = t.Near ? CrewTagRange + 0.6f : CrewTagRange;
                t.Near = player && dx * dx + dz * dz <= r * r;
                want &= t.Near;
            }
            var sp = cam.WorldToScreenPoint(wp + t.Offset);
            // pops in and out over a tenth of a second; gone at once behind a menu or the camera
            if (sp.z <= 0 || blocked) t.Shown = 0f;
            else t.Shown = Mathf.MoveTowards(t.Shown, want ? 1f : 0f, udt / 0.1f);
            bool on = t.On = t.Shown > 0f;
            if (t.Rt.gameObject.activeSelf != on) t.Rt.gameObject.SetActive(on);
            if (!on) { t.Lift = 0f; continue; }
            bool hasTitle = t.Title.gameObject.activeSelf;
            bool bar = t.Style == WorldTag.Kind.Pad && t.Progress >= 0;
            float scale;
            switch (t.Style)
            {
                case WorldTag.Kind.Name:
                    scale = 0.6f; t.Value.color = TagNameCol; t.Rim.color = new Color(1, 1, 1, 0.12f); break;
                case WorldTag.Kind.Carry:
                    scale = 0.62f; t.Value.color = t.Value.text == "MAX" ? Color.Lerp(Orange, Color.white, Mathf.PingPong(Time.time * 3f, 1f) * 0.5f) : Color.white;
                    t.Rim.color = t.Value.text == "MAX" ? Kit.A(Orange, 0.9f) : new Color(1, 1, 1, 0.15f); break;
                case WorldTag.Kind.Pad:
                    scale = 0.82f; t.Value.color = Gold; t.Title.color = Color.white; t.Rim.color = Kit.A(Gold, 0.55f); break;
                default:
                    scale = 0.8f; break;
            }
            t.Rt.localScale = Vector3.one * (scale * Mathf.Lerp(0.6f, 1f, t.Shown));
            t.FillBg.gameObject.SetActive(bar);
            float wv = Mathf.Max(t.Value.preferredWidth, hasTitle ? t.Title.preferredWidth : 0) + (t.IconImg && t.IconImg.gameObject.activeSelf ? 110 : 54);
            float h = hasTitle ? (bar ? 104 : 92) : 66;
            t.Rt.sizeDelta = new Vector2(Mathf.Max(wv, t.Style == WorldTag.Kind.Pad ? 200 : 90), h);
            t.Title.rectTransform.anchoredPosition = new Vector2(0, bar ? 28 : 20);
            t.Value.rectTransform.anchoredPosition = new Vector2(0, hasTitle ? (bar ? -6 : -12) : 0);
            if (bar) { t.FillBg.rectTransform.sizeDelta = new Vector2(t.Rt.sizeDelta.x - 40, 8); t.Fill.rectTransform.sizeDelta = new Vector2((t.Rt.sizeDelta.x - 40) * Mathf.Clamp01(t.Progress), 8); }
            // this frame's box on screen (at full size, so a tag popping in already has its place)
            float k = scale * tagScale * sf;
            t.Hw = t.Rt.sizeDelta.x * 0.5f * k; t.Hh = h * 0.5f * k;
            t.Sx = Mathf.Clamp(sp.x, t.Hw + 8f, Screen.width - t.Hw - 8f);
            // start from last frame's lift, easing back down: a raised tag sinks home smoothly once its neighbour has gone
            t.Ny = sp.y; t.Sy = sp.y + t.Lift * settle;
            t.Rank = mine ? 2 : t.Style == WorldTag.Kind.Pad ? 1 : 0;
        }

        // Push-apart: no two visible tags may overlap. Every pair is checked (a dozen tags at most) and the lower-ranked
        // one is lifted clear above the other; equals lift whichever is already higher. Within a frame tags only ever
        // move up, so a stack settles in a pass or two and can never see-saw; because each frame starts from the last
        // one's lift, two tags that cross keep their order instead of swapping with a jump. Nothing is allocated.
        int n = tags.Count;
        float gap = TagGap * sf;
        for (int pass = 0; pass < 6; pass++)
        {
            bool moved = false;
            for (int i = 0; i < n; i++)
            {
                var a = tags[i];
                if (!a.On) continue;
                for (int j = i + 1; j < n; j++)
                {
                    var b = tags[j];
                    if (!b.On || (a.Rank == 2 && b.Rank == 2)) continue;   // YOU and the carry chip are stacked by their offsets
                    if (Mathf.Abs(a.Sx - b.Sx) >= a.Hw + b.Hw) continue;
                    float clear = a.Hh + b.Hh + gap;
                    if (Mathf.Abs(a.Sy - b.Sy) >= clear) continue;
                    bool liftA = a.Rank != b.Rank ? a.Rank < b.Rank : a.Sy >= b.Sy;
                    if (liftA) a.Sy = b.Sy + clear; else b.Sy = a.Sy + clear;
                    moved = true;
                }
            }
            if (!moved) break;
        }
        for (int i = 0; i < n; i++)
        {
            var t = tags[i];
            if (!t.On) continue;
            if (t.Sy > Screen.height - t.Hh) t.Sy = Mathf.Max(t.Ny, Screen.height - t.Hh);   // a stack of tags never pushes one off the top
            t.Lift = t.Sy - t.Ny;
            t.Rt.position = new Vector3(t.Sx, t.Sy, 0f);
        }

        // objective arrow: bob over the target, or ride the screen edge pointing at it with the distance
        var target = Game.I.ArrowTarget;
        arrowRt.gameObject.SetActive(target.HasValue && !Blocking);
        if (target.HasValue)
        {
            var sp = cam.WorldToScreenPoint(target.Value + Vector3.up * 1.6f);
            var rect = new Rect(90, 90, Screen.width - 180, Screen.height - 280);
            bool inside = sp.z > 0 && rect.Contains(sp);
            float pulse = 1f + Mathf.Sin(Time.time * 6f) * 0.08f;
            arrowRt.localScale = Vector3.one * pulse;
            if (inside)
            {
                arrowRt.position = sp + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 5f)) * 30f * canvas.scaleFactor);
                arrowImg.rectTransform.localRotation = Quaternion.identity;
                arrowDist.text = "";
            }
            else
            {
                var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
                var d = ((Vector2)sp - c) * (sp.z < 0 ? -1 : 1);
                float s = Mathf.Min(rect.width / 2f / Mathf.Abs(d.x + 0.001f), rect.height / 2f / Mathf.Abs(d.y + 0.001f));
                arrowRt.position = c + d * Mathf.Min(s, 1f);
                arrowImg.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + 90f);
                var pp = Game.I.Player.transform.position; pp.y = 0; var tt = target.Value; tt.y = 0;
                arrowDist.text = Mathf.RoundToInt(Vector3.Distance(pp, tt)) + "m";
            }
        }
    }

    void UpdateJoystick()
    {
        Vector2? pos = null;
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (joyId == -99 && t.phase == TouchPhase.Began && !OverUI(t.fingerId)) { joyId = t.fingerId; joyOrigin = t.position; joyMouse = false; }
                if (t.fingerId == joyId)
                {
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) joyId = -99;
                    else pos = t.position;
                }
            }
        }
        else
        {
            if (Input.GetMouseButtonDown(0) && !OverUI(-1)) { joyId = -1; joyOrigin = Input.mousePosition; joyMouse = true; }
            if (joyMouse && joyId == -1)
            {
                if (Input.GetMouseButton(0)) pos = Input.mousePosition;
                else joyId = -99;
            }
        }

        if (pos.HasValue && !Blocking)
        {
            float r = JoyRadius * canvas.scaleFactor;
            var d = pos.Value - joyOrigin;
            if (d.magnitude > r) { joyOrigin += d.normalized * (d.magnitude - r); d = pos.Value - joyOrigin; }
            Joy = d / r;
            joyBase.gameObject.SetActive(true);
            joyBase.position = joyOrigin;
            joyKnob.anchoredPosition = d / canvas.scaleFactor;
        }
        else
        {
            Joy = Vector2.zero;
            joyBase.gameObject.SetActive(false);
            if (!pos.HasValue) joyId = -99;
        }
    }

    static bool OverUI(int id)
    {
        if (!EventSystem.current) return false;
        return id < 0 ? EventSystem.current.IsPointerOverGameObject() : EventSystem.current.IsPointerOverGameObject(id);
    }
}
