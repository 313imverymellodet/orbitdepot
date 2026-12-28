using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Plays the real game in the editor from a test save (the real one is never touched). Run WITHOUT -quit:
//   Unity -batchmode -projectPath unity -executeMethod ProgressPlay.Bot     the bot works the floor: boxes and XP an hour, and any error
//       PLAY_FROM = new | old | full    PLAY_MINUTES = game minutes, PLAY_SECONDS = most real seconds (60), PLAY_CLAIM = 0 to leave every reward unclaimed
//   Unity -batchmode -projectPath unity -executeMethod ProgressPlay.Shots   PNGs of the HUD and the screens, and real claims (needs a GPU)
//       PLAY_SHOTS = the folder they go to
[InitializeOnLoad]
public static class ProgressPlay
{
    const string Mode = "progress.mode", SaveKey = "progress.save";
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static ProgressPlay() { if (SessionState.GetString(Mode, "") != "") EditorApplication.update += Tick; }
    static string Env(string k, string or) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? or : v; }

    public static void Bot() => Go("bot", Env("PLAY_FROM", "new") switch { "old" => ProgressTest.OldSave(), "full" => FullFloor(), _ => new SaveData() });
    public static void Shots() => Go("shots", ProgressTest.OldSave());

    // everything built and bought, so only the next depot is left (its price is kept out of reach in BotRun)
    static SaveData FullFloor()
    {
        var s = ProgressTest.OldSave();
        s.done = new List<string> { "packer", "picker", "upgrades", "power", "pally", "restock", "rack2", "sorter", "forklift", "crew2", "autobank", "express" };
        s.lvSpeed = 6; s.lvCap = 8; s.lvProfit = 10; s.lvStaff = 6;
        return s;
    }

    static void Go(string mode, SaveData save)
    {
        SessionState.SetString(Mode, mode); SessionState.SetString(SaveKey, JsonUtility.ToJson(save));
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Before()
    {
        if (SessionState.GetString(Mode, "") == "") return;
        Game.TestSave = SessionState.GetString(SaveKey, "");
        AudioListener.volume = 0;
        Application.logMessageReceived += (m, s, t) => { if (t == LogType.Exception || t == LogType.Error) Debug.Log("[OUT] ERROR " + m + " at " + s.Split('\n')[0]); };
    }

    static int frame; static IEnumerator<int> run; static int wait; static double began;
    static void Tick()
    {
        if (!EditorApplication.isPlaying || !Game.I || !UI.I || Time.frameCount == frame) return;
        frame = Time.frameCount;
        if (run == null) { began = EditorApplication.timeSinceStartup; run = SessionState.GetString(Mode, "") == "bot" ? BotRun() : ShotRun(); }
        if (wait-- > 0) return;
        bool more; try { more = run.MoveNext(); } catch (Exception e) { Debug.Log("[OUT] FAILED Exception: " + e); more = false; }
        if (more) { wait = run.Current; return; }
        SessionState.EraseString(Mode);
        EditorApplication.Exit(0);
    }

    static IEnumerator<int> BotRun()
    {
        Time.captureDeltaTime = 1f / 20f;
        var g = Game.I; var ui = UI.I;
        typeof(UI).GetMethod("StartGame", F).Invoke(ui, null);
        float minutes = float.Parse(Env("PLAY_MINUTES", "20")), next = 0, t0 = Time.time, last = t0, closeT = 0, wasT = 0, worst = 0; int boxes = g.Save.shipped; double xp = Meta.D.xp;
        bool full = Env("PLAY_FROM", "new") == "full"; int cards = 0, was = boxes;
        Debug.Log("[OUT]   min depot crew  boxes  per min     $/min     XP/h  level  points medals  pay x");
        while (Time.time - t0 < minutes * 60 && EditorApplication.timeSinceStartup - began < float.Parse(Env("PLAY_SECONDS", "60")))
        {
            float t = Time.time - t0; var s = g.Save;
            if (full) { s.money = Math.Min(s.money, 5000); }
            if (s.shipped != was) { was = s.shipped; wasT = t; } worst = Mathf.Max(worst, t - wasT);
            if (ui.Blocking && (closeT += Time.deltaTime) > 1f) { closeT = 0; cards++; ui.CloseModal(); }
            if (t >= next)
            {
                float m = Mathf.Max(0.001f, (Time.time - last) / 60f); last = Time.time;
                Debug.Log($"[OUT] {t / 60,5:0} {s.depot,5} {g.Workers.Count,4} {s.shipped,6} {(s.shipped - boxes) / m,8:0.0} {Kit.Money(g.IncomePerMin),9} {(Meta.D.xp - xp) / m * 60,8:0} {Meta.Level,6} {Meta.PointsEarned,7} {Meta.TiersClaimed,6} {Meta.PayMult,6:0.00}   built {s.done.Count} cash {Kit.Money(g.Money)} big {Meta.D.bigBins} byhand {Meta.D.bins} pallets {Meta.D.pallets} peaks {Meta.D.peaks} level button {ui.LevelOpen}");
                boxes = s.shipped; xp = Meta.D.xp; next += Mathf.Max(5, minutes / 12) * 60;
                if (Env("PLAY_CLAIM", "1") == "1") g.ClaimLevels(999, g.LevelCash); if (Env("PLAY_CLAIM", "1") == "1") Meta.ClaimAllTrophies(); for (int i = 0; i < Meta.Perks.Length; i++) while (Meta.Learn(i)) { }
                if (Env("PLAY_CLAIM", "1") == "1") for (int i = 0; i < 3; i++) g.ClaimWeekly(Meta.ThisWeek, i, g.WeeklyCash);
            }
            yield return 0;
        }
        Debug.Log($"[OUT] ran {(Time.time - t0) / 60:0.0} game minutes in {EditorApplication.timeSinceStartup - began:0} s, closed {cards} cards, longest wait between bins {worst:0} s");
    }

    // ---------------------------------------------------------------- pictures, and the claims through real taps
    static readonly (int w, int h)[] Sizes = { (1179, 2556), (1080, 1920), (1920, 1080) };
    static string dir; static Camera uiCam; static int w, h;
    static IEnumerator<int> ShotRun()
    {
        dir = Env("PLAY_SHOTS", Path.Combine(Path.GetTempPath(), "progress")); Directory.CreateDirectory(dir);
        var g = Game.I; var ui = UI.I;
        Time.captureDeltaTime = 1f / 30f; g.AutoPlay = false;
        typeof(UI).GetMethod("StartGame", F).Invoke(ui, null);
        uiCam = new GameObject("uicam").AddComponent<Camera>(); uiCam.clearFlags = CameraClearFlags.Depth; uiCam.cullingMask = 1 << 5; uiCam.orthographic = true; uiCam.enabled = false; uiCam.nearClipPlane = 0.1f;
        string[] tabs = { "road", "skills", "trophies", "weekly" };
        foreach (var size in Sizes)
        {
            (w, h) = size; string tag = w + "x" + h + "_";
            PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "shot");
            yield return 60;
            string keep = JsonUtility.ToJson(Meta.D);
            Meta.D.welcome = false;
            for (int i = 0; i < 4; i++) { ui.CloseModal(); yield return 30; }
            typeof(Game).GetProperty("DropReady").SetValue(g, true); yield return 45; Shot(tag + "hud");
            ui.ShowProgressWelcome(); yield return 30; Shot(tag + "welcome");
            for (int t = 0; t < 4; t++) { ui.OpenProgress(t); yield return 30; Shot(tag + tabs[t]); }
            // tap what a player taps: one level, then all of them; a trophy; a skill; a weekly goal
            double cash = g.Money, each = g.LevelCash; int road = Meta.D.road;
            ui.OpenProgress(0); yield return 20; Tap("CLAIM"); yield return 2;
            Debug.Log($"[OUT] {tag} one level: road {road} to {Meta.D.road}, cash +{g.Money - cash:0} (card said {each:0})");
            Tap("CLAIM ALL"); yield return 30; Debug.Log($"[OUT] {tag} all levels: road {Meta.D.road} of {Meta.Level}, points {Meta.Points}"); Shot(tag + "road_claimed");
            ui.OpenProgress(1); yield return 20; int p = Meta.Points; Tap("LEARN"); yield return 2; Tap("LEARN"); yield return 20; Debug.Log($"[OUT] {tag} learned: points {p} to {Meta.Points}, {Meta.Perks[0].name} rank {Meta.Rank(0)}"); Shot(tag + "skills_part");
            ui.OpenProgress(2); yield return 20; int medals = Meta.TiersClaimed; Tap("CLAIM\n"); yield return 2; Debug.Log($"[OUT] {tag} trophy: medals {medals} to {Meta.TiersClaimed}, pay x{Meta.PayMult:0.00}"); Tap("CLAIM ALL"); yield return 20; Shot(tag + "trophies_claimed");
            var wk = Meta.ThisWeek; wk.prog[0] = wk.goal[0]; wk.prog[1] = wk.goal[1] / 2; cash = g.Money; each = g.WeeklyCash;
            ui.OpenProgress(3); yield return 20; Shot(tag + "weekly_ready"); Tap("CLAIM\n"); yield return 20; Debug.Log($"[OUT] {tag} weekly: claimed {wk.claimed[0]}, cash +{g.Money - cash:0} (card said {each:0})"); Shot(tag + "weekly_claimed");
            ui.CloseModal(); JsonUtility.FromJsonOverwrite(keep, Meta.D); Meta.Init(); Meta.D.welcome = false; yield return 20;
            Meta.AddXp(Meta.XpFor(Meta.Level + 1) - Meta.D.xp);
            for (int i = 0; i < 60; i++) { if (ui.Blocking) ui.CloseModal(); if (ui.Celebrating) break; yield return 2; }
            yield return 25; Shot(tag + "levelup"); yield return 100;
        }
    }

    // presses the first visible button whose label starts with this
    static void Tap(string label)
    {
        foreach (var b in UI.I.GetComponentsInChildren<UnityEngine.UI.Button>())
        {
            var t = b.GetComponentInChildren<UnityEngine.UI.Text>();
            if (t && (label == "CLAIM" ? t.text == label : t.text.StartsWith(label))) { b.onClick.Invoke(); return; }
        }
        Debug.Log("[OUT] FAIL no button " + label.Trim());
    }

    static void Shot(string name)
    {
        var canvas = UI.I.GetComponent<Canvas>();
        foreach (var t in UI.I.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
        var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
        var cam = Game.I.Cam; int mask = cam.cullingMask;
        cam.cullingMask = mask & ~(1 << 5); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; cam.cullingMask = mask;
        uiCam.targetTexture = rt;
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = uiCam; canvas.planeDistance = 10;
        Canvas.ForceUpdateCanvases();
        uiCam.Render();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; uiCam.targetTexture = null;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        RenderTexture.active = null; UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(tex);
    }
}
