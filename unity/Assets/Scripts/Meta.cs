using System;
using System.Collections.Generic;
using UnityEngine;

// Progress that survives opening a new depot, all of it earned by playing:
//   DEPOT LEVEL  XP from every box shipped, build, mission and move. Never resets. Every level puts a reward on the ROAD:
//                cash, plus a skill point (or, every fifth level, a pay rise for good).
//   CREW SKILLS  a small permanent tree, one point a rank. The road's points fill it exactly.
//   TROPHIES     lifetime achievements in bronze, silver and gold. Each medal is a small pay rise for good.
//   WEEKLY GOALS three bigger goals a week, paid in cash and XP. A missed one costs nothing.
// House rules as in GameDaily.cs: nothing here is sold, asks for a video or is random, and every reward is on the card
// before it is tapped. The screens are in UIMeta.cs. Editor/ProgressTest checks the rules, Editor/ProgressPlay plays them.

// One week's goals. Sets are kept per calendar week, so a clock that jumps ahead and back finds its week as it left it,
// and no goal pays twice.
[Serializable]
public class WeekSet { public int week; public List<int> kind = new List<int>(), goal = new List<int>(), prog = new List<int>(); public List<bool> claimed = new List<bool>(); }

[Serializable]
public class MetaData
{
    public int ver;                  // 0 = a save from before 1.2 that hasn't been credited yet
    public bool welcome;             // the one card that explains that credit is still to be shown
    public bool seen;                // the LEVEL button has been opened
    public double xp;
    public int road = 1;             // every level up to this one is claimed (level 1 has no reward)
    public List<string> perkIds = new List<string>(); public List<int> perkRanks = new List<int>();
    public List<string> trophyIds = new List<string>(); public List<int> trophyTiers = new List<int>();   // tiers claimed
    // lifetime counters (boxes shipped and packed, cash and depots opened live in SaveData)
    public int bins, bigBins, pallets, hires, pads, upgrades, peakBoxes, peaks, crates, missions, days, weeklies, quests;
    public List<WeekSet> weeks = new List<WeekSet>();
    public List<int> weeksPaid = new List<int>();       // older weeks that paid something, after their set was dropped
}

public static class Meta
{
    public static MetaData D => Game.I.Save.meta;
    static SaveData S => Game.I.Save;
    public static Func<DateTime> Clock = () => DateTime.Now;                    // tests turn this
    public static int Today => (int)Math.Floor((Clock().Date - new DateTime(2000, 1, 1)).TotalDays);
    public static int Week => (int)Math.Floor((Today - 2) / 7.0);               // Monday to Sunday, like ISO weeks (2000-01-03 was a Monday)
    static bool Trained => S.tut >= (int)TutStep.Done;
    public static int Rev { get; private set; }                                 // goes up with any progress, so screens know to refresh

    // ------------------------------------------------ XP and levels
    public const int XpBox = 2, XpBigBin = 10, XpHand = 10, XpPad = 40, XpUpgrade = 15, XpDepot = 400, XpQuest = 40, XpMission = 60, XpDaily = 40, XpWeekly = 200;
    public const int BigBin = 12;                                               // boxes: a bin holds 16, but the forklift rarely lets one fill up
    public const int TopLevel = 50;                                             // after this a level only pays cash
    const double CurveK = 18, CurveP = 2.7;                                      // tuned with ProgressPlay.Bot: level 10 in about an hour of play, 25 in 15, 50 in 100

    public static double XpFor(int level)                                       // total XP at which a level is reached
    {
        if (level <= TopLevel) return Math.Round(CurveK * Math.Pow(Math.Max(0, level - 1), CurveP) / 5) * 5;
        return XpFor(TopLevel) + (level - TopLevel) * (XpFor(TopLevel) - XpFor(TopLevel - 1));
    }
    static double levelXp = -1; static int levelAt = 1;
    public static int Level
    {
        get
        {
            double xp = D.xp;
            if (xp == levelXp) return levelAt;
            if (xp < levelXp) levelAt = 1;
            while (xp >= XpFor(levelAt + 1)) levelAt++;
            levelXp = xp;
            return levelAt;
        }
    }
    public static float LevelProgress { get { double a = XpFor(Level), b = XpFor(Level + 1); return (float)((D.xp - a) / (b - a)); } }
    public static void AddXp(double n) { D.xp += n; Rev++; }

    // ------------------------------------------------ the road
    public const int RaisePct = 3;
    public static bool RoadRaise(int level) => level >= 2 && level <= TopLevel && level % 5 == 0;
    public static bool RoadPoint(int level) => level >= 2 && level <= TopLevel && !RoadRaise(level);
    public static int NextRaise(int after) { for (int l = after + 1; l <= TopLevel; l++) if (RoadRaise(l)) return l; return 0; }
    public static int RoadWaiting => Math.Max(0, Level - D.road);
    // Marks every waiting level up to this one as claimed and says how many that was. Game.ClaimLevels pays the cash.
    public static int TakeRoad(int upTo)
    {
        int n = 0;
        while (D.road < Math.Min(upTo, Level)) { D.road++; n++; }
        if (n > 0) { pay = -1; Rev++; }
        return n;
    }

    // ------------------------------------------------ crew skills
    public class Perk { public string id, name, desc; public int col, row, max; public Func<int, string> effect; }
    public static readonly string[] Branches = { "YOU", "CREW", "DEPOT" };
    static string Pct(int n) => "+" + n + "%";
    // Three branches, top to bottom: one rank in a skill opens the one under it. 39 ranks for the road's 39 points.
    public static readonly Perk[] Perks =
    {
        new Perk { id = "walk", name = "QUICK FEET", desc = "Walk faster", col = 0, row = 0, max = 3, effect = r => Pct(4 * r) },
        new Perk { id = "carry", name = "STRONG ARMS", desc = "Carry more boxes at once", col = 0, row = 1, max = 3, effect = r => "+" + r },
        new Perk { id = "pack", name = "FAST TAPE", desc = "Boxes are packed faster", col = 0, row = 2, max = 3, effect = r => Pct(6 * r) },
        new Perk { id = "power", name = "OVERCLOCK", desc = "The Power Pack lasts longer", col = 0, row = 3, max = 3, effect = r => "+" + 10 * r + " SEC" },
        new Perk { id = "crew", name = "QUICK CREW", desc = "The crew walks and works faster", col = 1, row = 0, max = 4, effect = r => Pct(5 * r) },
        new Perk { id = "trucks", name = "EARLY TRUCKS", desc = "Supply trucks come more often", col = 1, row = 1, max = 3, effect = r => Pct(10 * r) },
        new Perk { id = "hours", name = "NIGHT SHIFT", desc = "The crew earns longer while you're away", col = 1, row = 2, max = 3, effect = r => (3 + r) + " HOURS" },
        new Perk { id = "share", name = "OVERTIME", desc = "The crew earns more while you're away", col = 1, row = 3, max = 3, effect = r => (35 + 5 * r) + "%" },
        new Perk { id = "pay", name = "BETTER RATES", desc = "Every box pays more", col = 2, row = 0, max = 5, effect = r => Pct(4 * r) },
        new Perk { id = "drops", name = "GOOD FRIENDS", desc = "Supply drops are worth more", col = 2, row = 1, max = 3, effect = r => Pct(20 * r) },
        new Perk { id = "start", name = "HEAD START", desc = "Cash to start your next depot", col = 2, row = 2, max = 3, effect = r => Kit.Money(StartCashAt(r, S.depot + 1)) },
        new Perk { id = "peak", name = "LONG PEAK", desc = "Peak season lasts longer", col = 2, row = 3, max = 3, effect = r => (45 + 5 * r) + " SEC" },
    };
    static readonly int[] ranks = new int[Perks.Length];                        // copy of the save's ranks: these are read every frame
    static MetaData ranksOf;
    static int R(int i) { if (!ReferenceEquals(ranksOf, D)) ReadRanks(); return ranks[i]; }
    static void ReadRanks()
    {
        ranksOf = D; pay = -1;
        for (int i = 0; i < Perks.Length; i++) { int at = D.perkIds.IndexOf(Perks[i].id); ranks[i] = at < 0 ? 0 : Mathf.Clamp(D.perkRanks[at], 0, Perks[i].max); }
    }
    public static int Rank(int perk) => R(perk);
    public static int PointsEarned { get { int n = 0; for (int l = 2; l <= Math.Min(D.road, TopLevel); l++) if (RoadPoint(l)) n++; return n; } }
    public static int PointsSpent { get { int n = 0; for (int i = 0; i < Perks.Length; i++) n += R(i); return n; } }
    public static int Points => Math.Max(0, PointsEarned - PointsSpent);
    public static bool PerkOpen(int i)
    {
        var p = Perks[i];
        for (int k = 0; k < Perks.Length; k++) if (Perks[k].col == p.col && Perks[k].row == p.row - 1) return R(k) > 0;
        return true;
    }
    public static bool CanLearn(int i) => Points > 0 && PerkOpen(i) && R(i) < Perks[i].max;
    public static bool AnyToLearn { get { if (Points > 0) for (int i = 0; i < Perks.Length; i++) if (CanLearn(i)) return true; return false; } }
    public static bool Learn(int i)
    {
        if (!CanLearn(i)) return false;
        int at = D.perkIds.IndexOf(Perks[i].id);
        if (at < 0) { D.perkIds.Add(Perks[i].id); D.perkRanks.Add(1); } else D.perkRanks[at] = R(i) + 1;
        ReadRanks(); Rev++; Keep();
        WebBridge.Event("skill_" + Perks[i].id, ranks[i]);
        return true;
    }
    static void Keep() { if (Application.isPlaying) Game.I.Persist(); }

    // What the skills do. The game reads these; the numbers match the texts above (order of Perks).
    public static float WalkMult => 1f + 0.04f * R(0);
    public static int CarryBonus => R(1);
    public static float PackMult => 1f + 0.06f * R(2);
    public static float PowerSecs => 10f * R(3);
    public static float CrewMult => 1f + 0.05f * R(4);
    public static float TruckMult => 1f + 0.1f * R(5);
    public static int OfflineHours => 3 + R(6);
    public static double OfflineShare => (35 + 5 * R(7)) / 100.0;
    public static double DropMult => 1 + 0.2 * R(9);
    static double StartCashAt(int rank, int depot) => 60 * rank * Math.Pow(4, depot);
    public static double StartCash(int depot) => StartCashAt(R(10), depot);
    public static float PeakSecs => 45f + 5f * R(11);

    // The pay rises: the road's and the medals' add up, BETTER RATES goes on top. Kept, because BoxPrice is read every frame.
    static double pay = -1;
    public static int RaisesPct { get { int n = 0; for (int l = 2; l <= Math.Min(D.road, TopLevel); l++) if (RoadRaise(l)) n += RaisePct; return n; } }
    public static int MedalsPct { get { int n = 0; for (int i = 0; i < Trophies.Length; i++) for (int t = TierClaimed(i); t > 0; t--) n += TierPct[t - 1]; return n; } }
    public static double PayMult
    {
        get
        {
            int r = R(8);   // first: a new save clears `pay`
            if (pay < 0) pay = (1 + (RaisesPct + MedalsPct) / 100.0) * (1 + 0.04 * r);
            return pay;
        }
    }

    // ------------------------------------------------ trophies
    public class Trophy { public string id, name, text; public double[] goals; public bool money; public Func<double> value; }
    static Trophy T(string id, string name, string text, Func<double> value, double b, double s, double g, bool money = false) =>
        new Trophy { id = id, name = name, text = text, value = value, goals = new[] { b, s, g }, money = money };
    public static readonly string[] TierNames = { "BRONZE", "SILVER", "GOLD" };
    public static readonly int[] TierPct = { 1, 1, 2 };
    public static readonly Trophy[] Trophies =
    {
        T("shipped", "OPEN FOR BUSINESS", "Ship {0} boxes", () => S.shipped, 200, 5000, 50000),
        T("packed", "TAPE MASTER", "Pack {0} boxes", () => S.packed, 250, 6000, 60000),
        T("bins", "HEAVY LIFTER", "Take {0} bins to the truck yourself", () => D.bins, 20, 300, 2500),
        T("full", "FULL LOAD", "Ship {0} bins of 12 or more", () => D.bigBins, 10, 250, 2500),
        T("pallets", "STACK BOSS", "Put {0} stacks in storage yourself", () => D.pallets, 20, 100, 400),
        T("peak", "PEAK PERFORMER", "Ship {0} boxes in peak season", () => D.peakBoxes, 100, 2000, 20000),
        T("peaks", "RUSH HOUR HERO", "Get through {0} peak seasons", () => D.peaks, 5, 60, 400),
        T("hires", "GOOD BOSS", "Hire {0} crew", () => D.hires, 6, 36, 120),
        T("pads", "BUILDER", "Build {0} expansions", () => D.pads, 12, 72, 240),
        T("upgrades", "FINE TUNING", "Buy {0} upgrades", () => D.upgrades, 15, 150, 600),
        T("depots", "STAR CHAIN", "Open {0} new depots", () => S.opened, 1, 6, 20),
        T("cash", "BIG EARNER", "Earn {0} in total", () => S.lifetime, 1e4, 1e7, 1e11, true),
        T("quests", "GO-GETTER", "Finish {0} quests", () => D.quests, 7, 42, 140),
        T("missions", "TO-DO LIST", "Finish {0} daily missions", () => D.missions, 10, 75, 300),
        T("days", "REGULAR", "Claim {0} daily rewards", () => D.days, 5, 25, 100),
        T("weekly", "WEEKENDER", "Finish {0} weekly goals", () => D.weeklies, 3, 15, 50),
        T("crates", "SPECIAL DELIVERY", "Open {0} supply drops", () => D.crates, 5, 50, 250),
        T("level", "WELL KNOWN", "Reach depot level {0}", () => Level, 10, 25, 50),
    };
    public static string TrophyText(int i, int tier) { var t = Trophies[i]; double n = t.goals[tier]; return n == 1 ? t.text.Replace("{0} new depots", "a new depot") : string.Format(t.text, t.money ? Kit.Money(n) : Num(n)); }
    public static int TierReached(int i) { double v = Trophies[i].value(); int t = 0; while (t < 3 && v >= Trophies[i].goals[t]) t++; return t; }
    public static int TierClaimed(int i) { int at = D.trophyIds.IndexOf(Trophies[i].id); return at < 0 ? 0 : Mathf.Clamp(D.trophyTiers[at], 0, 3); }
    public static int TiersClaimed { get { int n = 0; for (int i = 0; i < Trophies.Length; i++) n += TierClaimed(i); return n; } }
    public static int TrophiesWaiting { get { int n = 0; for (int i = 0; i < Trophies.Length; i++) n += Math.Max(0, TierReached(i) - TierClaimed(i)); return n; } }
    // Takes every medal won and not yet claimed. Returns the pay rise in percent.
    public static int ClaimTrophy(int i)
    {
        int from = TierClaimed(i), to = TierReached(i), pct = 0;
        if (to <= from) return 0;
        int at = D.trophyIds.IndexOf(Trophies[i].id);
        if (at < 0) { D.trophyIds.Add(Trophies[i].id); D.trophyTiers.Add(to); } else D.trophyTiers[at] = to;
        for (int t = from; t < to; t++) pct += TierPct[t];
        pay = -1; Rev++; Keep();
        WebBridge.Event("trophy_" + Trophies[i].id, to);
        return pct;
    }
    // the pay rise the next claim (or the next medal) of this trophy is worth
    public static int TrophyPct(int i) { int got = TierClaimed(i), to = Math.Max(TierReached(i), Math.Min(got + 1, 3)), n = 0; for (int t = got; t < to; t++) n += TierPct[t]; return n; }
    public static int ClaimAllTrophies() { int n = 0; for (int i = 0; i < Trophies.Length; i++) n += ClaimTrophy(i); return n; }

    // ------------------------------------------------ weekly goals
    enum Wk { Ship, Big, Bin, Buy, Peak, Mission, Crate, Pack }   // saved by number: only add at the end
    static readonly (string text, int goal)[] WeekKinds =
    {
        ("Ship {0} boxes", 1500), ("Ship {0} bins of 12 or more", 60), ("Take {0} bins to the truck yourself", 40), ("Buy {0} upgrades or expansions", 15),
        ("Ship {0} boxes in peak season", 300), ("Finish {0} daily missions", 8), ("Open {0} supply drops", 8), ("Pack {0} boxes", 1500),
    };
    const int WeeksKept = 8;
    // This week's set, dealt the first time the week is seen (null during training). Goals depend only on the week.
    public static WeekSet ThisWeek
    {
        get
        {
            if (!Trained) return null;
            int w = Week;
            if (now != null && now.week == w && ReferenceEquals(nowOf, D)) return now;
            nowOf = D;
            now = D.weeks.Find(x => x.week == w);
            if (now != null) return now;
            now = new WeekSet { week = w };
            var pool = new List<int>(); for (int k = 0; k < WeekKinds.Length; k++) pool.Add(k);
            var rng = new System.Random(w * 7919);
            bool paid = D.weeksPaid.Contains(w);                                // seen before, long ago: don't pay it again
            for (int i = 0; i < 3; i++)
            {
                int at = rng.Next(pool.Count), k = pool[at]; pool.RemoveAt(at);
                if (k == (int)Wk.Ship) pool.Remove((int)Wk.Pack); else if (k == (int)Wk.Pack) pool.Remove((int)Wk.Ship);   // nearly the same goal twice
                now.kind.Add(k); now.goal.Add(WeekKinds[k].goal); now.prog.Add(0); now.claimed.Add(paid);
            }
            D.weeks.Add(now);
            while (D.weeks.Count > WeeksKept)
            {
                if (D.weeks[0].claimed.Contains(true) && !D.weeksPaid.Contains(D.weeks[0].week)) D.weeksPaid.Add(D.weeks[0].week);
                D.weeks.RemoveAt(0);
            }
            Rev++;
            return now;
        }
    }
    static WeekSet now; static MetaData nowOf;
    static bool Sound(WeekSet s)
    {
        if (s?.kind == null || s.goal == null || s.prog == null || s.claimed == null) return false;
        int n = s.kind.Count;
        if (n == 0 || s.goal.Count != n || s.prog.Count != n || s.claimed.Count != n) return false;
        foreach (int k in s.kind) if (k < 0 || k >= WeekKinds.Length) return false;
        foreach (int g in s.goal) if (g <= 0) return false;
        return true;
    }
    public static string WeekText(WeekSet set, int i) => string.Format(WeekKinds[set.kind[i]].text, Num(set.goal[i]));
    static bool WeekDone(WeekSet w, int i) => w.prog[i] >= w.goal[i];
    public static int WeeklyWaiting { get { var w = ThisWeek; int n = 0; if (w != null) for (int i = 0; i < w.kind.Count; i++) if (WeekDone(w, i) && !w.claimed[i]) n++; return n; } }
    static void Weekly(Wk kind, int amount)
    {
        var w = ThisWeek; if (w == null || amount <= 0) return;
        int i = w.kind.IndexOf((int)kind);
        if (i < 0 || w.claimed[i] || WeekDone(w, i)) return;
        w.prog[i] = Math.Min(w.goal[i], w.prog[i] + amount);
        if (WeekDone(w, i)) Say("WEEKLY GOAL DONE!");
    }
    // set: the one the card was showing, in case the week turned over while it was open. Game.ClaimWeekly pays the cash.
    public static bool TakeWeekly(WeekSet set, int i)
    {
        if (set == null || i < 0 || i >= set.kind.Count || set.claimed[i] || !WeekDone(set, i)) return false;
        set.claimed[i] = true;
        D.weeklies++; AddXp(XpWeekly);
        return true;
    }

    // ------------------------------------------------ everything waiting to be claimed
    public static int Waiting => RoadWaiting + TrophiesWaiting + WeeklyWaiting;

    // ------------------------------------------------ setup
    public static void Init()        // called once from Game.Awake, after the save is loaded
    {
        now = null; nowOf = null; ranksOf = null; pay = -1; levelXp = -1; levelAt = 1; reached = null; quiet = sayT = 0; says.Clear();
        S.meta ??= new MetaData();
        Repair(D);
        if (D.ver == 0) Credit();
        celebrated = Level;
    }

    // Missing or damaged lists (older saves, hand-edited ones) become empty; pairs of lists are cut to the same length.
    static void Repair(MetaData d)
    {
        void Pair(ref List<string> a, ref List<int> b)
        {
            a ??= new List<string>(); b ??= new List<int>();
            int n = Math.Min(a.Count, b.Count);
            a.RemoveRange(n, a.Count - n); b.RemoveRange(n, b.Count - n);
        }
        Pair(ref d.perkIds, ref d.perkRanks); Pair(ref d.trophyIds, ref d.trophyTiers);
        d.weeks ??= new List<WeekSet>(); d.weeksPaid ??= new List<int>();
        d.weeks.RemoveAll(w => !Sound(w));
        d.road = Math.Max(1, d.road);
        if (double.IsNaN(d.xp) || double.IsInfinity(d.xp) || d.xp < 0) d.xp = 0;
    }

    // Players from before 1.2: what the save remembers is counted once. Counters that never existed start from what is known.
    public const int PadsPerDepot = 12, HiresPerDepot = 6, QuestsPerDepot = 7;
    static readonly string[] HireIds = { "packer", "picker", "pally", "restock", "sorter", "forklift" };
    static void Credit()
    {
        var d = D; var s = S;
        d.ver = 1;
        int up = s.lvSpeed + s.lvCap + s.lvProfit + s.lvStaff, moved = Math.Max(s.depot, s.opened);
        d.upgrades = up;
        d.pads = moved * PadsPerDepot + s.done.Count;
        d.hires = moved * HiresPerDepot; foreach (var id in HireIds) if (s.done.Contains(id)) d.hires++;
        d.quests = moved * QuestsPerDepot + s.quest;
        d.days = s.dailyDay > 0 ? s.dailyStreak + 1 : 0;
        if (s.mClaimed != null) foreach (bool c in s.mClaimed) if (c) d.missions++;
        if (s.shipped == 0 && moved == 0) return;                               // a new player
        d.xp = s.shipped * XpBox + s.shipped / 16 * XpBigBin / 2 + moved * XpDepot + d.pads * XpPad + up * XpUpgrade + d.quests * XpQuest;
        d.welcome = Level >= 3;
    }

    // ------------------------------------------------ what happens on the floor
    public static void OnShip(int boxes, bool byHand, bool peak)
    {
        var d = D;
        double xp = boxes * XpBox;
        Weekly(Wk.Ship, boxes);
        if (boxes >= BigBin) { d.bigBins++; xp += XpBigBin; Weekly(Wk.Big, 1); }
        if (byHand) { d.bins++; xp += XpHand; Weekly(Wk.Bin, 1); }
        if (peak) { d.peakBoxes += boxes; Weekly(Wk.Peak, boxes); }
        AddXp(xp);
    }
    public static void OnPack() { Weekly(Wk.Pack, 1); Rev++; }
    public static void OnPallet() { D.pallets++; Rev++; }
    public static void OnPeakOver() { D.peaks++; Rev++; }
    public static void OnPad(bool hire) { D.pads++; if (hire) D.hires++; Weekly(Wk.Buy, 1); AddXp(XpPad); }
    public static void OnUpgrade() { D.upgrades++; Weekly(Wk.Buy, 1); AddXp(XpUpgrade); }
    public static void OnDepot() => AddXp(XpDepot);
    public static void OnQuest() { D.quests++; AddXp(XpQuest); }
    public static void OnMission() { D.missions++; Weekly(Wk.Mission, 1); AddXp(XpMission); }
    public static void OnDay() { D.days++; AddXp(XpDaily); }
    public static void OnCrate() { D.crates++; Weekly(Wk.Crate, 1); Rev++; }

    // ------------------------------------------------ telling the player, never in the way
    static int celebrated; static int[] reached; static float quiet;
    static readonly Queue<string> says = new Queue<string>(); static float sayT;
    static void Say(string s) { if (Trained && Application.isPlaying) says.Enqueue(s); }

    // A few times a second (UIMeta). Level-ups wait for a free moment and share one banner, however many there were.
    public static void Announce(float dt)
    {
        bool first = reached == null;
        reached ??= new int[Trophies.Length];
        for (int i = 0; i < reached.Length; i++)
        {
            int t = TierReached(i);
            if (t > reached[i] && !first) Say("TROPHY: " + Trophies[i].name + ", " + TierNames[t - 1]);
            reached[i] = t;
        }
        if (!Trained || !UI.I.LevelOpen) { says.Clear(); return; }              // nothing to open yet: the badge will tell them
        sayT -= dt;
        if (says.Count > 0 && sayT <= 0 && !UI.I.Blocking) { sayT = 1.4f; Game.I.Toast(says.Dequeue()); Sfx.I.Chime(); }   // one at a time
        quiet = UI.I.Blocking || UI.I.Celebrating ? 0 : quiet + dt;
        if (quiet < 0.6f) return;
        if (D.welcome) { if (quiet > 1.5f) { D.welcome = false; UI.I.ShowProgressWelcome(); Keep(); } return; }
        int l = Level;
        if (l <= celebrated) return;
        celebrated = l; quiet = 0;
        Sfx.I.LevelUp();
        UI.I.Celebrate("LEVEL UP", "DEPOT LEVEL " + l, RoadWaiting > 1 ? RoadWaiting + " rewards to claim under LEVEL" : (RoadRaise(l) ? "A pay rise for good" : RoadPoint(l) ? "A skill point and cash" : "A cash reward") + ". Claim it under LEVEL", UI.Cyan);
        UI.I.PunchLevel();
        WebBridge.Event("depot_level", l);
    }

    public static string Num(double n) => Math.Floor(n).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
}
