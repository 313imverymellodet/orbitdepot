using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Editor checks of the progression rules in Meta.cs: claims, save round trips, old and damaged saves, clock changes.
//   Unity -batchmode -projectPath unity -executeMethod ProgressTest.Run -quit
public static class ProgressTest
{
    static int passed, failed;
    static void Is(bool ok, string what) { if (ok) passed++; else { failed++; Debug.Log("[OUT] FAIL " + what); } }
    static void Same(double got, double want, string what) => Is(Math.Abs(got - want) < 1e-6, what + ": got " + got + ", wanted " + want);

    static Game g; static DateTime day;
    static void Load(string json) { g.Save = JsonUtility.FromJson<SaveData>(json); Meta.Init(); }
    static void Reload() => Load(JsonUtility.ToJson(g.Save));

    // a 1.1 player's save: second depot, 1400 boxes, no meta at all
    const string Old = "{\"depot\":1,\"money\":5230.5,\"lifetime\":81234,\"rate\":12.5,\"rateSlow\":12.5,\"done\":[\"packer\",\"picker\",\"upgrades\",\"power\",\"pally\",\"restock\",\"rack2\"],\"padIds\":[],\"padPaid\":[]," +
        "\"lvSpeed\":3,\"lvCap\":2,\"lvProfit\":4,\"lvStaff\":2,\"last\":1700000000,\"tut\":14,\"quest\":4,\"muted\":true,\"shipped\":1400,\"packed\":1450,\"pShipped\":400,\"opened\":1,\"pEarned\":60000," +
        "\"dailyDay\":9000,\"dailyStreak\":2,\"mDay\":9000,\"mKind\":[0,1,4],\"mGoal\":[190,190,2],\"mProg\":[190,20,0],\"mClaimed\":[true,false,false],\"powerUses\":4}";
    public static SaveData OldSave() => JsonUtility.FromJson<SaveData>(Old);

    public static void Run()
    {
        g = new GameObject("test").AddComponent<Game>(); Game.I = g;
        day = new DateTime(2026, 7, 1, 12, 0, 0);   // a Wednesday
        Meta.Clock = () => day;
        try { All(); } catch (Exception e) { failed++; Debug.Log("[OUT] FAIL Exception: " + e); }
        Meta.Clock = () => DateTime.Now;
        Debug.Log("[OUT] " + passed + " checks passed, " + failed + " failed");
        if (failed > 0) EditorApplication.Exit(1);
    }

    static void All()
    {
        // ---- tables
        for (int l = 1; l < 80; l++) Is(Meta.XpFor(l + 1) > Meta.XpFor(l), "XP rises at " + l);
        int cost = 0, points = 0, raises = 0; foreach (var p in Meta.Perks) cost += p.max; for (int l = 2; l <= 50; l++) { if (Meta.RoadPoint(l)) points++; if (Meta.RoadRaise(l)) raises++; Is(Meta.RoadPoint(l) != Meta.RoadRaise(l), "one reward at " + l); }
        Same(points, cost, "the road's skill points fill the tree exactly");
        var ids = new HashSet<string>(); foreach (var t in Meta.Trophies) { Is(ids.Add(t.id), "trophy id used once: " + t.id); Is(t.goals[0] < t.goals[1] && t.goals[1] < t.goals[2], "tiers rise: " + t.id); }

        Is(Meta.TrophyText(10, 0) == "Open a new depot" && Meta.TrophyText(10, 1) == "Open 6 new depots", "one depot, six depots");
        string pace = ""; foreach (int l in new[] { 3, 5, 10, 20, 25, 30, 40, 50 }) pace += "  " + l + ": " + (Meta.XpFor(l) / 6500).ToString("0.0") + " h";
        Debug.Log("[OUT] hours to each level at 6,500 XP an hour:" + pace);

        // ---- a new player plays as in 1.1 until something is learned
        Load("{}");
        Same(Meta.D.ver, 1, "new save is marked"); Same(Meta.Level, 1, "new player level"); Is(!Meta.D.welcome, "no welcome card for a new player"); Same(Meta.Waiting, 0, "nothing waiting");
        Is(Meta.ThisWeek == null, "no weekly goals in training");
        Same(g.BoxPrice, 8, "box price unchanged"); Same(g.Capacity, 4, "hands unchanged"); Same(g.MoveSpeed, 4.6f, "walk unchanged"); Same(g.StaffSpeed, 1, "crew unchanged"); Same(g.PackSpeed, 1.15f, "packing unchanged"); Same(g.TruckInterval, 12, "trucks unchanged");
        Same(Meta.OfflineHours, 3, "3 hours away"); Same(Meta.OfflineShare, 0.35, "35% away"); Same(Meta.PeakSecs, 45, "peak unchanged"); Same(Meta.PowerSecs, 0, "power unchanged"); Same(Meta.DropMult, 1, "drops unchanged"); Same(Meta.StartCash(1), 0, "a new depot starts from nothing");

        // ---- an old save
        Load(Old);
        Same(g.Save.shipped, 1400, "old save keeps its boxes"); Same(g.Save.money, 5230.5, "old save keeps its cash"); Same(g.Save.done.Count, 7, "old save keeps its floor"); Is(g.Save.muted, "old save keeps its settings");
        Same(g.BoxPrice, 8 * 4 * 1.8, "old save earns what it did");
        int lv = Meta.Level; double xp = Meta.D.xp;
        Is(lv >= 6 && lv <= 20, "credited level is sensible: " + lv); Is(Meta.D.welcome, "welcome card is due");
        Same(Meta.D.pads, 19, "builds known from depots and pads"); Same(Meta.D.hires, 10, "hires"); Same(Meta.D.upgrades, 11, "upgrades"); Same(Meta.D.missions, 1, "missions"); Same(Meta.D.days, 3, "daily rewards");
        Is(Meta.TrophiesWaiting > 0, "old deeds win trophies");
        Reload(); Same(Meta.D.xp, xp, "credit is given once"); Same(Meta.D.pads, 19, "builds are credited once");
        Debug.Log("[OUT] old save: level " + lv + ", " + Meta.RoadWaiting + " levels and " + Meta.TrophiesWaiting + " medals waiting");
        Load("{\"tut\":14,\"shipped\":50,\"meta\":{\"ver\":1,\"xp\":-5,\"road\":-2,\"perkIds\":[\"walk\",\"gone\"],\"perkRanks\":[99],\"weeks\":[{\"week\":3,\"kind\":[77],\"goal\":[1],\"prog\":[1],\"claimed\":[false]}]}}");
        Same(Meta.Rank(0), 3, "a rank past the top is capped"); Same(Meta.D.weeks.Count, 0, "a damaged week is dropped"); Same(Meta.D.xp, 0, "damaged XP"); Same(Meta.Points, 0, "points never go negative"); Same(Meta.D.road, 1, "damaged road");

        // ---- the road
        Load(Old);
        double cash = g.Save.money, life = g.Save.lifetime;
        Same(Meta.TakeRoad(5), 4, "claiming up to level 5"); Same(Meta.D.road, 5, "claimed to 5"); Same(Meta.PointsEarned, 3, "three points"); Same(Meta.RaisesPct, 3, "and a pay rise"); Same(g.BoxPrice, 8 * 4 * 1.8 * 1.03, "the rise is in the price at once");
        Same(Meta.TakeRoad(5), 0, "no double claim"); Reload(); Same(Meta.TakeRoad(5), 0, "no double claim after a reload"); Same(g.BoxPrice, 8 * 4 * 1.8 * 1.03, "the rise survives a reload");
        Same(Meta.TakeRoad(999), lv - 5, "the rest"); Same(Meta.D.road, lv, "never past the level reached"); Same(Meta.TakeRoad(999), 0, "nothing left");
        Meta.AddXp(Meta.XpFor(53) - Meta.D.xp); Same(Meta.Level, 53, "levels go on after 50"); Meta.TakeRoad(999); Same(Meta.PointsEarned, cost, "every point earned by 50"); Same(Meta.RaisesPct, raises * Meta.RaisePct, "every rise by 50");

        // ---- skills
        Is(!Meta.Learn(3), "a locked skill can't be learned"); Same(Meta.Points, cost, "and costs nothing");
        for (int pass = 0; pass < 6; pass++) for (int i = 0; i < Meta.Perks.Length; i++) Meta.Learn(i);
        Same(Meta.Points, 0, "all spent"); Is(!Meta.Learn(0), "no rank past the top"); Reload(); Same(Meta.PointsSpent, cost, "skills survive a reload");
        Same(Meta.PayMult, 1.3 * 1.2, "rises and BETTER RATES"); Same(g.Capacity, 4 + 4 + 3, "STRONG ARMS"); Same(g.MoveSpeed, 4.6f * 1.3f * 1.12f, "QUICK FEET"); Same(g.StaffSpeed, 1.4f * 1.2f, "QUICK CREW"); Same(g.TruckInterval, 12f / 1.3f, "EARLY TRUCKS");
        Same(Meta.OfflineHours, 6, "NIGHT SHIFT"); Same(Meta.OfflineShare, 0.5, "OVERTIME"); Same(Meta.PeakSecs, 60, "LONG PEAK"); Same(Meta.PowerSecs, 30, "OVERCLOCK"); Same(Meta.DropMult, 1.6, "GOOD FRIENDS"); Same(Meta.StartCash(2), 180 * 16, "HEAD START");

        // ---- trophies
        Load(Old);
        int waiting = Meta.TrophiesWaiting, promised = 0; for (int i = 0; i < Meta.Trophies.Length; i++) if (Meta.TierReached(i) > Meta.TierClaimed(i)) promised += Meta.TrophyPct(i);
        int paid = Meta.ClaimAllTrophies();
        Is(waiting > 0 && paid > 0, "trophies pay"); Same(paid, promised, "what the buttons said"); Same(Meta.MedalsPct, paid, "medal pay"); Same(Meta.PayMult, 1 + paid / 100.0, "in the price at once"); Same(Meta.ClaimAllTrophies(), 0, "no double trophy"); Reload(); Same(Meta.ClaimAllTrophies(), 0, "no double trophy after a reload"); Same(Meta.MedalsPct, paid, "medals survive a reload");
        g.Save.shipped = 5000; Same(Meta.TrophyPct(0), 1, "silver is worth"); Same(Meta.ClaimTrophy(0), 1, "the next tier pays alone"); g.Save.shipped = 50000; Same(Meta.ClaimTrophy(0), 2, "gold pays two");

        // ---- the floor
        Load(Old); xp = Meta.D.xp; int bins = Meta.D.bins, big = Meta.D.bigBins;
        Meta.OnShip(12, true, true); Same(Meta.D.xp - xp, 12 * Meta.XpBox + Meta.XpBigBin + Meta.XpHand, "XP for a big bin by hand"); Same(Meta.D.bins, bins + 1, "bin counted"); Same(Meta.D.bigBins, big + 1, "big bin counted"); Same(Meta.D.peakBoxes, 12, "peak boxes");
        xp = Meta.D.xp; Meta.OnShip(5, false, false); Same(Meta.D.xp - xp, 5 * Meta.XpBox, "XP for the forklift's part bin"); Same(Meta.D.bins, bins + 1, "not by hand");

        // ---- weekly goals
        var set = Meta.ThisWeek; Same(set.kind.Count, 3, "three goals"); int week = Meta.Week;
        void Finish() { foreach (int i in new[] { 0, 1, 2 }) Meta.ThisWeek.prog[i] = Meta.ThisWeek.goal[i]; }
        Finish(); Same(Meta.WeeklyWaiting, 3, "three to claim"); xp = Meta.D.xp;
        Is(Meta.TakeWeekly(Meta.ThisWeek, 0), "weekly pays"); Same(Meta.D.xp - xp, Meta.XpWeekly, "with XP"); Is(!Meta.TakeWeekly(Meta.ThisWeek, 0), "once"); Reload(); Is(!Meta.TakeWeekly(Meta.ThisWeek, 0), "once after a reload"); Same(Meta.WeeklyWaiting, 2, "two still waiting after a reload");
        var kinds = string.Join(",", Meta.ThisWeek.kind);
        day = new DateTime(2026, 7, 5, 23, 59, 0); Same(Meta.Week, week, "Sunday is the same week"); day = day.AddMinutes(2); Same(Meta.Week, week + 1, "Monday starts a new one"); Same(Meta.WeeklyWaiting, 0, "a fresh set");
        for (var d = new DateTime(2024, 1, 1); d.Year < 2029; d = d.AddDays(1)) { var keep = day; day = d; int a = Meta.Week; day = d.AddDays(1); int b = Meta.Week; day = keep; if ((b != a) != (d.AddDays(1).DayOfWeek == DayOfWeek.Monday)) Is(false, "week edge at " + d); }
        for (int w = 0; w < 300; w++) { day = new DateTime(2026, 1, 5).AddDays(7 * w); g.Save.meta.weeks.Clear(); Meta.Init(); var k = Meta.ThisWeek.kind; Is(k[0] != k[1] && k[1] != k[2] && k[0] != k[2] && !(k.Contains(0) && k.Contains(7)), "three different goals in week " + w); }
        Load(Old); day = new DateTime(2026, 7, 1); Finish(); Meta.TakeWeekly(Meta.ThisWeek, 0);
        day = day.AddDays(7); _ = Meta.ThisWeek; day = day.AddDays(-7); Same(Meta.WeeklyWaiting, 2, "clock back: last week as it was left"); Is(kinds == string.Join(",", Meta.ThisWeek.kind), "the same goals"); Is(!Meta.TakeWeekly(Meta.ThisWeek, 0), "and no second payout");
        for (int i = 1; i < 20; i++) { day = new DateTime(2026, 7, 1).AddDays(7 * i); _ = Meta.ThisWeek; }
        day = new DateTime(2026, 7, 1); Finish(); Same(Meta.WeeklyWaiting, 0, "a paid week long gone never pays again"); Is(Meta.D.weeks.Count <= 9, "old weeks are dropped");
    }
}
