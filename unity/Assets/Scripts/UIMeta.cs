using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The LEVEL button in the HUD's right-hand column and the screen behind it, with its four tabs: ROAD, SKILLS, TROPHIES
// and WEEKLY. The numbers and rules live in Meta.cs, the cash in GameLevels.cs.
public partial class UI
{
    // ================================================================ the button
    RectTransform levelBtn, levelBadge, levelXp;
    Text levelNum, levelCount;
    float levelT, levelPunch, levelShown; int levelRev = -1;
    // it joins the HUD a little after DAILY, with the first rewards already behind it
    public bool LevelOpen => Game.I.DailyHubOpen && Meta.Level >= 3;
    public bool Celebrating => celebrating;
    public void PunchLevel() => levelPunch = 1f;

    void BuildLevelButton()
    {
        levelBtn = (RectTransform)Button(hud, "LEVEL", new Vector2(1, 1), new Vector2(-92, -336), new Vector2(124, 112), Kit.A(Panel, 0.95f), Color.white, () => OpenProgress(-1), out var t).transform;
        t.fontSize = 26; t.rectTransform.anchoredPosition = new Vector2(0, -24);
        Img(levelBtn, MetaArt.Star, new Vector2(.5f, .5f), new Vector2(0, 20), new Vector2(66, 66)).color = Gold;
        levelNum = Txt(levelBtn, "", 26, new Vector2(.5f, .5f), new Vector2(0, 18), Ink, TextAnchor.MiddleCenter, 66);
        levelXp = Bar(levelBtn, new Vector2(.5f, 0), new Vector2(0, 13), new Vector2(96, 10), Gold);
        levelBadge = CountBadge(levelBtn, out levelCount);
        levelBtn.gameObject.SetActive(false);
    }

    RectTransform CountBadge(RectTransform on, out Text count)
    {
        var b = Img(on, HudArt.Disc, new Vector2(1, 1), new Vector2(-8, -14), new Vector2(48, 48)); b.color = Kit.Hex("#ff3b4e");
        count = Txt(b.transform, "", 28, new Vector2(.5f, .5f), Vector2.zero, Color.white, TextAnchor.MiddleCenter, 48);
        return b.rectTransform;
    }

    void UpdateLevelButton(float udt)
    {
        // counting what waits runs a few times a second, or at once after a claim
        levelT -= udt;
        bool count = levelT <= 0 || progress && levelRev != Meta.Rev;
        if (levelT <= 0) { levelT = 0.4f; Meta.Announce(0.4f); }
        if (count)
        {
            levelRev = Meta.Rev;
            if (progress) RefreshProgress();
        }
        bool up = LevelOpen && !Blocking;
        if (levelBtn.gameObject.activeSelf != up) { levelBtn.gameObject.SetActive(up); count |= up; }
        if (!up) return;
        if (count)
        {
            string l = Meta.Level.ToString(); if (levelNum.text != l) levelNum.text = l;
            levelXp.sizeDelta = new Vector2(96 * Mathf.Max(0.09f, Meta.LevelProgress), 10);
            int n = Meta.Waiting + (Meta.AnyToLearn ? 1 : 0);
            levelBadge.gameObject.SetActive(n > 0); levelCount.text = n > 99 ? "99" : n.ToString();
        }
        if (levelShown >= 1f && levelPunch <= 0f) return;
        levelShown = Mathf.MoveTowards(levelShown, 1f, udt * 3f); levelPunch = Mathf.MoveTowards(levelPunch, 0f, udt * 1.6f);
        levelBtn.localScale = Vector3.one * (Kit.EaseOutBack(levelShown) * (1f + Mathf.Sin(levelPunch * Mathf.PI) * 0.2f));
    }

    // ================================================================ the screen
    RectTransform progress, progBody, progFoot, progXp;
    Text progTitle, progXpText, progPay;
    readonly Button[] progTabs = new Button[4];
    readonly RectTransform[] progBadges = new RectTransform[4]; readonly Text[] progCounts = new Text[4];
    static readonly string[] ProgNames = { "ROAD", "SKILLS", "TROPHIES", "WEEKLY" };
    static readonly Color Go = Kit.Hex("#35C46A"), Row = Kit.Hex("#141e36"), RowHigh = Kit.Hex("#1f3358");
    int progTab, progSkill;
    double progCash, progWeek;   // the cash a level and a weekly goal pay, fixed while the card is open: what it shows is what it pays
    float progH;                 // height left for the tab's body
    Action progBind;             // refreshes what the open tab shows
    string progNote;             // what the last claim paid

    static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    static Text Left(Text t) { t.alignment = TextAnchor.MiddleLeft; t.rectTransform.pivot = new Vector2(0, .5f); return t; }

    void Tab(Button b, bool on)
    {
        var imgs = b.GetComponentsInChildren<Image>();
        imgs[1].color = on ? Gold : new Color(1, 1, 1, 0.1f);
        imgs[2].enabled = on;
        b.GetComponentInChildren<Text>().color = on ? Ink : Kit.A(Color.white, 0.8f);
    }

    public void OpenProgress(int tab)
    {
        if (tab < 0) tab = Meta.RoadWaiting > 0 ? 0 : Meta.AnyToLearn ? 1 : Meta.TrophiesWaiting > 0 ? 2 : Meta.WeeklyWaiting > 0 ? 3 : 0;
        float h = Mathf.Min(1620f, safe.rect.height - 130f);
        var card = Modal(h);
        modalBack = CloseModal;
        progress = card; progNote = null; progCash = Game.I.LevelCash; progWeek = Game.I.WeeklyCash;
        Meta.D.seen = true;
        // title, the pay rises won so far, and XP
        progPay = Left(Txt(card, "", 30, new Vector2(0, 1), new Vector2(44, -78), Green, TextAnchor.MiddleLeft, 200));
        progTitle = Txt(card, "", 58, new Vector2(.5f, 1), new Vector2(10, -78), Color.white, TextAnchor.MiddleCenter, 460); Shadow(progTitle, 3);
        Button(card, "X", new Vector2(1, 1), new Vector2(-70, -74), new Vector2(84, 84), new Color(1, 1, 1, 0.1f), Color.white, CloseModal, out _);
        progXp = Bar(card, new Vector2(.5f, 1), new Vector2(0, -152), new Vector2(860, 28), Gold);
        progXpText = Txt(card, "", 26, new Vector2(.5f, 1), new Vector2(0, -188), Soft, TextAnchor.MiddleCenter, 860);
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            progTabs[i] = Button(card, ProgNames[i], new Vector2(.5f, 1), new Vector2((i - 1.5f) * 219, -264), new Vector2(207, 88), Gold, Ink, () => { progNote = null; ShowTab(k); }, out var tt);
            tt.fontSize = 32;
            progBadges[i] = CountBadge((RectTransform)progTabs[i].transform, out progCounts[i]);
        }
        progH = h - 330;
        progBody = Rect("body", card, new Vector2(.5f, 1), new Vector2(0, -320 - progH * 0.5f), new Vector2(884, progH));
        ShowTab(tab);
        WebBridge.Event("open_progress", tab);
    }

    void ShowTab(int tab)
    {
        progTab = tab;
        for (int i = 0; i < 4; i++) Tab(progTabs[i], i == tab);
        for (int i = progBody.childCount - 1; i >= 0; i--) { var c = progBody.GetChild(i).gameObject; c.SetActive(false); Destroy(c); }
        progFoot = null; progBind = null;
        switch (tab) { case 0: BuildRoad(); break; case 1: BuildSkills(); break; case 2: BuildTrophies(); break; default: BuildWeekly(); break; }
        RefreshProgress();
    }

    void RefreshProgress()
    {
        progTitle.text = "DEPOT LEVEL " + Meta.Level;
        int rise = Meta.RaisesPct + Meta.MedalsPct;
        progPay.text = rise > 0 ? "+" + rise + "% PAY" : "";
        double a = Meta.XpFor(Meta.Level), b = Meta.XpFor(Meta.Level + 1);
        progXp.sizeDelta = new Vector2(860 * Meta.LevelProgress, 28);
        progXpText.text = Meta.Num(Meta.D.xp - a) + " / " + Meta.Num(b - a) + " XP TO LEVEL " + (Meta.Level + 1);
        for (int i = 0; i < 4; i++)
        {
            int n = i == 0 ? Meta.RoadWaiting : i == 1 ? (Meta.AnyToLearn ? Meta.Points : 0) : i == 2 ? Meta.TrophiesWaiting : Meta.WeeklyWaiting;
            progBadges[i].gameObject.SetActive(n > 0); progCounts[i].text = n > 99 ? "99" : n.ToString();
        }
        progBind?.Invoke();
    }

    // a flat bar: cheap enough for a list of them. Returns the fill; its width is the value.
    RectTransform Bar(Transform p, Vector2 anchor, Vector2 pos, Vector2 size, Color c)
    {
        var bg = Img(p, HudArt.Round, anchor, pos, size); bg.type = Image.Type.Sliced; bg.preserveAspect = false; bg.pixelsPerUnitMultiplier = 1.2f; bg.color = new Color(0, 0, 0, 0.4f);
        var clip = Rect("clip", bg.transform, new Vector2(0, .5f), Vector2.zero, new Vector2(0, size.y)); clip.pivot = new Vector2(0, .5f);
        clip.gameObject.AddComponent<RectMask2D>();
        var f = Img(clip, HudArt.FillRound, new Vector2(0, .5f), Vector2.zero, size); f.type = Image.Type.Sliced; f.preserveAspect = false; f.pixelsPerUnitMultiplier = 1.2f; f.color = c; f.rectTransform.pivot = new Vector2(0, .5f);
        return clip;
    }

    // the line under a list: a claim-all button when several rewards wait, else a note
    void Foot(int waiting, string idle, Action claimAll)
    {
        if (!progFoot) { progFoot = Rect("foot", progBody, new Vector2(.5f, 0), new Vector2(0, 74), new Vector2(884, 120)); progFoot.name = "x"; }
        string want = waiting > 1 ? "claim" + waiting : "note" + (progNote ?? idle);
        if (progFoot.name == want) return;
        progFoot.name = want;
        for (int i = progFoot.childCount - 1; i >= 0; i--) Destroy(progFoot.GetChild(i).gameObject);
        if (waiting > 1) { Button(progFoot, "CLAIM ALL " + waiting, new Vector2(.5f, .5f), new Vector2(0, 4), new Vector2(620, 108), Kit.Hex("#35C46A"), Color.white, claimAll, out _); return; }
        Txt(progFoot, progNote ?? idle, 30, new Vector2(.5f, .5f), Vector2.zero, progNote != null ? Green : Soft, TextAnchor.MiddleCenter, 860);
    }

    void Claimed(string note) { progNote = note; RefreshProgress(); }

    // A scrolling list that only builds the rows on screen and re-uses them. Drag, flick or mouse wheel.
    class VList
    {
        public RectTransform content; public ScrollRect scroll;
        readonly List<(RectTransform rt, Action<int> bind)> rows = new List<(RectTransform, Action<int>)>();
        readonly List<int> at = new List<int>();
        readonly float rowH, viewH; readonly int count;
        public VList(UI ui, RectTransform parent, float w, float top, float viewH, float rowH, int count, Func<RectTransform, Action<int>> make)
        {
            this.rowH = rowH; this.viewH = viewH; this.count = count;
            content = ui.Scroller(parent, w, top, viewH, count * rowH, out scroll);
            int n = Mathf.Min(count, Mathf.CeilToInt(viewH / rowH) + 1);
            for (int i = 0; i < n; i++)
            {
                var rt = ui.Rect("row", content, new Vector2(.5f, 1), Vector2.zero, new Vector2(w, rowH));
                rows.Add((rt, make(rt))); at.Add(-1);
            }
            scroll.onValueChanged.AddListener(_ => Place(false));
        }
        public void ScrollTo(int row, float above = 1f) { content.anchoredPosition = new Vector2(0, Mathf.Clamp((row - above) * rowH, 0, Mathf.Max(0, count * rowH - viewH))); Place(true); }
        public void Place(bool all)
        {
            if (rows.Count == 0) return;
            int first = Mathf.Clamp(Mathf.FloorToInt(content.anchoredPosition.y / rowH), 0, Mathf.Max(0, count - rows.Count));
            for (int i = first; i < first + rows.Count; i++)
            {
                int slot = i % rows.Count;   // a row keeps its item while it stays on screen
                if (at[slot] == i && !all) continue;
                at[slot] = i;
                rows[slot].rt.anchoredPosition = new Vector2(0, -(i + 0.5f) * rowH);
                rows[slot].bind(i);
            }
        }
    }

    RectTransform Scroller(RectTransform parent, float w, float top, float viewH, float contentH, out ScrollRect scroll)
    {
        var view = Rect("view", parent, new Vector2(.5f, 1), new Vector2(0, -top - viewH * 0.5f), new Vector2(w, viewH));
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);   // catches drags between the rows
        var content = Rect("content", view, new Vector2(.5f, 1), Vector2.zero, new Vector2(w, contentH)); content.pivot = new Vector2(.5f, 1);
        scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content; scroll.viewport = view; scroll.horizontal = false; scroll.scrollSensitivity = 60f; scroll.decelerationRate = 0.12f;
        scroll.movementType = contentH > viewH ? ScrollRect.MovementType.Elastic : ScrollRect.MovementType.Clamped;
        return content;
    }

    // ---------------- ROAD ----------------
    void BuildRoad()
    {
        int last = Mathf.Max(Meta.TopLevel, Meta.Level + 5);
        var list = new VList(this, progBody, 884, 0, progH - 160, 150, last - 1, row =>
        {
            var line = Img(row, null, new Vector2(0, .5f), new Vector2(66, 0), new Vector2(12, 150)); line.preserveAspect = false;
            var rim = Img(row, HudArt.Disc, new Vector2(0, .5f), new Vector2(66, 0), new Vector2(108, 108));
            var disc = Img(row, HudArt.Disc, new Vector2(0, .5f), new Vector2(66, 0), new Vector2(92, 92));
            var num = Txt(row, "", 40, new Vector2(0, .5f), new Vector2(66, 0), Color.white, TextAnchor.MiddleCenter, 92);
            var box = PanelBox(row, new Vector2(1, .5f), new Vector2(-374, 0), new Vector2(740, 128), Color.white, 0.9f);
            var parts = box.GetComponentsInChildren<Image>();
            var tile = Img(box, HudArt.Round, new Vector2(0, .5f), new Vector2(74, 0), new Vector2(96, 96)); tile.type = Image.Type.Sliced; tile.color = new Color(1, 1, 1, 0.09f);
            var icon = Img(tile.transform, null, new Vector2(.5f, .5f), Vector2.zero, new Vector2(66, 66));
            var name = Left(Txt(box, "", 34, new Vector2(0, .5f), new Vector2(144, 22), Color.white, TextAnchor.MiddleLeft, 400));
            var sub = Left(Txt(box, "", 28, new Vector2(0, .5f), new Vector2(144, -24), Soft, TextAnchor.MiddleLeft, 380));
            int at = 0;
            Button claim = null;
            claim = Button(box, "CLAIM", new Vector2(1, .5f), new Vector2(-112, 2), new Vector2(188, 88), Go, Color.white, () => ClaimRoad(at, claim.transform.position), out var ct); ct.fontSize = 36;
            var state = Img(box, null, new Vector2(1, .5f), new Vector2(-64, 0), new Vector2(50, 50));
            return i =>
            {
                int l = at = i + 2;
                bool reached = l <= Meta.Level, got = l <= Meta.D.road, wait = reached && !got, raise = Meta.RoadRaise(l), point = Meta.RoadPoint(l);
                line.color = reached ? Go : new Color(1, 1, 1, 0.14f);
                rim.color = l == Meta.Level ? Color.white : new Color(0, 0, 0, 0);
                disc.color = got ? Go : reached ? Gold : Kit.Hex("#2b3a5e");
                num.text = l.ToString(); num.color = wait ? Ink : Color.white;
                parts[1].color = raise ? RowHigh : Row;
                parts[2].color = wait ? Gold : raise ? Kit.A(Green, 0.7f) : new Color(1, 1, 1, 0.2f);
                icon.sprite = raise ? MetaArt.Rise : point ? MetaArt.Star : Kit.CashSprite;
                icon.color = raise ? Green : point ? Cyan : Color.white;
                name.text = raise ? "+" + Meta.RaisePct + "% PAY FOR GOOD" : point ? "SKILL POINT" : "CASH";
                // the exact amount is on every reward that can be claimed; the ones ahead grow with the depot
                sub.text = got ? "CLAIMED" : wait ? "+ " + Kit.Money(progCash) : raise || point ? "+ CASH" : "AT LEVEL " + l;
                sub.color = wait ? Green : Soft;
                name.color = new Color(1, 1, 1, got ? 0.6f : 1f);
                claim.gameObject.SetActive(wait);
                state.gameObject.SetActive(!wait);
                state.sprite = got ? MetaArt.Check : MetaArt.Lock; state.color = got ? Green : new Color(1, 1, 1, 0.28f);
            };
        });
        list.ScrollTo((Meta.RoadWaiting > 0 ? Meta.D.road + 1 : Meta.Level + 1) - 2);
        progBind = () =>
        {
            list.Place(true);
            int next = Meta.NextRaise(Meta.Level);
            Foot(Meta.RoadWaiting, next > 0 ? "NEXT PAY RISE AT LEVEL " + next : "EVERY LEVEL PAYS CASH", () => ClaimRoad(Meta.Level, progFoot.position));
        };
    }

    void ClaimRoad(int upTo, Vector3 from)
    {
        int points = Meta.PointsEarned, rise = Meta.RaisesPct, n = 0;
        PayWithBills(from, 8, () => n = Game.I.ClaimLevels(upTo, progCash));
        if (n == 0) return;
        points = Meta.PointsEarned - points; rise = Meta.RaisesPct - rise;
        string s = "+" + Kit.Money(progCash * n);
        if (points > 0) s += "  ·  +" + points + (points == 1 ? " SKILL POINT" : " SKILL POINTS");
        if (rise > 0) s += "  ·  +" + rise + "% PAY";
        Claimed(s);
    }

    // ---------------- SKILLS ----------------
    void BuildSkills()
    {
        const float DetailH = 220, NodeH = 196, ColW = 296;
        var points = Txt(progBody, "", 34, new Vector2(.5f, 1), new Vector2(0, -28), Gold, TextAnchor.MiddleCenter, 860);
        for (int c = 0; c < 3; c++) Txt(progBody, Meta.Branches[c], 28, new Vector2(.5f, 1), new Vector2((c - 1) * ColW, -80), Soft, TextAnchor.MiddleCenter, ColW);
        float top = 104, view = progH - top - DetailH - 40;
        var content = Scroller(progBody, 884, top, view, NodeH * 4, out _);
        var binds = new List<Action>();
        for (int i = 0; i < Meta.Perks.Length; i++)
        {
            int k = i; var p = Meta.Perks[i];
            var pos = new Vector2((p.col - 1) * ColW, -(p.row + 0.5f) * NodeH);
            Image link = null;
            if (p.row > 0) { link = Img(content, null, new Vector2(.5f, 1), pos + new Vector2(0, NodeH * 0.5f), new Vector2(12, 40)); link.preserveAspect = false; }
            var b = Button(content, "", new Vector2(.5f, 1), pos, new Vector2(276, 160), Row, Color.white, () => { progSkill = k; progBind(); }, out var nm);
            var img = (Image)b.targetGraphic;
            var rim = Sliced(b.transform, HudArt.Rim, Color.white);
            nm.text = p.name; nm.fontSize = 29; nm.rectTransform.anchoredPosition = new Vector2(0, 44);
            var val = Txt(b.transform, "", 32, new Vector2(.5f, .5f), Vector2.zero, Green, TextAnchor.MiddleCenter, 270);
            var pips = new Image[p.max];
            for (int j = 0; j < p.max; j++) pips[j] = Img(b.transform, HudArt.Disc, new Vector2(.5f, .5f), new Vector2((j - (p.max - 1) * 0.5f) * 34, -46), new Vector2(26, 26));
            binds.Add(() =>
            {
                int r = Meta.Rank(k); bool open = Meta.PerkOpen(k), can = Meta.CanLearn(k), sel = progSkill == k;
                img.color = sel ? Kit.Hex("#2f5796") : open ? RowHigh : Kit.Hex("#111a2e");
                rim.color = sel ? Color.white : can ? Gold : new Color(1, 1, 1, 0.12f);
                nm.color = open ? Color.white : new Color(1, 1, 1, 0.5f);
                val.text = r > 0 ? p.effect(r) : open ? "NOT LEARNED" : "LOCKED"; val.fontSize = r > 0 ? 32 : 25; val.color = r > 0 ? Green : new Color(1, 1, 1, 0.5f);
                for (int j = 0; j < pips.Length; j++) pips[j].color = j < r ? Gold : new Color(1, 1, 1, open ? 0.2f : 0.1f);
                if (link) link.color = open ? Gold : new Color(1, 1, 1, 0.14f);
            });
        }
        // the picked skill, with its numbers now and next, and the button that spends the point
        var det = PanelBox(progBody, new Vector2(.5f, 0), new Vector2(0, DetailH * 0.5f + 20), new Vector2(876, DetailH), Kit.A(Cyan, 0.6f), 1f, Row);
        var dn = Left(Txt(det, "", 44, new Vector2(0, 1), new Vector2(34, -46), Color.white, TextAnchor.MiddleLeft, 520)); Shadow(dn, 2);
        var dd = Left(Txt(det, "", 28, new Vector2(0, 1), new Vector2(34, -98), Soft, TextAnchor.MiddleLeft, 540));
        var now = Left(Txt(det, "", 32, new Vector2(0, 1), new Vector2(34, -160), Green, TextAnchor.MiddleLeft, 560));
        var learn = Button(det, "LEARN", new Vector2(1, .5f), new Vector2(-134, 4), new Vector2(228, 130), Go, Color.white, () =>
        {
            if (!Meta.Learn(progSkill)) { Sfx.I.Deny(); return; }
            Sfx.I.LevelUp(); Haptic.Medium(); RefreshProgress();
        }, out var lt);
        lt.fontSize = 42;
        var cost = Txt(learn.transform, "", 25, new Vector2(.5f, .5f), new Vector2(0, -34), Kit.A(Color.white, 0.85f), TextAnchor.MiddleCenter, 228);
        progBind = () =>
        {
            int left = Meta.Points;
            points.text = left > 0 ? left + (left == 1 ? " SKILL POINT" : " SKILL POINTS") + " TO SPEND" : "CLAIM LEVELS ON THE ROAD FOR SKILL POINTS";
            points.color = left > 0 ? Gold : Soft; points.fontSize = left > 0 ? 34 : 28;
            foreach (var b in binds) b();
            var p = Meta.Perks[progSkill]; int r = Meta.Rank(progSkill);
            bool open = Meta.PerkOpen(progSkill), max = r >= p.max, can = Meta.CanLearn(progSkill);
            dn.text = p.name; dd.text = open ? p.desc : "Learn " + Above(p) + " first"; FitWidth(dd, 28, 570);
            now.text = max ? "NOW " + p.effect(r) : r > 0 ? "NOW " + p.effect(r) + "   NEXT " + p.effect(r + 1) : "NEXT " + p.effect(1); FitWidth(now, 32, 570);
            lt.text = max ? "MAX" : open ? "LEARN" : "LOCKED"; cost.text = max || !open ? "" : "1 POINT";
            lt.rectTransform.anchoredPosition = new Vector2(0, max || !open ? 0 : 14);
            ((Image)learn.targetGraphic).color = can ? Go : new Color(1, 1, 1, 0.1f);
            lt.color = can ? Color.white : new Color(1, 1, 1, 0.5f);
        };
        string Above(Meta.Perk p) { foreach (var q in Meta.Perks) if (q.col == p.col && q.row == p.row - 1) return q.name; return ""; }
    }

    // ---------------- TROPHIES ----------------
    static readonly Color[] MedalColors = { Kit.Hex("#e0915a"), Kit.Hex("#cfd6e4"), Kit.Hex("#ffc93c") };
    void BuildTrophies()
    {
        // the ones to claim first; the order then holds while the tab is open
        var order = new List<int>(); int n = Meta.Trophies.Length;
        for (int i = 0; i < n; i++) if (Meta.TierReached(i) > Meta.TierClaimed(i)) order.Add(i);
        for (int i = 0; i < n; i++) if (!order.Contains(i) && Meta.TierClaimed(i) < 3) order.Add(i);
        for (int i = 0; i < n; i++) if (!order.Contains(i)) order.Add(i);
        var list = new VList(this, progBody, 884, 0, progH - 160, 166, n, row =>
        {
            var box = PanelBox(row, new Vector2(.5f, .5f), Vector2.zero, new Vector2(870, 146), Color.white, 1f, Row);
            var rim = box.GetComponentsInChildren<Image>()[2];
            var cup = Img(box, MetaArt.Cup, new Vector2(0, .5f), new Vector2(76, 12), new Vector2(92, 92));
            var tiers = new Image[3];
            for (int t = 0; t < 3; t++) tiers[t] = Img(box, HudArt.Disc, new Vector2(0, .5f), new Vector2(76 + (t - 1) * 28, -48), new Vector2(20, 20));
            var name = Left(Txt(box, "", 34, new Vector2(0, .5f), new Vector2(148, 42), Color.white, TextAnchor.MiddleLeft, 480));
            var text = Left(Txt(box, "", 27, new Vector2(0, .5f), new Vector2(148, 2), Soft, TextAnchor.MiddleLeft, 500));
            var bar = Bar(box, new Vector2(0, .5f), new Vector2(148 + 150, -42), new Vector2(300, 20), Gold);
            var count = Left(Txt(box, "", 25, new Vector2(0, .5f), new Vector2(462, -42), Soft, TextAnchor.MiddleLeft, 220));
            var check = Img(box, MetaArt.Check, new Vector2(1, .5f), new Vector2(-104, 0), new Vector2(50, 50)); check.color = Green;
            var pay = Txt(box, "", 32, new Vector2(1, .5f), new Vector2(-104, 0), Color.white, TextAnchor.MiddleCenter, 176); pay.lineSpacing = 0.85f;
            int at = 0;
            var claim = Button(box, "", new Vector2(1, .5f), new Vector2(-104, 2), new Vector2(176, 100), Go, Color.white, () => { int c = Meta.ClaimTrophy(at); if (c > 0) { Game.I.MedalFeel(); Claimed("+" + c + "% PAY FOR GOOD"); } }, out var ct);
            ct.fontSize = 32; ct.lineSpacing = 0.85f;
            return i =>
            {
                at = order[i]; var t = Meta.Trophies[at];
                int got = Meta.TierClaimed(at), hit = Meta.TierReached(at); bool wait = hit > got, done = got >= 3;
                int show = wait ? hit - 1 : Mathf.Min(got, 2);    // the tier this row is about
                double goal = t.goals[show], v = Math.Min(t.value(), goal);
                string F(double x) => t.money ? Kit.Money(x) : Meta.Num(x);
                rim.color = wait ? Gold : new Color(1, 1, 1, 0.2f);
                cup.color = hit > 0 ? MedalColors[hit - 1] : new Color(1, 1, 1, 0.16f);
                for (int k = 0; k < 3; k++) tiers[k].color = k < hit ? MedalColors[k] : new Color(1, 1, 1, 0.16f);
                name.text = t.name; text.text = Meta.TrophyText(at, show); FitWidth(text, 27, 510);
                bar.sizeDelta = new Vector2(300 * (float)(v / goal), 20);
                count.text = F(v) + " / " + F(goal); FitWidth(count, 25, 200, 20);
                claim.gameObject.SetActive(wait); check.gameObject.SetActive(!wait && done); pay.gameObject.SetActive(!wait && !done);
                string worth = "+" + Meta.TrophyPct(at) + "% PAY";
                if (wait) ct.text = "CLAIM\n" + worth; else pay.text = worth;
            };
        });
        list.ScrollTo(0);
        progBind = () => { list.Place(true); Foot(Meta.TrophiesWaiting, Meta.TiersClaimed + " OF " + n * 3 + " MEDALS WON", () => { int c = Meta.ClaimAllTrophies(); Game.I.MedalFeel(); Claimed("+" + c + "% PAY FOR GOOD"); }); };
    }

    // ---------------- WEEKLY ----------------
    void BuildWeekly()
    {
        var set = Meta.ThisWeek;
        if (set == null) return;
        Txt(progBody, "THREE BIG GOALS A WEEK", 38, new Vector2(.5f, 1), new Vector2(0, -44), Color.white);
        Txt(progBody, "New ones every Monday. Miss one? No harm done.", 28, new Vector2(.5f, 1), new Vector2(0, -94), Soft, TextAnchor.MiddleCenter, 860);
        var binds = new List<Action>();
        string cash = "+" + Kit.Money(progWeek);
        for (int i = 0; i < set.kind.Count; i++)
        {
            int k = i;
            var box = PanelBox(progBody, new Vector2(.5f, 1), new Vector2(0, -240 - i * 216), new Vector2(870, 192), Color.white, 1f, Row);
            var rim = box.GetComponentsInChildren<Image>()[2];
            var what = Left(Txt(box, Meta.WeekText(set, i), 40, new Vector2(0, .5f), new Vector2(40, 48), Color.white, TextAnchor.MiddleLeft, 600)); FitWidth(what, 40, 570);
            var bar = Bar(box, new Vector2(0, .5f), new Vector2(40 + 270, -8), new Vector2(540, 28), Gold);
            var count = Left(Txt(box, "", 28, new Vector2(0, .5f), new Vector2(40, -56), Soft, TextAnchor.MiddleLeft, 400));
            var check = Img(box, MetaArt.Check, new Vector2(1, .5f), new Vector2(-130, 0), new Vector2(60, 60)); check.color = Green;
            var pay = Txt(box, cash, 42, new Vector2(1, .5f), new Vector2(-130, 0), Gold, TextAnchor.MiddleCenter, 220); FitWidth(pay, 42, 210);
            Button claim = null;
            claim = Button(box, "CLAIM\n" + cash, new Vector2(1, .5f), new Vector2(-130, 2), new Vector2(210, 126), Go, Color.white, () =>
            {
                bool ok = false;
                PayWithBills(claim.transform.position, 10, () => ok = Game.I.ClaimWeekly(set, k, progWeek));
                if (ok) Claimed(cash + "  ·  +" + Meta.XpWeekly + " XP");
            }, out var ct);
            ct.fontSize = 38; ct.lineSpacing = 0.85f;
            binds.Add(() =>
            {
                bool done = set.prog[k] >= set.goal[k], got = set.claimed[k];
                rim.color = done && !got ? Gold : new Color(1, 1, 1, 0.2f);
                bar.sizeDelta = new Vector2(540f * set.prog[k] / set.goal[k], 28);
                count.text = got ? "DONE" : Meta.Num(set.prog[k]) + " / " + Meta.Num(set.goal[k]); count.color = got ? Green : Soft;
                claim.gameObject.SetActive(done && !got); check.gameObject.SetActive(got); pay.gameObject.SetActive(!done && !got);
            });
        }
        progBind = () => { foreach (var b in binds) b(); Foot(0, "EACH GOAL ALSO GIVES " + Meta.XpWeekly + " XP", null); };
    }

    // Existing players, once: what they had already done has been counted.
    public void ShowProgressWelcome()
    {
        int n = Meta.Waiting;
        Confirm("YOUR DEPOT HAS LEVELS", "Everything you've done so far counts:\nyou start at LEVEL " + Meta.Level + (n > 1 ? ", with " + n + " rewards\nwaiting for you." : "."), n > 1 ? "SEE THEM" : "SHOW ME", () => OpenProgress(0), null, null, "LATER");
    }
}

// Small one-colour icons drawn from outlines (even-odd fill), made the first time each is shown.
public static class MetaArt
{
    static readonly Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();
    static Sprite Make(string key, Func<List<Vector2[]>> shapes)
    {
        if (made.TryGetValue(key, out var s) && s) return s;
        const int N = 96, SS = 3;
        var outlines = shapes();
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            int hits = 0;
            for (int k = 0; k < SS * SS; k++)
            {
                float fx = (x + (k % SS + 0.5f) / SS) / N * 100f, fy = (y + (k / SS + 0.5f) / SS) / N * 100f;
                bool inside = false;
                foreach (var o in outlines)
                    for (int i = 0, j = o.Length - 1; i < o.Length; j = i++)
                        if (o[i].y > fy != o[j].y > fy && fx < (o[j].x - o[i].x) * (fy - o[i].y) / (o[j].y - o[i].y) + o[i].x) inside = !inside;
                if (inside) hits++;
            }
            px[y * N + x] = new Color32(255, 255, 255, (byte)(hits * 255 / (SS * SS)));
        }
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        t.SetPixels32(px); t.Apply(false, true);
        return made[key] = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100);
    }
    // points in a 100 x 100 box, y up
    static Vector2[] P(params float[] v) { var r = new Vector2[v.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = new Vector2(v[i * 2], v[i * 2 + 1]); return r; }
    static Vector2[] Box(float x0, float y0, float x1, float y1) => P(x0, y0, x1, y0, x1, y1, x0, y1);

    public static Sprite Star => Make("star", () => { var v = new Vector2[10]; for (int i = 0; i < 10; i++) { float a = Mathf.PI * (0.5f + i / 5f), r = i % 2 == 0 ? 50 : 27; v[i] = new Vector2(50 + Mathf.Cos(a) * r, 47 + Mathf.Sin(a) * r); } return new List<Vector2[]> { v }; });
    public static Sprite Check => Make("check", () => new List<Vector2[]> { P(38, 14, 94, 72, 80, 86, 38, 43, 20, 60, 6, 46) });
    public static Sprite Lock => Make("lock", () => new List<Vector2[]> { Box(16, 8, 84, 56), P(26, 56, 38, 56, 38, 70, 44, 80, 56, 80, 62, 70, 62, 56, 74, 56, 74, 74, 62, 92, 38, 92, 26, 74) });
    public static Sprite Rise => Make("rise", () => new List<Vector2[]> { P(50, 96, 90, 54, 64, 54, 64, 26, 36, 26, 36, 54, 10, 54), Box(36, 6, 64, 18) });
    public static Sprite Cup => Make("cup", () =>
    {
        var bowl = new List<Vector2> { new Vector2(16, 92), new Vector2(84, 92) };
        for (int i = 1; i < 14; i++) { float t = i / 14f; bowl.Add(new Vector2(50 + 34 * Mathf.Sqrt(1 - t * t * t), 92 - 50 * t)); }
        bowl.Add(new Vector2(55, 40)); bowl.Add(new Vector2(56, 24)); bowl.Add(new Vector2(76, 24)); bowl.Add(new Vector2(76, 8));
        for (int i = bowl.Count - 1, n = bowl.Count; i >= 2 && bowl.Count < n * 2 - 2; i--) bowl.Add(new Vector2(100 - bowl[i].x, bowl[i].y));
        return new List<Vector2[]> { bowl.ToArray(), P(82, 84, 98, 84, 98, 66, 78, 52, 80, 60, 90, 70, 90, 77, 82, 77), P(18, 84, 2, 84, 2, 66, 22, 52, 20, 60, 10, 70, 10, 77, 18, 77) };
    });
}
