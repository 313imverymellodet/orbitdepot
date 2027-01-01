using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum TutStep { Move, TakePallet, StorePallet, GrabCartons, Restock, Pick, DropTotes, Pack, TakeParcels, Sort, TakeBin, Ship, Collect, Buy, Done }

[Serializable]
public class SaveData
{
    public int depot;
    public double money, lifetime, rate;
    public List<string> done = new List<string>();
    public List<string> padIds = new List<string>();
    public List<double> padPaid = new List<double>();
    public int lvSpeed, lvCap, lvProfit, lvStaff;
    public long last;
    public int tut, quest;
    public bool muted;
    public int shipped, packed, pShipped, opened;
    public double pEarned;
    // live floor state
    public int loose, rackStock, orders, chute, cart, infeed, outfeed;
    public List<int> ready = new List<int>(), bulk = new List<int>(), bins = new List<int>();
    public List<int> hands = new List<int>();     // carried items (type); bulky ones store their box count in handLoad
    public int handLoad;
    public double cashPile;
    public float powerLeft, powerCd = -1f, rushLeft;
    public float px, pz; public bool hasPos;
    // daily reward: the local day it was last claimed (days since 2000-01-01, 0 = never) and that day's slot 0-6
    public int dailyDay, dailyStreak, streakSaved;   // streakSaved: the day a missed day was rescued
    // daily missions: the day they were dealt, then one entry per mission
    public int mDay; public bool mBonus;
    public List<int> mKind = new List<int>();
    public List<double> mGoal = new List<double>(), mProg = new List<double>();
    public List<bool> mClaimed = new List<bool>();
    public int videos, offerVideos, offerDay;   // videos watched by choice, and when NO ADS was last offered
    public int powerUses;     // Power Pack activations: the first is free, the first few come with a hint
    public double rateSlow;   // income per second over ~3 minutes (0 = not known yet): steadies the lump rewards
    public MetaData meta = new MetaData();   // depot level, skills, trophies, weekly goals (Meta.cs)
}

// ORBIT DEPOT: run a fulfilment floor on a space station. Receive, store, restock, pick, pack, sort, ship.
public partial class Game : MonoBehaviour
{
    public static Game I;

    // ------------------------------------------------ depots (prestige)
    // A depot is a theme: deck colours, the ground behind the back wall, the light, the props out there and the floor wordmark.
    // Props sit at ground level outside the deck (x, z); the trucks drive x = +-10.5 from z 13 to 28, so nothing stands within 2 of that.
    struct Prop { public string model; public float size, x, z, yaw; }
    static Prop P(string model, float size, float x, float z, float yaw = 0) => new Prop { model = model, size = size, x = x, z = z, yaw = yaw };
    struct Depot
    {
        public string name; public Color floorA, floorB, line, accent, sky, wall;
        public Color groundA, groundB, cracks;                 // ground noise from A to B; cracks (alpha 0 = none) are fracture lines drawn over it
        public float groundGrain, groundGloss; public int groundSeed, craters; public Vector2 groundTiling;
        public Color sun; public float sunPitch, sunYaw, sunPower, shadow;
        public Color ambSky, ambSide, ambGround;
        public Color rock, rockLight, rockDark, crystal;       // the Space kit's rock and crystal materials, repainted to belong on this ground
        public float crystalGlow;
        public string mark, markSub; public Color markTint;    // the wordmark painted on the floor
        public Prop[] props;
    }
    static readonly Depot[] Depots =
    {
        // grey regolith and craters under a high, cool sun: the lander, the garage and the landing pads
        new Depot { name = "LUNA DEPOT", floorA = Kit.Hex("#43536f"), floorB = Kit.Hex("#3e4d68"), line = Kit.Hex("#56688a"), accent = Kit.Hex("#ffc93c"), sky = Kit.Hex("#070b18"), wall = Kit.Hex("#1a2540"),
            groundA = Kit.Hex("#30364a"), groundB = Kit.Hex("#49506a"), groundGrain = 0.04f, groundGloss = 0.05f, groundSeed = 7, craters = 10, groundTiling = new Vector2(8, 3),
            sun = Kit.Hex("#eef3ff"), sunPitch = 58, sunYaw = -28, sunPower = 0.9f, shadow = 0.5f,
            ambSky = Kit.Hex("#8a9cc8") * 0.75f, ambSide = Kit.Hex("#5a6a90") * 0.6f, ambGround = Kit.Hex("#1a2238") * 0.6f,
            rock = Kit.Hex("#474e68"), rockLight = Kit.Hex("#535a76"), rockDark = Kit.Hex("#232838"),
            mark = "ORBIT DEPOT", markSub = "FULFILLMENT FLOOR", markTint = Color.white,
            props = new[]
            {
                P("Base/landingpad_large", 7f, -10.5f, 16f), P("Base/landingpad_large", 7f, 10.5f, 16f),
                P("Base/basemodule_garage", 6f, 0, 18f, 180), P("Base/structure_tall", 3f, -3.5f, 14.5f), P("Base/solarpanel", 3f, 4f, 14.8f, 20),
                P("Base/containers_C", 3.2f, -17.5f, 14f, 90), P("Base/containers_D", 3.2f, 17.5f, 13.5f, -90),
                P("Base/rocks_A", 4f, -19f, 20f), P("Base/lander_B", 4f, 16f, 21f, 30),
                P("Space/crater", 3.4f, -6f, 22.6f, 40), P("Space/craterLarge", 4.2f, 5.8f, 23.6f),   // real rims in the strip you can see, not only painted ones
            } },
        // rust regolith and boulders under a low, warm sun that throws long shadows: a rover, the big dish, fuel barrels
        new Depot { name = "MARS HUB", floorA = Kit.Hex("#5a4b52"), floorB = Kit.Hex("#54464c"), line = Kit.Hex("#73606a"), accent = Kit.Hex("#ff8a3c"), sky = Kit.Hex("#160810"), wall = Kit.Hex("#2e1d26"),
            groundA = Kit.Hex("#7a3e2a"), groundB = Kit.Hex("#a85f3a"), groundGrain = 0.03f, groundGloss = 0.05f, groundSeed = 23, craters = 0, groundTiling = new Vector2(7, 3),
            sun = Kit.Hex("#ffdcb4"), sunPitch = 36, sunYaw = -56, sunPower = 1.15f, shadow = 0.55f,
            ambSky = Kit.Hex("#c4a696") * 0.75f, ambSide = Kit.Hex("#8c5c4c") * 0.6f, ambGround = Kit.Hex("#3a1c16") * 0.6f,
            rock = Kit.Hex("#9c5034"), rockLight = Kit.Hex("#b96546"), rockDark = Kit.Hex("#6e3422"),
            mark = "MARS HUB", markSub = "RED PLANET FREIGHT", markTint = Kit.Hex("#ffcfae"),
            props = new[]
            {
                P("Base/landingpad_large", 7f, -10.5f, 16f), P("Base/landingpad_large", 7f, 10.5f, 16f),
                P("Space/satelliteDish_large", 5.2f, -3.6f, 15.2f, 205),   // tall enough to stand over the back wall
                P("Space/rover", 2.6f, 2.6f, 19.4f, -35), P("Space/barrels", 2.2f, -0.9f, 18.3f, 15),
                P("Space/rock_largeA", 4.6f, -5.6f, 22.3f, 20), P("Space/rock_largeB", 4.8f, 5.6f, 23.2f, 75),
                P("Space/rock_largeA", 4f, 15.6f, 19.2f, 160), P("Space/rock_largeB", 4.4f, -16f, 19.6f, -50),
                P("Space/rocks_smallA", 3f, 0.6f, 22.4f),
                P("Base/containers_C", 3.2f, -17.5f, 14f, 90), P("Base/containers_D", 3.2f, 17.5f, 13.5f, -90),
            } },
        // pale ice with fracture lines under a high, cold light: glowing cyan crystals and a domed hangar
        new Depot { name = "EUROPA PORT", floorA = Kit.Hex("#3f5a66"), floorB = Kit.Hex("#3a5460"), line = Kit.Hex("#557784"), accent = Kit.Hex("#5ce1ff"), sky = Kit.Hex("#030d14"), wall = Kit.Hex("#163038"),
            groundA = Kit.Hex("#7696ab"), groundB = Kit.Hex("#9cb8c6"), cracks = Kit.A(Kit.Hex("#3f6f93"), 0.55f), groundGrain = 0.022f, groundGloss = 0.12f, groundSeed = 41, craters = 0, groundTiling = new Vector2(5, 2),
            sun = Kit.Hex("#d2e6ff"), sunPitch = 64, sunYaw = -16, sunPower = 0.85f, shadow = 0.45f,
            ambSky = Kit.Hex("#88bbd9") * 0.75f, ambSide = Kit.Hex("#4a7f99") * 0.6f, ambGround = Kit.Hex("#10303c") * 0.6f,
            rock = Kit.Hex("#4f7fa0"), rockLight = Kit.Hex("#cfeaf6"), rockDark = Kit.Hex("#3b6482"), crystal = Kit.Hex("#2fd8ff"), crystalGlow = 0.5f,
            mark = "EUROPA PORT", markSub = "ICE MOON FREIGHT", markTint = Kit.Hex("#c4f1ff"),
            props = new[]
            {
                P("Base/landingpad_large", 7f, -10.5f, 16f), P("Base/landingpad_large", 7f, 10.5f, 16f),
                P("Space/hangar_roundA", 6f, -0.4f, 19f, 180),
                P("Space/rock_crystalsLargeA", 5.4f, 5f, 15f, 30),       // crystal tips show over the back wall
                P("Space/satelliteDish", 3.4f, -4.2f, 14.8f, 200),
                P("Space/rock_crystalsLargeA", 4.8f, -5.6f, 22.2f, 200), P("Space/rock_crystals", 4.4f, 5.6f, 22.6f, 80),
                P("Space/rock_crystalsLargeA", 4f, 15.4f, 19.2f, 110), P("Space/rock_crystals", 4.2f, -15.8f, 19.8f, 250),
                P("Space/rocks_smallA", 3f, 1f, 24.4f),
                P("Base/containers_C", 3.2f, -17.5f, 14f, 90), P("Base/containers_D", 3.2f, 17.5f, 13.5f, -90),
            } },
    };
    public int DepotIndex => Save.depot % Depots.Length;   // 0 Luna, 1 Mars, 2 Europa; later depots loop these three
    Depot D => Depots[DepotIndex];
    public string DepotName => D.name + (Save.depot >= Depots.Length ? " " + (Save.depot / Depots.Length + 1) : "");

    // ------------------------------------------------ state
    public SaveData Save;
    public Camera Cam;
    public Player Player;
    public InboundDock Dock;
    public BulkStorage Bulk;
    public PickRack Rack;
    public PackLine Pack;
    public Sorter Sort;
    public OutboundDock Out;
    public PowerPack Power;
    public readonly List<Worker> Workers = new List<Worker>();
    readonly List<Pad> pads = new List<Pad>();
    Transform world;
    Light sun;

    public double Money => Save.money;
    public double DepotMult => Math.Pow(4, Save.depot);
    public double BillValue => 5 * DepotMult;
    public bool AutoBank => Save.done.Contains("autobank");
    bool Express => Save.done.Contains("express");
    public double BoxPrice => 8 * DepotMult * (1 + 0.2 * Save.lvProfit) * (PowerLeft > 0 ? 2 : 1) * (Express ? 1.25 : 1) * (RushLeft > 0 ? 1.5 : 1) * Meta.PayMult;
    public float MoveSpeed => 4.6f * (1f + 0.1f * Save.lvSpeed) * Meta.WalkMult;
    public int Capacity => 4 + 2 * Save.lvCap + Meta.CarryBonus;
    public float StaffSpeed => (1f + 0.2f * Save.lvStaff) * Meta.CrewMult;
    public float CrewSpeed => Save.done.Contains("crew2") ? 1.7f : 1f;
    public int TruckBonus => Save.done.Contains("crew2") ? 4 : 0;
    public float TruckInterval => (Save.done.Contains("crew2") ? 7f : 12f) / Meta.TruckMult;
    public float PickTime => 0.42f;
    public float PackSpeed => 1.15f * (PowerLeft > 0 ? 2f : 1f) * Meta.PackMult;
    public float SortTime => 0.32f;
    public int Orders;
    public float RushLeft;
    float rushT = 160f, orderT = 2f;

    public bool AutoPlay, Dev;
    public Zone TerminalZone;
    public string Hint, HintCode;
    public Color HintColor = Kit.Hex("#ffc93c");
    public Vector3? ArrowTarget;
    public double IncomePerMin => Save.rate * 60;
    // Lump rewards (offline pay, daily reward, missions, supply drop) are sized from the steadier of the two averages,
    // so one lucky half-minute can't inflate them. The HUD readout stays on the fast one.
    double LumpRate => Save.rateSlow > 0 ? Math.Min(Save.rate, Save.rateSlow * 1.2) : Save.rate;
    double LumpPerMin => LumpRate * 60;
    public int PadsTotal => padDefs != null ? padDefs.Count - 1 : 1;
    public int PadsDone { get { int n = 0; if (padDefs != null) foreach (var d in padDefs) if (d.id != "newdepot" && Save.done.Contains(d.id)) n++; return n; } }
    public float ExpansionProgress => Mathf.Clamp01(PadsDone / (float)Mathf.Max(1, PadsTotal));
    public float PowerLeft, PowerCooldown;
    public bool PowerReady => Power && PowerLeft <= 0 && PowerCooldown <= 0;
    public bool PowerFree => Save.powerUses == 0;   // the first Power Pack is on the house: no card, no video

    float saveT, rateT, autoBuyT;
    double earnedThisSecond;
    bool dirty, launching, restoring, hadSave;
    static readonly int[] UpgradeMax = { 6, 8, 10, 6 };

    struct PadDef { public string id; public double cost; public Vector3 pos; public string label, desc; public Action build; }
    List<PadDef> padDefs;

    // ======================================================================
    void Awake()
    {
        I = this;
        Application.targetFrameRate = -1;
        Mobile.Init();   // phones: native refresh rate (Android otherwise caps at 30), screen stays awake
        MelloSplash.Then(Ads.Init);   // after the studio sign (the consent and tracking prompts would cover it). Play build: AdMob rewarded + the Remove Ads pass (no-op elsewhere)
        QualitySettings.shadowDistance = 45f; QualitySettings.shadowCascades = 1;
        QualitySettings.shadowResolution = ShadowResolution.Medium; QualitySettings.antiAliasing = 2;

        Load();
        var url = Application.absoluteURL;
        Dev = url.Contains("dev=1") && (url.Contains("://localhost") || url.Contains("://127.0.0.1"));
        DevCam.Install(Dev);
        AutoPlay = url.Contains("bot=1") || TestSave != null;
        if (Dev && url.Contains("fresh=1")) Save = new SaveData();
        Meta.Init();
        var sm = System.Text.RegularExpressions.Regex.Match(url, @"speed=(\d+)");
        if (Dev && sm.Success) Time.timeScale = Mathf.Clamp(int.Parse(sm.Groups[1].Value), 1, 8);
        gameObject.AddComponent<Sfx>();
        Sfx.I.SetMuted(Save.muted);
        new GameObject("WebBridge").AddComponent<WebBridge>();

        Cam = Camera.main;
        Cam.fieldOfView = 38f; Cam.nearClipPlane = 0.5f; Cam.farClipPlane = 140f;
        Cam.clearFlags = CameraClearFlags.SolidColor;
        camBase = Cam.transform.position;

        sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(58, -28, 0);
        sun.shadows = LightShadows.Hard; sun.shadowStrength = 0.5f; sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.3f;
        sun.intensity = 0.9f; sun.color = Kit.Hex("#eef3ff");

        new GameObject("UI").AddComponent<UI>().Init();
        BuildWorld();
        RestoreState();
        if (hadSave && !OfflineEarnings()) Toast("WELCOME BACK, BOSS!");
        WebBridge.Ready();
        WebBridge.Gameplay(true);
    }

    // ======================================================================
    // Save / load
    void Load()
    {
        SaveData a = Parse(PlayerPrefs.GetString("od_save", "")), b = Parse(WebBridge.LoadMirror("od_save"));
        Save = a == null ? b : b == null ? a : (b.last > a.last ? b : a);
        if (TestSave != null) Save = Parse(TestSave);
        if (Save == null) Save = new SaveData();
        hadSave = Save.lifetime > 0 || Save.done.Count > 0 || Save.depot > 0;
    }

    static SaveData Parse(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonUtility.FromJson<SaveData>(json); } catch { return null; }
    }

    public void Persist()
    {
        if (Save == null || launching) return;
        Snapshot();
        Save.last = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var json = JsonUtility.ToJson(Save);
        if (TestSave != null) { TestSave = json; dirty = false; return; }
        PlayerPrefs.SetString("od_save", json);
        PlayerPrefs.Save();
        WebBridge.SaveMirror("od_save", json);
        dirty = false;
    }

    static List<int> Loads(ItemStack s) { var l = new List<int>(); for (int i = 0; i < s.Count; i++) l.Add(s.At(i).GetComponent<Payload>().Count); return l; }

    void Snapshot()
    {
        if (!world) return;
        Save.loose = Dock.Loose.Count;
        Save.ready = Loads(Dock.Ready);
        Save.bulk = Loads(Bulk.Slots);
        Save.rackStock = Rack.Stock; Save.orders = Orders;
        Save.chute = Sort.Chute.Count; Save.cart = Pack.Cart.Count;
        var po = Pack.SaveString().Split(','); Save.infeed = int.Parse(po[0]); Save.outfeed = int.Parse(po[1]);
        Save.bins.Clear(); foreach (var b in Sort.Bins) Save.bins.Add(b ? b.GetComponent<Payload>().Count : 0);
        Save.hands.Clear(); Save.handLoad = 0;
        foreach (var t in Player.Stack.Types()) Save.hands.Add((int)t);
        if (!Player.Stack.Empty && Items.Bulky(Player.Stack.TopType)) Save.handLoad = Player.Stack.Top.GetComponent<Payload>().Count;
        Save.cashPile = Out.Cash.Value;
        Save.powerLeft = PowerLeft; Save.powerCd = PowerCooldown; Save.rushLeft = RushLeft;
        Save.px = Player.transform.position.x; Save.pz = Player.transform.position.z; Save.hasPos = true;
    }

    void RestoreState()
    {
        if (!hadSave)
        {
            // a fresh floor: a pallet waiting at the dock and orders already coming in, so the first seconds have something to do
            AddPallets(Dock.Ready, new List<int> { 8 });
            for (int i = 0; i < 6; i++) Dock.Loose.AddInstant(Item.Carton);
            Orders = 6;
            return;
        }
        for (int i = 0; i < Save.loose && i < Dock.LooseCap; i++) Dock.Loose.AddInstant(Item.Carton);
        AddPallets(Dock.Ready, Save.ready);
        AddPallets(Bulk.Slots, Save.bulk, 1);   // storage can hold one over (see BulkStorage)
        Rack.Stock = Mathf.Clamp(Save.rackStock, 0, Rack.Cap + 40);
        Orders = Mathf.Clamp(Save.orders, 0, 40);
        for (int i = 0; i < Save.chute; i++) Sort.Chute.AddInstant(Item.Parcel);
        for (int i = 0; i < Save.cart && i < Pack.Cart.Capacity; i++) Pack.Cart.AddInstant(Item.Parcel);
        Pack.Restore(Save.infeed, Save.outfeed);
        for (int i = 0; i < 4 && i < Save.bins.Count; i++) { if (Sort.Bins[i]) ItemPool.Release(Item.Gaylord, Sort.Bins[i]); Sort.NewBin(i, Save.bins[i]); }
        foreach (var h in Save.hands)
        {
            if (!Enum.IsDefined(typeof(Item), h)) continue;
            var it = (Item)h;
            if (!Player.Stack.CanAccept(it)) continue;
            Player.Stack.AddInstant(it);
            if (Items.Bulky(it)) Player.Stack.Top.GetComponent<Payload>().Set(Save.handLoad);
        }
        if (Save.cashPile > 0) Out.Cash.Deposit(Save.cashPile, Out.Cash.transform.position + Vector3.up);
        if (Save.powerCd >= 0) { PowerLeft = Save.powerLeft; PowerCooldown = Save.powerCd; }
        RushLeft = Save.rushLeft;
        if (Save.hasPos)
        {
            // A spot that was open floor when the game was saved can be inside something built since (the break corner in 1.1)
            var at = new Vector3(Mathf.Clamp(Save.px, -14f, 14f), 0, Mathf.Clamp(Save.pz, -10f, 10f));
            if (!NavGrid.Walkable(at)) at = NavGrid.Snap(at);
            Player.Teleport(at);
        }
    }

    static void AddPallets(ItemStack s, List<int> loads, int over = 0)
    {
        foreach (var n in loads)
        {
            if (s.Count >= s.Capacity + over || n <= 0) continue;
            s.AddInstant(Item.Pallet);
            s.Top.GetComponent<Payload>().Set(n);
        }
    }

    // Play build: a call, notification shade or the home button pauses the floor
    // (not while a rewarded video has the screen: that focus loss is the ad, not the player leaving)
    void OnApplicationPause(bool p) { if (p) Leave(); else Return(); }
    void OnApplicationFocus(bool f) { if (!f) Leave(); else Return(); }
    bool away;
    float systemPromptUntil;
    void Leave()
    {
        Persist();
        if (!Mobile.Native || Ads.Showing || Time.unscaledTime < systemPromptUntil) return;   // a rewarded video or iOS's permission prompt takes focus too: that's not leaving
        away = true;
        ScheduleReminders();
        if (UI.I) UI.I.Pause();
    }
    void Return()
    {
        if (!away) return;
        away = false;
        Mobile.CancelNotifications();
        OfflineEarnings();   // the app was only suspended: Awake won't run again to pay this
    }
    void OnApplicationQuit() => Persist();

    public void SavePad(string id, double paid)
    {
        int i = Save.padIds.IndexOf(id);
        if (i < 0) { Save.padIds.Add(id); Save.padPaid.Add(paid); } else Save.padPaid[i] = paid;
        dirty = true;
    }
    double PadPaid(string id) { int i = Save.padIds.IndexOf(id); return i < 0 ? 0 : Save.padPaid[i]; }

    bool OfflineEarnings()
    {
        if (Save.last <= 0 || Save.rate <= 0) return false;
        double away = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Save.last;
        if (away < 90) return false;
        double amount = Math.Floor(LumpRate * Math.Min(away, Meta.OfflineHours * 3600) * Meta.OfflineShare);
        if (amount < 5) return false;
        offlineOwed += amount; offlineAway += away;
        return true;
    }

    // Opened from Update once nothing else is up: Modal would close (and lose) a daily card or an earlier welcome-back.
    double offlineOwed, offlineAway;
    void ShowOffline()
    {
        double amount = offlineOwed, away = offlineAway;
        offlineOwed = offlineAway = 0;
        string span = away >= 3600 ? (away / 3600).ToString("0.#") + "h" : Math.Round(away / 60) + " min";
        string body = "Your crew kept shipping for " + span + ".\nYou earned " + Kit.Money(amount) + "!";
        if (WebBridge.AdsAvailable)
            UI.I.Confirm("WELCOME BACK!", body, "COLLECT", () => AddMoney(amount, true, true),
                "COLLECT 2× (" + Kit.Money(amount * 2) + ")", () => Rewarded("ad_offline2x", ok => { AddMoney(ok ? amount * 2 : amount, true, true); }));
        else UI.I.Confirm("WELCOME BACK!", body, "COLLECT", () => AddMoney(amount, true, true));
    }

    // ======================================================================
    // Daily reward: a 7-day streak that pays minutes of current income (day 7 adds a 5-minute Power Pack).
    // Missing a day starts the streak over; after day 7 it starts again at day 1.
    static readonly int[] DailyMinutes = { 3, 4, 5, 6, 8, 10, 15 };
    const float DailyPowerSecs = 300f;
    int dailyShownOn;   // the day the card last opened, so an app left in memory overnight still offers the next one
    static int Today => (int)(DateTime.Now.Date - new DateTime(2000, 1, 1)).TotalDays;
    bool DailyForced => Dev && Application.absoluteURL.Contains("daily=1");   // local dev builds: preview the card
    // One new thing at a time: the daily card and the DAILY hub wait for the first quest.
    // Anyone who already had them (a claimed reward, dealt missions, another depot) keeps them.
    bool DailyUnlocked => Save.tut >= (int)TutStep.Done && (Save.quest >= 1 || Save.dailyDay > 0 || Save.mDay > 0 || Save.opened > 0 || Save.depot > 0);
    float dailyQuietT;   // unscaled seconds the card holds back so it never lands on top of a quest banner
    public bool DailyReady => DailyForced || DailyUnlocked && dailyQuietT <= 0 && Today > Save.dailyDay;
    int DailySlot => SlotOn(Today);
    // the streak slot a claim on that day would get: the next one if the last claim was the day before, else day 1
    int SlotOn(int day) => Save.dailyDay > 0 && (day - Save.dailyDay == 1 || day - Save.dailyDay == 2 && Save.streakSaved == day) ? (Save.dailyStreak + 1) % 7 : 0;

    double DailyAmount(int slot) => Math.Round(Math.Max(60 * DepotMult * (slot + 1), LumpPerMin * DailyMinutes[slot]));

    void OpenDaily()
    {
        int slot = DailySlot;
        var amounts = new double[7];
        for (int i = 0; i < 7; i++) amounts[i] = DailyAmount(i);
        UI.I.OpenDaily(slot, amounts, "+ " + Mathf.RoundToInt(DailyPowerSecs / 60) + " MIN POWER PACK (2× PAY)", WebBridge.AdsAvailable, doubled =>
        {
            if (doubled) Rewarded("ad_daily2x", ok => ClaimDaily(slot, amounts[slot] * (ok ? 2 : 1)));
            else ClaimDaily(slot, amounts[slot]);
        });
    }

    // amount: what the card showed (the income rate it came from can drop while the card or a video is up)
    void ClaimDaily(int slot, double amount)
    {
        bool first = Save.dailyDay == 0;
        Save.dailyDay = Today; Save.dailyStreak = slot;
        Meta.OnDay();
        AddMoney(amount, true, true);
        if (slot == 6) PowerLeft = Mathf.Max(PowerLeft, DailyPowerSecs);
        Sfx.I.Claim();
        UI.I.Celebrate("DAY " + (slot + 1) + " REWARD", "+" + Kit.Money(amount), slot == 6 ? "Streak complete! Power Pack for 5 minutes" : "Come back tomorrow for day " + (slot + 2), Kit.Hex("#FFC93C"));
        WebBridge.Event("daily_" + (slot + 1));
        Persist();
        if (slot == 2) AskForReview();
        if (first)   // asked once, right after the first reward, so the reminders make sense
        {
            systemPromptUntil = Time.unscaledTime + 3f;
            Mobile.RequestNotifications();
        }
    }

    // Local reminders: the crew's offline earnings hit their cap (3 to 6 hours), and the next daily reward.
    void ScheduleReminders()
    {
        Mobile.CancelNotifications();
        if (Save.tut < (int)TutStep.Done) return;
        if (Save.rate > 0) Mobile.Notify("dock", "The outbound dock is full!", "Your crew at " + DepotName + " shipped for " + Meta.OfflineHours + " hours while you were away. Come collect the cash.", Meta.OfflineHours * 3600);
        NotifyComeback();
        if (!DailyUnlocked) return;   // no "reward is ready" for a card that can't open yet
        var now = DateTime.Now;
        var at = now.Date.AddDays(Today > Save.dailyDay ? 0 : 1).AddHours(10);   // 10am on the day the next reward unlocks
        if (at < now.AddMinutes(30)) at = now.Date.AddHours(19) > now.AddMinutes(30) ? now.Date.AddHours(19) : now.Date.AddDays(1).AddHours(10);
        int next = SlotOn(Today + (at.Date - now.Date).Days);
        Mobile.Notify("daily", "Day " + (next + 1) + " reward is ready", next == 6 ? "Claim the big one: cash plus a 5-minute Power Pack." : "Clock in and keep your ORBIT DEPOT streak going.", (int)(at - now).TotalSeconds);
    }

    // ======================================================================
    // Economy
    // lumpSum (offline pay, daily reward): counted as earned, but left out of the income rate that sizes the next payouts
    public void AddMoney(double v, bool earned, bool lumpSum = false)
    {
        Save.money = Math.Max(0, Save.money + v);
        if (earned && v > 0) { Save.lifetime += v; Save.pEarned += v; if (!lumpSum) { earnedThisSecond += v; Progress(MissionType.Earn, v); } UI.I.PunchMoney(); }
        dirty = true;
    }

    public void Shipped(int boxes, double pay)
    {
        Save.pShipped += boxes;
        Progress(MissionType.Ship, boxes);
        WebBridge.Event("ship_bin", boxes);
        dirty = true;
    }

    public double UpgradeCost(int kind)
    {
        double[] b = { 40, 50, 90, 150 };
        int lv = kind switch { 0 => Save.lvSpeed, 1 => Save.lvCap, 2 => Save.lvProfit, _ => Save.lvStaff };
        return Math.Round(b[kind] * DepotMult * Math.Pow(1.85, lv));
    }

    public double CheapestUpgrade(out int kind)
    {
        kind = -1; double best = double.MaxValue;
        int[] lv = { Save.lvSpeed, Save.lvCap, Save.lvProfit, Save.lvStaff };
        for (int k = 0; k < (Workers.Count > 1 ? 4 : 3); k++)
            if (lv[k] < UpgradeMax[k] && UpgradeCost(k) < best) { best = UpgradeCost(k); kind = k; }
        return best;
    }
    public int StaffCount => Workers.Count - 1;   // ELI the dock crew is always there

    public void RequestPower()
    {
        if (!PowerReady) return;
        if (!WebBridge.AdsAvailable) { GrantPower(60f, 240f); return; }
        if (PowerFree) { WebBridge.Event("power_free"); GrantPower(75f, 180f); return; }   // same boost a video gives, straight away
        void Watch() => Rewarded("ad_power", ok => { if (ok) GrantPower(75f, 180f); });
        if (WebBridge.AdFree) { Watch(); return; }
        UI.I.Confirm("POWER PACK", "2× packing and 2× pay for " + (75 + Meta.PowerSecs) + " seconds.", "NO THANKS", null, "POWER UP", Watch);   // a video only ever follows a tap
    }

    void GrantPower(float secs, float cooldown)
    {
        PowerLeft = secs + Meta.PowerSecs; PowerCooldown = cooldown;
        Save.powerUses++; dirty = true;
        Sfx.I.LevelUp();
        Burst(Power.transform.position, Kit.Hex("#ff5c9a"));
        UI.I.FloatText(Player.transform.position + Vector3.up * 2.6f, "POWER PACK!  2× PACKING · 2× PAY", Kit.Hex("#ff8ac0"), 54);
    }

    // ======================================================================
    // World
    static Material steel, rackBlue, rackOrange, shelf, wallMat, trimMat, glowMat;
    static Material M(ref Material m, Color c, float g = 0.3f, bool emit = false)
    {
        if (!m) { m = new Material(Shader.Find("Standard")) { color = c }; m.SetFloat("_Glossiness", g); if (emit) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 0.8f); } }
        return m;
    }

    GameObject Box(Transform p, Vector3 pos, Vector3 size, Material m, bool collider = false)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos; go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        if (!collider) Destroy(go.GetComponent<Collider>());
        return go;
    }

    // A Kenney / KayKit model scaled so its longest footprint side is `size`.
    GameObject Fit(string path, float size, Transform p, Vector3 pos, float yaw = 0, bool collider = false)
    {
        var go = Kit.Spawn(path, 1f, null);
        var b = Kit.WorldBounds(go);
        float s = size / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * s;
        if (collider) { var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, b.size.y * 0.5f, 0); bc.size = b.size; }
        return go;
    }

    void Collide(Vector3 center, Vector3 size) { var w = new GameObject("block"); w.transform.SetParent(world, false); w.transform.localPosition = center; var b = w.AddComponent<BoxCollider>(); b.size = size; }

    LineRenderer Outline(Vector3 min, Vector3 max, Color c, float width = 0.07f)
    {
        var go = new GameObject("outline"); go.transform.SetParent(world, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = Kit.UnlitAlpha; lr.loop = true; lr.positionCount = 4; lr.widthMultiplier = width; lr.useWorldSpace = true;
        lr.alignment = LineAlignment.TransformZ; go.transform.rotation = Quaternion.Euler(90, 0, 0);
        lr.startColor = lr.endColor = c;
        lr.SetPositions(new[] { new Vector3(min.x, 0.03f, min.z), new Vector3(max.x, 0.03f, min.z), new Vector3(max.x, 0.03f, max.z), new Vector3(min.x, 0.03f, max.z) });
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return lr;
    }

    void Dashes(Vector3 a, Vector3 b, Color c, float dash = 0.55f, float gap = 0.45f)
    {
        var d = b - a; float len = d.magnitude; var dir = d / len;
        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        for (float u = 0; u < len; u += dash + gap)
        {
            var q = Kit.FloorQuad("dash", null, c, 1f, world, a + dir * (u + dash * 0.5f), 0.022f);
            q.transform.localRotation = Quaternion.Euler(90, yaw, 0);
            q.transform.localScale = new Vector3(0.09f, Mathf.Min(dash, len - u), 1);
            q.sharedMaterial = LaneMat;
        }
    }
    static Material laneMat; Material LaneMat => laneMat ? laneMat : (laneMat = new Material(Kit.UnlitAlpha) { color = Kit.A(Kit.Hex("#ffd34d"), 0.75f) });

    void BuildWorld()
    {
        if (world) Destroy(world.gameObject);
        foreach (var w in Workers) if (w) Destroy(w.gameObject);
        Workers.Clear(); pads.Clear();
        world = new GameObject("World").transform;
        NavGrid.SetBounds(-14.8f, 14.8f, -10.8f, 10.6f);
        TerminalZone = null; Power = null;

        var d = D;
        Cam.backgroundColor = d.sky;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = d.ambSky;
        RenderSettings.ambientEquatorColor = d.ambSide;
        RenderSettings.ambientGroundColor = d.ambGround;
        sun.transform.rotation = Quaternion.Euler(d.sunPitch, d.sunYaw, 0);   // a lower sun = longer shadows
        sun.color = d.sun; sun.intensity = d.sunPower; sun.shadowStrength = d.shadow;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = d.sky;
        RenderSettings.fogStartDistance = 40f; RenderSettings.fogEndDistance = 95f;

        BuildShell(d);
        BuildFloorPaint(d);
        BuildInbound(d);
        BuildBulk();
        BuildRack();
        BuildPackLine();
        BuildSorter();
        BuildOutbound(d);

        Player = Player.Create(world, new Vector3(-4.6f, 0, 0.6f));
        Hire(Worker.Job.DockCrew, false);

        double m = DepotMult;
        padDefs = new List<PadDef>
        {
            // the first two builds are crew you can watch working the belt; ids never change (saves list them in Save.done)
            new PadDef { id = "packer", cost = 30, pos = new Vector3(9.5f, 0, -4.1f), label = "HIRE PACKER", desc = "KAI works the packing table nonstop", build = () => Hire(Worker.Job.Packer, true) },
            new PadDef { id = "picker", cost = 60, pos = new Vector3(1.8f, 0, 1.4f), label = "HIRE PICKER", desc = "JUNE picks orders and feeds the infeed", build = () => Hire(Worker.Job.Picker, true) },
            new PadDef { id = "upgrades", cost = 90, pos = new Vector3(-0.8f, 0, -8.4f), label = "UPGRADES", desc = "Speed, capacity, profit and crew upgrades", build = BuildTerminal },
            new PadDef { id = "power", cost = 140, pos = new Vector3(-5.2f, 0, -6.0f), label = "POWER PACK", desc = "Stand on it: 2x packing and 2x pay for a minute", build = BuildPower },
            new PadDef { id = "pally", cost = 220, pos = new Vector3(-7.2f, 0, 3.0f), label = "HIRE PALLY", desc = "Pallet jack bot: moves pallets from 01 to 02", build = () => Hire(Worker.Job.Pally, true) },
            new PadDef { id = "restock", cost = 320, pos = new Vector3(-7.4f, 0, -2.4f), label = "HIRE RESTOCKER", desc = "RIO keeps the pick rack full", build = () => Hire(Worker.Job.Restocker, true) },
            new PadDef { id = "rack2", cost = 450, pos = new Vector3(2.6f, 0, 6.0f), label = "TALLER RACK", desc = "48 pick slots instead of 32", build = BuildRackLevel },
            new PadDef { id = "sorter", cost = 600, pos = new Vector3(14.0f, 0, -4.4f), label = "HIRE SORTER", desc = "NOVA runs parcels from the cart to the sorter", build = () => Hire(Worker.Job.Sorter, true) },
            new PadDef { id = "forklift", cost = 800, pos = new Vector3(13.8f, 0, 3.0f), label = "HIRE FORKLIFT", desc = "FORK ships full bins out of dock 07", build = () => Hire(Worker.Job.Forklift, true) },
            new PadDef { id = "crew2", cost = 1000, pos = new Vector3(-6.8f, 0, 7.2f), label = "BIGGER TRUCKS", desc = "More cartons per truck, faster pallet building", build = () => { } },
            new PadDef { id = "autobank", cost = 1300, pos = new Vector3(5.6f, 0, 5.6f), label = "AUTO-PAY", desc = "Shipping pays straight into your wallet", build = () => { } },
            new PadDef { id = "express", cost = 1800, pos = new Vector3(-1.2f, 0, -3.6f), label = "EXPRESS ORDERS", desc = "50% more orders, +25% per box", build = () => { } },
            new PadDef { id = "newdepot", cost = 4000, pos = new Vector3(4.2f, 0, -9.6f), label = "OPEN " + Depots[(Save.depot + 1) % Depots.Length].name, desc = "A new floor where every box pays 4x", build = NextDepot },
        };
        for (int i = 0; i < padDefs.Count; i++) { var p = padDefs[i]; p.cost *= m; padDefs[i] = p; }
        restoring = true;
        foreach (var pd in padDefs) if (Save.done.Contains(pd.id) && pd.id != "newdepot") pd.build();
        restoring = false;
        RefreshPads();
        BuildDressing();   // GameDressing.cs: runs once the shell, stations and restored pads exist (first load and every new depot)
    }

    // ---------------------------------------------------------------- shell: deck, back wall with two dock doors, starfield
    void BuildShell(Depot d)
    {
        // none of this ever moves: it lives under one static root so its ~90 boxes draw as one batch per material
        var shell = new GameObject("Shell").transform; shell.SetParent(world, false);
        var floor = Box(shell, new Vector3(0, -0.1f, 0), new Vector3(30f, 0.2f, 22f), null);
        var fm = new Material(Shader.Find("Standard")) { mainTexture = Kit.Tiles(64, d.floorA, d.floorB, d.line) };
        fm.mainTextureScale = new Vector2(30f / 2f, 22f / 2f); fm.SetFloat("_Glossiness", 0.35f);
        floor.GetComponent<MeshRenderer>().sharedMaterial = fm;
        // deck edge
        var edge = M(ref trimMat, Kit.Hex("#2a3554"));
        Box(shell, new Vector3(0, -0.35f, -11.1f), new Vector3(30.4f, 0.5f, 0.2f), edge);
        Box(shell, new Vector3(-15.1f, -0.35f, 0), new Vector3(0.2f, 0.5f, 22.4f), edge);
        Box(shell, new Vector3(15.1f, -0.35f, 0), new Vector3(0.2f, 0.5f, 22.4f), edge);

        // back wall: dark panels, posts, a light strip, two dock openings
        var wm = new Material(Shader.Find("Standard")) { color = d.wall }; wm.SetFloat("_Glossiness", 0.2f);
        var post = M(ref steel, Kit.Hex("#8ea0c4"), 0.5f);
        var strip = new Material(Shader.Find("Standard")) { color = Color.white }; strip.EnableKeyword("_EMISSION"); strip.SetColor("_EmissionColor", Kit.Hex("#dfe9ff") * 1.1f);
        float[] gaps = { -10.5f, 10.5f };
        for (float x = -15f; x < 15f; x += 0.5f)
        {
            bool inGap = false; foreach (var g in gaps) if (Mathf.Abs(x + 0.25f - g) < 2.2f) inGap = true;
            if (!inGap) Box(shell, new Vector3(x + 0.25f, 2.1f, 11.25f), new Vector3(0.5f, 4.2f, 0.3f), wm);
        }
        foreach (var g in gaps) Box(shell, new Vector3(g, 3.75f, 11.25f), new Vector3(4.4f, 0.9f, 0.3f), wm);   // lintel over each dock
        for (float x = -15f; x <= 15f; x += 3f) Box(shell, new Vector3(x, 2.1f, 11.05f), new Vector3(0.22f, 4.2f, 0.22f), post);
        Box(shell, new Vector3(0, 4.25f, 11.05f), new Vector3(30.2f, 0.18f, 0.3f), post);
        for (int i = 0; i < 4; i++) Box(shell, new Vector3(-7.5f + i * 5f, 3.3f, 11.07f), new Vector3(2.6f, 0.12f, 0.05f), strip);
        // side rails
        for (float z = -10.5f; z <= 10.5f; z += 2f)
        {
            Box(shell, new Vector3(-15f, 0.5f, z), new Vector3(0.12f, 1f, 0.12f), post);
            Box(shell, new Vector3(15f, 0.5f, z), new Vector3(0.12f, 1f, 0.12f), post);
        }
        Box(shell, new Vector3(-15f, 1f, 0), new Vector3(0.1f, 0.08f, 21.5f), post);
        Box(shell, new Vector3(15f, 1f, 0), new Vector3(0.1f, 0.08f, 21.5f), post);
        MakeStatic(shell);

        // physics: floor + perimeter
        Collide(new Vector3(0, -0.5f, 0), new Vector3(60, 1, 60));
        Collide(new Vector3(-15.3f, 1, 0), new Vector3(0.5f, 3, 24));
        Collide(new Vector3(15.3f, 1, 0), new Vector3(0.5f, 3, 24));
        Collide(new Vector3(0, 1, -11.3f), new Vector3(32, 3, 0.5f));
        Collide(new Vector3(0, 1, 11.3f), new Vector3(32, 3, 0.5f));

        BuildExterior(d);

        // the void with stars (one shared material; they sit above anything the play camera frames)
        var stars = new GameObject("stars").transform; stars.SetParent(world, false);
        var rng = new System.Random(11);
        var starMat = new Material(Kit.UnlitAlpha) { mainTexture = Kit.Glow, color = Color.white };
        for (int i = 0; i < 90; i++)
        {
            float size = 0.25f + (float)rng.NextDouble() * 0.5f;
            var q = Kit.MeshObj("star", Kit.Quad, starMat, stars);
            q.transform.localPosition = new Vector3(-45 + (float)rng.NextDouble() * 90, 12f + (float)rng.NextDouble() * 22f, 40f + (float)rng.NextDouble() * 10f);
            q.transform.localScale = Vector3.one * size;
            var mr = q.GetComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }
        MakeStatic(stars);
    }

    // ---------------------------------------------------------------- outside the back wall: the ground and the props that say which world this is
    // The play camera only ever frames the strip z 12..26 behind the wall (and whatever is tall enough to show over it),
    // so that is where the depot's look is spent. Nothing here has a collider and nothing is inside the nav grid.
    static Texture2D[] groundTex;   // one per theme, made once: a depot you come back to (they loop) reuses it
    void BuildExterior(Depot d)
    {
        int di = DepotIndex;
        var ext = new GameObject("Exterior").transform; ext.SetParent(world, false);
        groundTex ??= new Texture2D[Depots.Length];
        if (!groundTex[di])
        {
            groundTex[di] = Kit.Noise(256, d.groundA, d.groundB, d.groundGrain, d.groundSeed, d.craters);
            if (d.cracks.a > 0) Cracks(groundTex[di], d.cracks, 7, d.groundSeed + 3);
        }
        var ground = Box(ext, new Vector3(0, -0.6f, 24f), new Vector3(70f, 0.2f, 26f), null);
        var gm = new Material(Shader.Find("Standard")) { mainTexture = groundTex[di] };
        gm.mainTextureScale = d.groundTiling; gm.SetFloat("_Glossiness", d.groundGloss);
        ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
        foreach (var p in d.props)
        {
            var go = Fit(p.model, p.size, ext, new Vector3(p.x, -0.5f, p.z), p.yaw);
            if (p.model.StartsWith("Space/")) Repaint(go, di, d);
        }
        MakeStatic(ext);
    }

    // The Space kit's rocks, craters and crystals come in one rust orange. Each theme repaints them into its own small set of
    // materials, made once and shared by every prop that uses them (never a copy per renderer).
    static Material[] rockMats;
    void Repaint(GameObject go, int di, Depot d)
    {
        rockMats ??= new Material[Depots.Length * 4];
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials; bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i]; if (!m) continue;
                string n = m.name;
                int kind = n.StartsWith("rockTrack") ? 1 : n.StartsWith("rockDark") ? 2 : n.StartsWith("rock") ? 0 : n.StartsWith("crystal") ? 3 : -1;
                if (kind < 0) continue;
                Color c = kind == 0 ? d.rock : kind == 1 ? d.rockLight : kind == 2 ? d.rockDark : d.crystal;
                if (c.a <= 0) continue;   // this theme keeps the kit's own colour
                var tm = rockMats[di * 4 + kind];
                if (!tm)
                {
                    tm = new Material(m) { color = c };
                    if (kind == 3 && d.crystalGlow > 0) { tm.EnableKeyword("_EMISSION"); tm.SetColor("_EmissionColor", c * d.crystalGlow); }
                    rockMats[di * 4 + kind] = tm;
                }
                mats[i] = tm; changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    // Fracture lines for ice: a few long, wandering dark strokes drawn into a ground texture. They wrap, so the tiling shows no seam.
    static void Cracks(Texture2D t, Color c, int count, int seed)
    {
        int n = t.width;
        var px = t.GetPixels();
        var rng = new System.Random(seed);
        for (int i = 0; i < count; i++)
        {
            float x = (float)rng.NextDouble() * n, y = (float)rng.NextDouble() * n, a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float w = 1.2f + (float)rng.NextDouble() * 1.6f;
            int steps = n + rng.Next(n), r = Mathf.CeilToInt(w);
            for (int s = 0; s < steps; s++)
            {
                a += ((float)rng.NextDouble() - 0.5f) * 0.14f;
                x += Mathf.Cos(a); y += Mathf.Sin(a);
                for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
                {
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist > w) continue;
                    int ix = (((int)x + dx) % n + n) % n, iy = (((int)y + dy) % n + n) % n;
                    px[iy * n + ix] = Color.Lerp(px[iy * n + ix], c, c.a * 0.5f * (1f - dist / w));
                }
            }
        }
        for (int i = 0; i < px.Length; i++) px[i].a = 1f;
        t.SetPixels(px); t.Apply(true);
    }

    // Dressing that never moves: flagged static and combined, so everything under `root` that shares a material goes out in one draw call.
    // Only meshes Unity can read at runtime can be combined (the cube and quad primitives). The kit FBXs are imported without
    // Read/Write, so those props are flagged and share materials but still draw one by one until that import setting is ticked.
    static readonly List<GameObject> batchList = new List<GameObject>();
    static void MakeStatic(Transform root)
    {
        batchList.Clear();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.isStatic = true;
            var mf = t.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh && mf.sharedMesh.isReadable) batchList.Add(t.gameObject);
        }
        if (batchList.Count > 1) StaticBatchingUtility.Combine(batchList.ToArray(), root.gameObject);
        batchList.Clear();
    }

    // ---------------------------------------------------------------- painted floor: lanes, logo
    void BuildFloorPaint(Depot d)
    {
        var faint = new Color(1, 1, 1, 0.13f);
        FloorText.Make(world, new Vector3(-1.2f, 0, -4.9f), d.mark, 150, Kit.A(d.markTint, 0.16f), 0, 2400);
        FloorText.Make(world, new Vector3(-1.2f, 0, -6.1f), d.markSub, 64, Kit.A(d.markTint, 0.12f), 0, 2400);
        // lanes
        Dashes(new Vector3(-6.5f, 0, -10.4f), new Vector3(-6.5f, 0, 10.2f), Color.white);
        Dashes(new Vector3(1.9f, 0, 2.2f), new Vector3(1.9f, 0, 10.2f), Color.white);
        Dashes(new Vector3(-6.3f, 0, 2.6f), new Vector3(14.6f, 0, 2.6f), Color.white);
        Dashes(new Vector3(-6.3f, 0, -0.2f), new Vector3(1.6f, 0, -0.2f), Color.white);
        Dashes(new Vector3(1.9f, 0, -5.0f), new Vector3(14.6f, 0, -5.0f), Color.white);
        FloorText.Make(world, new Vector3(10.6f, 0, 8.6f), "FORKLIFT / PALLY", 54, faint, 0, 900);
        for (int i = 0; i < 3; i++) FloorText.Make(world, new Vector3(10.6f, 0, 9.4f + i * 0.45f), "^", 80, faint, 0, 200);
    }

    // ---------------------------------------------------------------- 01 inbound dock
    void BuildInbound(Depot d)
    {
        var root = new GameObject("Inbound").transform; root.SetParent(world, false);
        var dock = root.gameObject.AddComponent<InboundDock>();
        var yellow = Kit.Hex("#ffc93c");
        Outline(new Vector3(-14.4f, 0, 5.2f), new Vector3(-7.2f, 0, 10.8f), Kit.A(yellow, 0.9f));
        // hazard door posts
        Hazard(new Vector3(-12.6f, 0, 11.0f)); Hazard(new Vector3(-8.4f, 0, 11.0f));

        var loose = new GameObject("Loose"); loose.transform.SetParent(root, false); loose.transform.localPosition = new Vector3(-10.5f, 0, 9.8f);
        dock.Loose = loose.AddComponent<ItemStack>();
        dock.Loose.Cols = 4; dock.Loose.Rows = 3; dock.Loose.Cell = new Vector2(0.56f, 0.5f); dock.Loose.Capacity = 12; dock.Loose.FlyTime = 0.32f; dock.Loose.ArcHeight = 1.2f;
        var ready = new GameObject("Ready"); ready.transform.SetParent(root, false); ready.transform.localPosition = new Vector3(-11.6f, 0, 6.8f);
        dock.Ready = ready.AddComponent<ItemStack>();
        dock.Ready.Cols = 4; dock.Ready.Rows = 1; dock.Ready.Cell = new Vector2(1.18f, 1.2f); dock.Ready.Capacity = 4; dock.Ready.Bulk = true; dock.Ready.FlyTime = 0.35f; dock.Ready.ArcHeight = 0.4f;
        var bs = new GameObject("BuildSpot"); bs.transform.SetParent(root, false); bs.transform.localPosition = new Vector3(-8.3f, 0, 8.4f);
        dock.BuildSpot = bs.transform;
        Collide(new Vector3(-11.6f, 0.5f, 6.8f), new Vector3(4.6f, 1f, 1.1f));
        Collide(new Vector3(-8.3f, 0.5f, 8.4f), new Vector3(1.1f, 1f, 1.1f));

        dock.Zone = Zone.Make(world, new Vector3(-10.4f, 0, 4.3f), 1.05f, yellow, "z01", "01");
        dock.Header = Sign.Make(world, new Vector3(-10.5f, 3.05f, 10.6f), 4.6f, yellow, "INBOUND · DOCK 01", Sign.Style.Header);
        dock.BuildSign = Sign.Make(world, new Vector3(-8.0f, 2.3f, 9.2f), 3.2f, yellow, "ELI · DOCK CREW");
        dock.ReadySign = Sign.Make(world, new Vector3(-11.4f, 1.15f, 5.3f), 4.2f, yellow, "01  PALLETS READY");
        FloorText.Make(world, new Vector3(-8.3f, 0, 7.4f), "BUILD PALLET", 30, new Color(1, 1, 1, 0.2f), 0, 500);

        // the space truck that brings cartons
        var truck = Fit("Base/spacetruck_large", 3.4f, world, Vector3.zero, 180).transform;
        dock.Truck = truck;
        dock.TruckDock = new Vector3(-10.5f, 0, 12.9f); dock.TruckAway = new Vector3(-10.5f, 0, 28f);
        truck.position = dock.TruckAway; truck.gameObject.SetActive(false);
        Dock = dock;
    }

    void Hazard(Vector3 at)
    {
        var y = M(ref rackOrange, Kit.Hex("#ffb000"), 0.4f);
        var k = new Material(Shader.Find("Standard")) { color = Kit.Hex("#14161c") };
        for (int i = 0; i < 8; i++) Box(world, at + new Vector3(0, 0.25f + i * 0.5f, 0), new Vector3(0.32f, 0.5f, 0.32f), i % 2 == 0 ? y : k);
    }

    // ---------------------------------------------------------------- 02 bulk storage
    void BuildBulk()
    {
        var root = new GameObject("Bulk").transform; root.SetParent(world, false);
        var bulk = root.gameObject.AddComponent<BulkStorage>();
        var blue = Kit.Hex("#3cc7ff");
        Outline(new Vector3(-14.4f, 0, -2.0f), new Vector3(-7.4f, 0, 2.3f), Kit.A(blue, 0.9f));
        var slots = new GameObject("Slots"); slots.transform.SetParent(root, false); slots.transform.localPosition = new Vector3(-10.9f, 0, 0.55f);
        bulk.Slots = slots.AddComponent<ItemStack>();
        bulk.Slots.Cols = 3; bulk.Slots.Rows = 2; bulk.Slots.Cell = new Vector2(1.4f, 1.35f); bulk.Slots.Capacity = 6; bulk.Slots.Bulk = true; bulk.Slots.FlyTime = 0.4f; bulk.Slots.ArcHeight = 0.5f;
        // floor bays + end posts
        var post = M(ref rackBlue, Kit.Hex("#3d7bff"), 0.45f);
        foreach (var x in new[] { -13.2f, -8.6f }) foreach (var z in new[] { -0.9f, 2.0f }) Box(root, new Vector3(x, 0.45f, z), new Vector3(0.12f, 0.9f, 0.12f), M(ref rackOrange, Kit.Hex("#ffb000"), 0.4f));
        FloorText.Make(world, new Vector3(-10.9f, 0, 2.0f), "BULK PALLETS", 56, new Color(1, 1, 1, 0.2f), 0, 900);
        Collide(new Vector3(-10.9f, 0.5f, 0.55f), new Vector3(4.3f, 1f, 2.8f));
        bulk.Zone = Zone.Make(world, new Vector3(-10.9f, 0, -3.9f), 1.05f, blue, "z02", "02");
        bulk.Card = Sign.Make(world, new Vector3(-10.9f, 1.2f, -2.2f), 4.2f, blue, "02  BULK STORAGE");
        Bulk = bulk;
    }

    // ---------------------------------------------------------------- 03/04 pick rack
    Transform rackRoot;
    void BuildRack()
    {
        var root = new GameObject("Rack").transform; root.SetParent(world, false); root.localPosition = new Vector3(-2.2f, 0, 4.6f);
        rackRoot = root;
        var rack = root.gameObject.AddComponent<PickRack>();
        Rack = rack;
        RackFrame(2);
        Collide(new Vector3(-2.2f, 0.8f, 4.6f), new Vector3(6.4f, 1.6f, 1.4f));
        rack.Back = Zone.Make(world, new Vector3(-2.2f, 0, 6.6f), 1.0f, Kit.Hex("#9da8ff"), "z03", "03", "RESTOCK");
        rack.Front = Zone.Make(world, new Vector3(-2.2f, 0, 2.5f), 1.0f, Kit.Hex("#c792ff"), "z04", "04", "PICK FRONT");
        rack.BackCard = Sign.Make(world, new Vector3(2.4f, 2.3f, 8.4f), 3.8f, Kit.Hex("#9da8ff"), "03  RESTOCK · BACK");
        rack.FrontCard = Sign.Make(world, new Vector3(-2.2f, 2.6f, 3.4f), 4.2f, Kit.Hex("#c792ff"), "04  PICK · FRONT");
        FloorText.Make(world, new Vector3(-2.2f, 0, 1.15f), "PICK", 70, new Color(1, 1, 1, 0.2f), 0, 600);
        FloorText.Make(world, new Vector3(-2.2f, 0, 7.75f), "RESTOCK", 50, new Color(1, 1, 1, 0.16f), 0, 600);
    }

    // posts + beams + shelves; levels 2 (32 slots) or 3 (48)
    void RackFrame(int levels)
    {
        var root = rackRoot;
        foreach (Transform c in root) Destroy(c.gameObject);
        Rack.SlotBoxes.Clear();
        var blue = M(ref rackBlue, Kit.Hex("#3d7bff"), 0.45f);
        var orange = M(ref rackOrange, Kit.Hex("#ffb000"), 0.4f);
        var sh = M(ref shelf, Kit.Hex("#c7cfdf"), 0.3f);
        float top = 0.25f + levels * 0.75f;
        for (int i = 0; i < 4; i++)
            foreach (var z in new[] { -0.55f, 0.55f })
                Box(root, new Vector3(-3f + i * 2f, top * 0.5f, z), new Vector3(0.09f, top, 0.09f), blue);
        for (int l = 0; l < levels; l++)
        {
            float y = 0.3f + l * 0.75f;
            Box(root, new Vector3(0, y, 0), new Vector3(6.1f, 0.04f, 1.12f), sh);
            Box(root, new Vector3(0, y + 0.03f, -0.57f), new Vector3(6.1f, 0.08f, 0.05f), orange);
            Box(root, new Vector3(0, y + 0.03f, 0.57f), new Vector3(6.1f, 0.08f, 0.05f), orange);
            for (int c = 0; c < 8; c++)
                for (int r = 0; r < 2; r++)
                {
                    var b = ItemPool.Model("Furniture/cardboardBoxClosed", 0.5f, root);
                    b.localPosition = new Vector3(-2.65f + c * 0.76f, y + 0.02f, r == 0 ? -0.26f : 0.26f);
                    b.gameObject.SetActive(false);
                    Rack.SlotBoxes.Add(b.gameObject);
                }
        }
        Rack.Cap = levels * 16;
    }

    void BuildRackLevel()
    {
        RackFrame(3);
        if (!restoring) Burst(rackRoot.position, Kit.Hex("#ffc93c"));
    }

    // ---------------------------------------------------------------- 05 pack line
    void BuildPackLine()
    {
        var root = new GameObject("PackLine").transform; root.SetParent(world, false);
        var pl = root.gameObject.AddComponent<PackLine>();
        float z = -1.6f;
        Outline(new Vector3(1.3f, 0, -2.5f), new Vector3(13.3f, 0, -0.6f), new Color(1, 1, 1, 0.55f));
        // conveyors: Kenney factory belts tiled along x
        for (float x = 1.9f; x < 6.2f; x += 0.95f) Fit("Factory/conveyor-stripe", 0.95f, root, new Vector3(x, 0, z), 90);
        for (float x = 8.25f; x < 11.0f; x += 0.95f) Fit("Factory/conveyor", 0.95f, root, new Vector3(x, 0, z), 90);
        float beltY = BeltTop(root);
        pl.InA = new Vector3(1.9f, beltY, z); pl.InB = new Vector3(6f, beltY, z);
        pl.OutA = new Vector3(8.2f, beltY, z); pl.OutB = new Vector3(10.8f, beltY, z);
        // packing table + screen + scanner
        var steelM = M(ref steel, Kit.Hex("#8ea0c4"), 0.5f);
        Box(root, new Vector3(7.15f, 0.42f, z), new Vector3(1.6f, 0.84f, 1.0f), steelM);
        var top = Box(root, new Vector3(7.15f, 0.86f, z), new Vector3(1.7f, 0.06f, 1.1f), M(ref shelf, Kit.Hex("#c7cfdf"), 0.3f));
        var scr = Fit("Factory/screen-flat", 0.7f, root, new Vector3(7.5f, 0.89f, z + 0.35f), 180).transform;
        pl.Screen = scr;
        Fit("Factory/scanner-low", 0.6f, root, new Vector3(6.75f, 0.89f, z + 0.3f), 180);
        // cart
        var cartRoot = new GameObject("Cart").transform; cartRoot.SetParent(root, false); cartRoot.localPosition = new Vector3(11.9f, 0, z);
        Box(cartRoot, new Vector3(0, 0.32f, 0), new Vector3(1.05f, 0.05f, 1.05f), steelM);
        foreach (var cx in new[] { -0.5f, 0.5f }) foreach (var cz in new[] { -0.5f, 0.5f }) Box(cartRoot, new Vector3(cx, 0.6f, cz), new Vector3(0.04f, 0.6f, 0.04f), steelM);
        Box(cartRoot, new Vector3(0, 0.9f, 0.5f), new Vector3(1.05f, 0.04f, 0.04f), steelM);
        foreach (var cx in new[] { -0.42f, 0.42f }) foreach (var cz in new[] { -0.42f, 0.42f }) Box(cartRoot, new Vector3(cx, 0.08f, cz), new Vector3(0.12f, 0.16f, 0.12f), M(ref trimMat, Kit.Hex("#2a3554")));
        var cs = new GameObject("CartStack"); cs.transform.SetParent(cartRoot, false); cs.transform.localPosition = new Vector3(0, 0.35f, 0);
        pl.Cart = cs.AddComponent<ItemStack>();
        pl.Cart.Cols = 2; pl.Cart.Rows = 2; pl.Cart.Cell = new Vector2(0.46f, 0.46f); pl.Cart.Capacity = 12; pl.Cart.FlyTime = 0.25f; pl.Cart.ArcHeight = 0.5f;
        Collide(new Vector3(6.95f, 0.5f, z), new Vector3(11.0f, 1f, 1.1f));
        Collide(new Vector3(11.9f, 0.5f, z), new Vector3(1.1f, 1f, 1.1f));

        var white = Kit.Hex("#e8eefc");
        pl.DropZone = Zone.Make(world, new Vector3(2.9f, 0, -3.5f), 0.95f, Kit.Hex("#7fd4ff"), "z05a", "05A", "DROP BOXES");
        pl.PackZone = Zone.Make(world, new Vector3(7.15f, 0, -3.5f), 0.95f, Kit.Hex("#ffe066"), "z05b", "05B", "PACK BOXES");
        pl.CartZone = Zone.Make(world, new Vector3(11.9f, 0, -3.5f), 0.95f, Kit.Hex("#ffb35c"), "z05c", "05C", "TAKE CART");
        pl.DropCard = Sign.Make(world, new Vector3(2.6f, 1.05f, -5.3f), 3.1f, Kit.Hex("#7fd4ff"), "05A  DROP BOXES");
        pl.PackCard = Sign.Make(world, new Vector3(6.9f, 1.05f, -5.3f), 3.1f, Kit.Hex("#ffe066"), "05B  PACK BOXES");
        pl.CartCard = Sign.Make(world, new Vector3(11.2f, 1.05f, -5.3f), 3.1f, Kit.Hex("#ffb35c"), "05C  TAKE CART");
        Sign.Make(world, new Vector3(4f, 1.45f, -0.7f), 2.4f, white, "INPUT CONVEYOR", Sign.Style.Label);
        Sign.Make(world, new Vector3(7.2f, 1.95f, -0.75f), 2.2f, white, "PACKING TABLE", Sign.Style.Label);
        pl.CartLabel = Sign.Make(world, new Vector3(11.9f, 1.75f, -0.75f), 1.8f, white, "CART 0/12", Sign.Style.Label);
        pl.NeedsPacker = Sign.Make(world, new Vector3(7.2f, 2.75f, 0.1f), 3.4f, white, "NEEDS A PACKER", Sign.Style.Callout);
        pl.NeedsPacker.Visible = false;
        FloorText.Make(world, new Vector3(7.4f, 0, -2.78f), "DROP  >  PACK  >  TAKE CART", 36, new Color(1, 1, 1, 0.18f), 0, 1400);
        Pack = pl;
    }

    float BeltTop(Transform root)
    {
        float y = 0.45f;
        foreach (var r in root.GetComponentsInChildren<Renderer>()) y = Mathf.Max(y, r.bounds.max.y);
        return Mathf.Clamp(y, 0.3f, 0.9f) + 0.02f;
    }

    // ---------------------------------------------------------------- 06 sorting
    void BuildSorter()
    {
        var root = new GameObject("Sorter").transform; root.SetParent(world, false);
        var so = root.gameObject.AddComponent<Sorter>();
        var pink = Kit.Hex("#ff7ab8");
        Outline(new Vector3(2.3f, 0, -10.5f), new Vector3(14.3f, 0, -6.2f), Kit.A(pink, 0.8f));
        var hop = Fit("Factory/hopper-square", 1.3f, root, new Vector3(3.0f, 0, -8.0f), 0, true);
        var chute = new GameObject("Chute"); chute.transform.SetParent(root, false);
        chute.transform.localPosition = new Vector3(3.0f, Kit.WorldBounds(hop).max.y, -8.0f);
        so.Chute = chute.AddComponent<ItemStack>();
        so.Chute.Cols = 2; so.Chute.Rows = 2; so.Chute.Cell = new Vector2(0.4f, 0.4f); so.Chute.Capacity = 24; so.Chute.FlyTime = 0.25f;
        var arm = Fit("Factory/robot-arm-a", 1.3f, root, new Vector3(4.7f, 0, -8.1f), 0, true);
        so.Arm = arm.transform.GetChild(0);
        string[] names = { "A", "B", "C", "D" };
        for (int i = 0; i < 4; i++)
        {
            var slot = new GameObject("Bin" + names[i]).transform; slot.SetParent(root, false); slot.localPosition = new Vector3(6.5f + i * 1.75f, 0, -8.9f);
            so.BinSlots[i] = slot;
            so.BinLabels[i] = Sign.Make(world, new Vector3(6.5f + i * 1.75f, 1.6f, -9.9f), 1.6f, pink, "BIN " + names[i], Sign.Style.Label);
        }
        Collide(new Vector3(9.1f, 0.5f, -8.9f), new Vector3(7.2f, 1f, 1.2f));
        so.DropZone = Zone.Make(world, new Vector3(3.0f, 0, -6.2f), 0.95f, pink, "z06a", "06A", "DROP · SORT");
        so.LiftZone = Zone.Make(world, new Vector3(13.2f, 0, -7.4f), 0.95f, Kit.Hex("#ffb35c"), "z06b", "06B", "FORKLIFT");
        so.DropCard = Sign.Make(world, new Vector3(3.6f, 2.5f, -9.2f), 3.1f, pink, "06A  DROP + SORT");
        so.LiftCard = Sign.Make(world, new Vector3(12.6f, 2.5f, -9.6f), 3.0f, Kit.Hex("#ffb35c"), "06B  FORKLIFT");
        so.BringCart = Sign.Make(world, new Vector3(7.5f, 2.9f, -6.6f), 4.6f, Color.white, "BRING A CART FROM 05", Sign.Style.Callout);
        so.BringCart.Visible = false;
        FloorText.Make(world, new Vector3(8.4f, 0, -10.6f), "CARTS IN  >  SORT  >  BINS", 46, new Color(1, 1, 1, 0.18f), 0, 1400);
        Sort = so;
    }

    // ---------------------------------------------------------------- 07 outbound dock + cash
    void BuildOutbound(Depot d)
    {
        var root = new GameObject("Outbound").transform; root.SetParent(world, false);
        var ob = root.gameObject.AddComponent<OutboundDock>();
        var green = Kit.Hex("#6dff9a");
        Outline(new Vector3(8.2f, 0, 5.2f), new Vector3(13.4f, 0, 10.8f), Kit.A(green, 0.85f));
        Hazard(new Vector3(8.4f, 0, 11.0f)); Hazard(new Vector3(12.6f, 0, 11.0f));
        // the dock leveller where bins go out
        var bay = new GameObject("Bay").transform; bay.SetParent(root, false); bay.localPosition = new Vector3(10.5f, 0, 10.6f);
        Box(root, new Vector3(10.5f, 0.02f, 10.2f), new Vector3(3.8f, 0.04f, 1.4f), M(ref trimMat, Kit.Hex("#2a3554")));
        ob.Bay = bay;
        ob.Zone = Zone.Make(world, new Vector3(10.5f, 0, 6.2f), 1.05f, green, "z07", "07", "SHIP IT");
        ob.Header = Sign.Make(world, new Vector3(10.5f, 3.05f, 10.6f), 4.6f, green, "OUTBOUND · DOCK 07", Sign.Style.Header);
        ob.Header.Set("BIN OUT  =  GET PAID");
        ob.Card = Sign.Make(world, new Vector3(11.2f, 1.15f, 4.9f), 4.2f, green, "07  OUTBOUND · GET PAID");
        var truck = Fit("Base/spacetruck_large", 3.4f, world, Vector3.zero, 180).transform;
        ob.Truck = truck; ob.TruckDock = new Vector3(10.5f, 0, 12.9f); ob.TruckAway = new Vector3(10.5f, 0, 28f);
        truck.position = ob.TruckDock;
        // cash pile
        var cashRoot = new GameObject("Cash"); cashRoot.transform.SetParent(world, false); cashRoot.transform.localPosition = new Vector3(6.9f, 0, 7.4f);
        var cp = cashRoot.AddComponent<CashPile>();
        Box(cashRoot.transform, new Vector3(0, 0.3f, 0), new Vector3(1.3f, 0.6f, 0.9f), M(ref steel, Kit.Hex("#8ea0c4"), 0.5f), true);
        var pile = new GameObject("Pile"); pile.transform.SetParent(cashRoot.transform, false); pile.transform.localPosition = new Vector3(0, 0.6f, 0);
        cp.Pile = pile.AddComponent<ItemStack>();
        cp.Pile.Cols = 3; cp.Pile.Rows = 2; cp.Pile.Cell = new Vector2(0.44f, 0.26f); cp.Pile.FlyTime = 0.45f; cp.Pile.ArcHeight = 1.6f;
        cp.Zone = Zone.Make(world, new Vector3(6.9f, 0, 5.9f), 0.9f, Kit.Hex("#8cff9e"), "zcash", "$", "GET PAID");
        ob.Cash = cp;
        Out = ob;
    }

    // ---------------------------------------------------------------- unlockables
    void BuildPower()
    {
        var root = new GameObject("PowerPack").transform; root.SetParent(world, false); root.localPosition = new Vector3(-5.2f, 0, -7.5f);
        var pp = root.gameObject.AddComponent<PowerPack>();
        var pink = Kit.Hex("#ff5c9a");
        var desk = Box(root, new Vector3(0, 0.42f, 0), new Vector3(2.2f, 0.84f, 0.9f), M(ref steel, Kit.Hex("#8ea0c4"), 0.5f), true);
        Fit("Factory/screen-panel-wide", 1.0f, root, new Vector3(0.2f, 0.86f, 0.25f), 180);
        Fit("Factory/box-small", 0.4f, root, new Vector3(-0.7f, 0.86f, 0f));
        var tote = ItemPool.Get(Item.Tote); tote.SetParent(root, false); tote.localPosition = new Vector3(-0.75f, 0.86f, -0.05f);
        Outline(root.position + new Vector3(-1.6f, 0, -1.3f), root.position + new Vector3(1.6f, 0, 2.6f), Kit.A(pink, 0.85f));
        pp.Zone = Zone.Make(world, new Vector3(-5.2f, 0, -6.0f), 0.95f, pink, "zpower", "2X", "POWER PACK");
        pp.Card = Sign.Make(world, new Vector3(-5.2f, 1.05f, -8.9f), 3.6f, pink, "POWER PACK");
        Power = pp;
        if (!restoring) StartCoroutine(PopIn(root));
    }

    void BuildTerminal()
    {
        var root = new GameObject("Terminal"); root.transform.SetParent(world, false); root.transform.localPosition = new Vector3(-0.8f, 0, -9.6f);
        Box(root.transform, new Vector3(0, 0.45f, 0), new Vector3(1.4f, 0.9f, 0.7f), M(ref steel, Kit.Hex("#8ea0c4"), 0.5f), true);
        Fit("Factory/screen-flat", 0.9f, root.transform, new Vector3(0, 0.9f, 0.1f), 180);
        var term = root.AddComponent<Terminal>();
        term.Zone = Zone.Make(world, new Vector3(-0.8f, 0, -8.3f), 0.85f, Kit.Hex("#7fd4ff"), "zup", "UP", "UPGRADES");
        TerminalZone = term.Zone;
        Sign.Make(world, new Vector3(-0.8f, 2.0f, -9.9f), 2.4f, Kit.Hex("#7fd4ff"), "UPGRADES", Sign.Style.Label);
        if (!restoring) StartCoroutine(PopIn(root.transform));
    }

    void Hire(Worker.Job job, bool announce)
    {
        Vector3 home = job switch
        {
            Worker.Job.Pally => new Vector3(-7.6f, 0, 4.4f),
            Worker.Job.Restocker => new Vector3(-7.4f, 0, -0.8f),
            Worker.Job.Picker => new Vector3(0.6f, 0, 1.6f),
            Worker.Job.Packer => new Vector3(7.15f, 0, -0.6f),
            Worker.Job.Sorter => new Vector3(14.0f, 0, -3.2f),
            Worker.Job.Forklift => new Vector3(14.0f, 0, 1.4f),
            _ => new Vector3(-8.3f, 0, 9.5f),
        };
        var w = Worker.Create(world, job, home);
        Workers.Add(w);
        if (job == Worker.Job.DockCrew) Dock.Crew = w.transform;
        if (job == Worker.Job.Packer) w.transform.rotation = Quaternion.Euler(0, 180, 0);
        if (announce && !restoring) { StartCoroutine(PopIn(w.transform)); Fx.Confetti(home); Haptic.Heavy(); }
    }

    // asked every frame by the guidance arrow: a plain loop, no closure
    public bool HasJob(Worker.Job j) { foreach (var w in Workers) if (w && w.Kind == j) return true; return false; }

    // ---------------------------------------------------------------- pads
    void RefreshPads()
    {
        if (Save.tut < (int)TutStep.Buy) return;   // the first loop is guided; building opens up after your first payday
        int shown = 0;
        foreach (var d in padDefs)
        {
            if (Save.done.Contains(d.id)) continue;
            if (shown++ >= 2) break;
            if (pads.Exists(x => x && x.Id == d.id)) continue;
            var go = new GameObject("pad_" + d.id);
            go.transform.SetParent(world, false);
            go.transform.localPosition = d.pos;
            var pad = go.AddComponent<Pad>();
            pad.Id = d.id; pad.Cost = d.cost; pad.Paid = PadPaid(d.id); pad.Label = d.label;
            // an old save that paid more than today's price: hand the difference back and leave $1 to finish on (never a negative tag)
            if (pad.Paid >= pad.Cost) { AddMoney(pad.Paid - (pad.Cost - 1), false); pad.Paid = pad.Cost - 1; SavePad(d.id, pad.Paid); }
            var dd = d; pad.OnDone = dd.build;
            pad.Zone = Zone.Make(go.transform, Vector3.zero, 0.95f, D.accent, "padzone");
            FloorText.Make(go.transform, new Vector3(0, 0, 0), "+", 90, Kit.A(D.accent, 0.5f), 0, 200);
            pad.Tag = UI.I.Tag(go.transform, Vector3.up * 0.4f, false);
            pad.Tag.Style = WorldTag.Kind.Pad;
            pad.Tag.Set(pad.Label, Kit.Money(Math.Ceiling(pad.Cost - pad.Paid))); pad.Tag.Progress = (float)(pad.Paid / pad.Cost);
            pads.Add(pad);
            if (!restoring) StartCoroutine(PopIn(go.transform));
        }
    }

    public Pad AffordablePad() { foreach (var p in pads) if (p && Money >= p.Cost - p.Paid) return p; return null; }

    public void CompletePad(Pad pad)
    {
        Save.done.Add(pad.Id);
        pads.Remove(pad);
        pad.Tag.Destroy();
        var pos = pad.transform.position;
        Destroy(pad.gameObject);
        Sfx.I.Unlock();
        Burst(pos, D.accent);
        Fx.Confetti(pos); Fx.Dust(pos);
        int crew = Workers.Count;
        pad.OnDone?.Invoke();
        RefreshDressing();   // GameDressing.cs: the set of built pads just changed
        var def = padDefs.Find(x => x.id == pad.Id);
        bool hire = pad.Label.StartsWith("HIRE");   // not the id: "power" starts with p too
        var recruit = Workers.Count > crew ? Workers[Workers.Count - 1] : null;
        string sub = def.desc ?? "";
        if (hire && recruit) { var bio = Crew.Bio(recruit.Kind); if (!string.IsNullOrEmpty(bio)) sub = bio; }   // who just joined, not what the pad does
        if (pad.Id != "newdepot") UI.I.Celebrate(hire ? "NEW CREW" : "UNLOCKED", pad.Label.Replace("HIRE ", "") + (hire ? " HIRED" : ""), sub, D.accent);
        // what was just built may be at the edge of the screen or off it: the camera glances over (Glance decides whether it needs to)
        if (recruit) Glance(recruit.transform.position);
        else if (pad.Id == "upgrades") Glance(new Vector3(-0.8f, 0, -9.6f));
        else if (pad.Id == "power" && Power) Glance(Power.transform.position);
        else if (pad.Id == "rack2" && rackRoot) Glance(rackRoot.position);
        Haptic.Heavy();
        Tutorial(TutStep.Buy);
        NavGrid.MarkDirty();
        Progress(MissionType.Buy);
        if (pad.Id != "newdepot") Meta.OnPad(hire);
        WebBridge.Event("unlock_" + pad.Id, (int)Math.Min(int.MaxValue, pad.Cost));
        RefreshPads();
        Persist();
    }

    // ---------------------------------------------------------------- next depot (prestige)
    void NextDepot()
    {
        if (restoring) return;
        StartCoroutine(NextDepotSeq());
    }

    IEnumerator NextDepotSeq()
    {
        launching = true;
        var next = Depots[(Save.depot + 1) % Depots.Length];
        WebBridge.Event("new_depot", Save.depot + 1);
        UI.I.FloatText(Player.transform.position + Vector3.up * 3f, "OPENING " + next.name + "!", Color.white, 60);
        Sfx.I.Whoosh();
        // lift off; over the last half second the screen fades to the next depot's sky, so the rebuild happens behind it instead of as a cut
        const float rise = 1.6f, fadeOut = 0.5f;
        fadeColor = next.sky; fadeRising = true;
        float t = 0;
        while (t < rise)
        {
            t += Time.deltaTime;
            Cam.transform.position += Vector3.up * Time.deltaTime * 14f;
            fadeA = Mathf.InverseLerp(rise - fadeOut, rise, t);
            yield return null;   // the last pass leaves the screen fully covered for a frame before the rebuild
        }
        try
        {
            Save.depot++; Save.opened++;
            Save.money = Meta.StartCash(Save.depot); Save.done.Clear(); Save.padIds.Clear(); Save.padPaid.Clear();
            Save.lvSpeed = Save.lvCap = Save.lvProfit = Save.lvStaff = 0;
            Save.quest = 0; Save.pShipped = 0; Save.pEarned = 0;
            Save.rate = Save.rateSlow = 0; earnedThisSecond = 0; rateT = 0;   // income starts from nothing here: a break right now can't pay at the old depot's rate
            Save.ready.Clear(); Save.bulk.Clear(); Save.bins.Clear(); Save.hands.Clear();
            Save.loose = Save.rackStock = Save.orders = Save.chute = Save.cart = Save.infeed = Save.outfeed = 0; Save.cashPile = 0;
            launching = false;
            Pack.Clear();
            BuildWorld();
            hadSave = false; RestoreState(); hadSave = true;
            Persist();
        }
        finally
        {
            // whatever happened in there, the cover comes off: two frames held (the rebuild is a long one), then LateUpdate fades it out
            launching = false; fadeA = 1f; fadeRising = false; fadeHold = 2;
            camSnap = true; camKick = 0; lookT = -1f;   // the camera starts just above its place in the new depot rather than swooping down from the launch
        }
        Meta.OnDepot();
        Sfx.I.Unlock();
        Haptic.Heavy();
        UI.I.Celebrate("NEW DEPOT", D.name, "Every box ships for 4x more here", D.accent);
        AskForReview();
    }

    // ======================================================================
    // Quests
    struct Quest { public string text; public Func<double> value; public double goal; public double reward; }
    List<Quest> quests;
    public string QuestText; public float QuestProgress; public bool QuestVisible;
    int questTextFor = -1;   // QuestText is rebuilt when the quest or the depot changes, not every frame

    List<Quest> Quests() => quests ??= new List<Quest>
    {
        new Quest { text = "Ship {0} boxes", value = () => Save.pShipped, goal = 16, reward = 40 },
        new Quest { text = "Hire {0} crew", value = () => StaffCount, goal = 2, reward = 80 },
        new Quest { text = "Earn {0}", value = () => Save.pEarned, goal = 600, reward = 120 },
        new Quest { text = "Ship {0} boxes", value = () => Save.pShipped, goal = 150, reward = 300 },
        new Quest { text = "Hire {0} crew", value = () => StaffCount, goal = 5, reward = 500 },
        new Quest { text = "Ship {0} boxes", value = () => Save.pShipped, goal = 600, reward = 900 },
        new Quest { text = "Earn {0}", value = () => Save.pEarned, goal = 12000, reward = 2000 },
    };

    void UpdateQuest()
    {
        var q = Quests();
        if (Save.quest >= q.Count || Save.tut < (int)TutStep.Buy) { QuestVisible = false; return; }
        var cur = q[Save.quest];
        bool money = cur.text.StartsWith("Earn");
        double goal = cur.goal * (money ? DepotMult : 1);
        double v = cur.value();
        double reward = cur.reward * DepotMult;
        QuestVisible = true;
        int key = Save.depot * 100 + Save.quest;
        if (questTextFor != key) { questTextFor = key; QuestText = string.Format(cur.text, money ? Kit.Money(goal) : goal.ToString()) + " · " + Kit.Money(reward); }   // the reward is on the card before it is earned
        QuestProgress = (float)Math.Min(1, v / goal);
        if (v >= goal)
        {
            Save.quest++;
            Meta.OnQuest();
            // straight into the wallet (the cash pile is often off-screen), as a lump sum so it can't spike the income readout
            AddMoney(reward, true, true);
            Sfx.I.QuestDone();
            var at = Player.transform.position;
            Fx.Confetti(at); Fx.Coins(at);
            Haptic.Heavy();
            dailyQuietT = Mathf.Max(dailyQuietT, 4f);
            UI.I.Celebrate("QUEST COMPLETE", "+" + Kit.Money(reward), cur.text.Replace("{0}", "").Trim(), Kit.Hex("#FFC93C"));
            UI.I.PunchQuest();
            WebBridge.Event("quest_" + Save.quest);
            dirty = true;
        }
    }

    // ======================================================================
    // Orders + peak season
    void UpdateOrders(float dt)
    {
        float gap = 2.6f / (1f + 0.12f * StaffCount) / (Express ? 1.5f : 1f) / (RushLeft > 0 ? 2f : 1f);
        orderT -= dt;
        if (orderT <= 0 && Orders < 40) { orderT = gap * UnityEngine.Random.Range(0.8f, 1.2f); Orders++; }

        if (Save.tut < (int)TutStep.Done || launching) return;
        if (RushLeft > 0) { RushLeft -= dt; if (RushLeft <= 0) { RushLeft = 0; Sfx.I.RushEnd(); Meta.OnPeakOver(); } return; }
        rushT -= dt;
        if (rushT <= 0 && StaffCount >= 2)
        {
            rushT = UnityEngine.Random.Range(160f, 230f);
            RushLeft = Meta.PeakSecs;
            Sfx.I.Rush();
            UI.I.FloatText(Player.transform.position + Vector3.up * 3f, "PEAK SEASON!  2× ORDERS · 1.5× PAY", Kit.Hex("#FF7A59"), 56);
            WebBridge.Event("peak_season");
        }
    }

    // ======================================================================
    // Tutorial + guidance
    public void Tutorial(TutStep s)
    {
        if (Save.tut != (int)s) return;
        Save.tut++;
        dirty = true;
        WebBridge.Event("tut_" + s.ToString().ToLower());
        if (Save.tut == (int)TutStep.Buy) RefreshPads();
        if (Save.tut == (int)TutStep.Done)
        {
            UI.I.Celebrate("TRAINING COMPLETE", "YOU RUN THIS FLOOR", "Hire a crew and keep expanding", Kit.Hex("#6dff9a"));
            dailyQuietT = Mathf.Max(dailyQuietT, 6f);   // two banners are queued (the build, then this): the daily card waits its turn
            Persist();
        }
    }

    static readonly Color cDock = Kit.Hex("#ffc93c"), cBulk = Kit.Hex("#3cc7ff"), cRack = Kit.Hex("#c792ff"), cBack = Kit.Hex("#9da8ff"),
        cDrop = Kit.Hex("#7fd4ff"), cPack = Kit.Hex("#ffe066"), cCart = Kit.Hex("#ffb35c"), cSort = Kit.Hex("#ff7ab8"), cOut = Kit.Hex("#6dff9a");
    void Code(string code, Color c) { HintCode = code; HintColor = c; }

    // Hints use plain words for what is on screen: boxes, blue boxes (totes), the stack (a pallet), the shelf (the rack), the bin, the truck.
    const string hMove = "Drag anywhere to walk", hDock = "Grab a big stack of boxes", hDockWait = "Wait! ELI is stacking boxes",
        hStore = "Put the stack in storage", hCartons = "Take boxes off the stack", hRestock = "Fill the shelf from the back",
        hPick = "Grab blue boxes from the shelf", hDrop = "Put the blue boxes on the belt", hPack = "Stand at the table to pack",
        hCart = "Take the boxes from the cart", hSort = "Give the boxes to the robot arm", hLift = "Grab the big bin of boxes",
        hShip = "Take the bin to the truck", hCash = "Grab your money!", hBuild = "Stand on the + to build",
        hSaveUp = "Ship more boxes to build this", hEmpty = "The shelf is empty! Fill it up", hPower = "Ship bins now: 2× pay";

    void UpdateGuidance()
    {
        ArrowTarget = null; Hint = null; Code("GO", Kit.Hex("#ffc93c"));
        var step = (TutStep)Save.tut;
        var top = Player.Stack.Empty ? (Item?)null : Player.Stack.TopType;
        switch (step)
        {
            case TutStep.Move: Hint = hMove; break;
            case TutStep.TakePallet: Code("01", cDock); Hint = Dock.Ready.Count > 0 ? hDock : hDockWait; ArrowTarget = Dock.Zone.transform.position; break;
            case TutStep.StorePallet: Code("02", cBulk); Hint = hStore; ArrowTarget = Bulk.Zone.transform.position; break;
            case TutStep.GrabCartons: Code("02", cBulk); Hint = hCartons; ArrowTarget = Bulk.Zone.transform.position; break;
            case TutStep.Restock: Code("03", cBack); Hint = hRestock; ArrowTarget = Rack.Back.transform.position; break;
            case TutStep.Pick: Code("04", cRack); Hint = hPick; ArrowTarget = Rack.Front.transform.position; break;
            case TutStep.DropTotes: Code("05A", cDrop); Hint = hDrop; ArrowTarget = Pack.DropZone.transform.position; break;
            case TutStep.Pack: Code("05B", cPack); Hint = hPack; ArrowTarget = Pack.PackZone.transform.position; break;
            case TutStep.TakeParcels: Code("05C", cCart); Hint = hCart; ArrowTarget = Pack.CartZone.transform.position; break;
            case TutStep.Sort: Code("06A", cSort); Hint = hSort; ArrowTarget = Sort.DropZone.transform.position; break;
            case TutStep.TakeBin: Code("06B", cCart); Hint = hLift; ArrowTarget = Sort.LiftZone.transform.position; break;
            case TutStep.Ship: Code("07", cOut); Hint = hShip; ArrowTarget = Out.Zone.transform.position; break;
            case TutStep.Collect: Code("$", cOut); Hint = hCash; ArrowTarget = Out.Cash.Zone.transform.position; break;
            case TutStep.Buy:
                var pad = AffordablePad();
                if (!pad && pads.Count > 0) pad = pads[0];
                if (!pad) break;
                if (Money >= pad.Cost - pad.Paid) { Code("+", D.accent); Hint = hBuild; ArrowTarget = pad.transform.position; }
                else
                {
                    // can't pay for it yet: the arrow shows the next job and the words say why (cash waiting on the dock keeps its own hint)
                    var job = Player.ChooseZone(this);
                    GuideZone(job, top);
                    if (job != Out.Cash.Zone) Hint = hSaveUp;
                }
                break;
            default:
                bool idle = Save.shipped < GuideUntil && StoodIdle();
                var afford = AffordablePad();
                if (PowerLeft > 0 && Save.powerUses < 3 && (top == Item.Gaylord || Sort.InBins > 0)) { Code("07", cOut); Hint = hPower; ArrowTarget = Out.Zone.transform.position; }   // the boost is on a clock: say how to use it
                else if (afford) GuidePad(afford);
                else if (top == Item.Gaylord) { Code("07", cOut); Hint = hShip; ArrowTarget = Out.Zone.transform.position; }
                else if (Rack.Stock == 0 && Orders > 5 && !HasJob(Worker.Job.Restocker)) { Code("03", cBack); Hint = hEmpty; ArrowTarget = Bulk.Slots.Count > 0 ? Bulk.Zone.transform.position : Dock.Zone.transform.position; }
                else if (idle) GuideZone(Player.ChooseZone(this), top);
                break;
        }
        // a few tutorial steps can't happen yet: say why instead of pointing at an empty station
        if (step == TutStep.Pick && Rack.Stock == 0 && top != Item.Carton) { Code("02", cBulk); Hint = "First get boxes from storage"; ArrowTarget = Bulk.Zone.transform.position; }
        if (step == TutStep.TakeParcels && Pack.Cart.Empty && Pack.OnOutfeed == 0) { Code(Pack.OnInfeed > 0 ? "05B" : "04", Pack.OnInfeed > 0 ? cPack : cRack); Hint = Pack.OnInfeed > 0 ? "Keep packing!" : "Get more blue boxes"; ArrowTarget = Pack.OnInfeed > 0 ? Pack.PackZone.transform.position : Rack.Front.transform.position; }
    }

    // ---------------------------------------------------------------- "next job" helper
    // After training, a player who stands still doing nothing for 3 seconds gets the arrow and a hint for the next useful job
    // (the same answer the autoplay bot walks to). It stays up while they walk there and drops once they do some work.
    // Gone for good after GuideUntil boxes: by then they know the floor.
    const int GuideUntil = 100;
    float idleT; bool guideOn; int idleHands; double idleMoney;
    bool StoodIdle()
    {
        int hands = Player.Stack.Count;
        // work = hands or wallet changed (picking, dropping, paying a pad, collecting cash), or packing at the table
        bool worked = hands != idleHands || Save.money != idleMoney || Pack.Packing && Pack.PackZone.PlayerIn;
        idleHands = hands; idleMoney = Save.money;
        if (worked) { idleT = 0; guideOn = false; }
        else if (UI.I.Blocking || Player.Velocity.sqrMagnitude > 0.04f || TerminalZone && TerminalZone.PlayerIn) idleT = 0;   // walking, reading a card or shopping isn't idling
        else if ((idleT += Time.deltaTime) >= 3f) guideOn = true;
        return guideOn;
    }

    Pad padHintFor; string padHint;   // "Build: HIRE PACKER", made once per pad rather than every frame
    void GuidePad(Pad p)
    {
        if (!ReferenceEquals(padHintFor, p)) { padHintFor = p; padHint = "Build: " + p.Label; }
        Code("+", D.accent); Hint = padHint; ArrowTarget = p.transform.position;
    }

    // Chip, hint and arrow for a station zone. Leaves everything alone when there's nothing to say:
    // no zone, the player is already standing on it, or it's the bot's "wait at the table" fallback.
    void GuideZone(Zone z, Item? top)
    {
        if (!z || z.PlayerIn) return;
        // never send the player to a station that can't take what they hold: point at what unblocks it
        if (z == Pack.DropZone && Pack.OnInfeed >= Pack.InfeedCap && !Pack.Jammed) { if (Pack.PackerBot) return; z = Pack.PackZone; if (z.PlayerIn) return; }
        string h;
        if (z == Out.Zone) { Code("07", cOut); h = hShip; }
        else if (z == Sort.DropZone) { Code("06A", cSort); h = hSort; }
        else if (z == Pack.DropZone) { Code("05A", cDrop); h = hDrop; }
        else if (z == Rack.Back) { Code("03", cBack); h = hRestock; }
        else if (z == Bulk.Zone) { Code("02", cBulk); h = top == Item.Pallet ? hStore : hCartons; }
        else if (z == Out.Cash.Zone) { Code("$", cOut); h = hCash; }
        else if (z == Pack.PackZone) { if (Pack.OnInfeed == 0 || Pack.PackerBot) return; Code("05B", cPack); h = hPack; }
        else if (z == Sort.LiftZone) { Code("06B", cCart); h = hLift; }
        else if (z == Pack.CartZone) { Code("05C", cCart); h = hCart; }
        else if (z == Rack.Front) { Code("04", cRack); h = hPick; }
        else if (z == Dock.Zone) { Code("01", cDock); h = hDock; }
        else return;   // a pad or the upgrade terminal: those have their own arrows
        Hint = h; ArrowTarget = z.transform.position;
    }

    // ======================================================================
    void Update()
    {
        float dt = Time.deltaTime;
        if (Input.GetMouseButtonDown(0) || Input.touchCount > 0 || Input.anyKeyDown) Sfx.I.StartMusic();
        if (Mobile.Native && Input.GetKeyDown(KeyCode.Escape)) UI.I.Back();   // Android back button
        if (launching) return;
        UpdateOrders(dt);
        if (blockedAt && !blockedAt.PlayerIn) blockedAt = null;
        UpdateGuidance();
        UpdateQuest();
        UpdateDaily(dt);
        if (dailyQuietT > 0) dailyQuietT -= Time.unscaledDeltaTime;
        if (offlineOwed > 0 && !UI.I.Blocking) ShowOffline();
        if (dailyShownOn != Today && DailyReady && !UI.I.Blocking) { dailyShownOn = Today; if (StreakAtRisk) OfferStreakSave(); else OpenDaily(); }
        if (PowerLeft > 0) { PowerLeft = Mathf.Max(0, PowerLeft - dt); if (PowerLeft <= 0) Sfx.I.PowerDown(); } else if (PowerCooldown > 0) PowerCooldown -= dt;

        if (AutoPlay && TerminalZone && TerminalZone.PlayerIn && (autoBuyT -= dt) <= 0)
        {
            autoBuyT = 0.4f;
            double c = CheapestUpgrade(out int k);
            if (k >= 0 && Money >= c)
            {
                AddMoney(-c, false);
                if (k == 0) Save.lvSpeed++; else if (k == 1) Save.lvCap++; else if (k == 2) Save.lvProfit++; else Save.lvStaff++;
                Meta.OnUpgrade();
                Sfx.I.LevelUp();
            }
        }

        AdaptQuality();
        rateT += dt;
        if (rateT >= 1f)
        {
            double per = earnedThisSecond / rateT;
            if (Save.rateSlow <= 0) Save.rateSlow = Save.rate;   // an older save: start the slow average where the fast one is
            Save.rate = Save.rate * 0.97 + per * 0.03;           // ~33 seconds: the HUD readout
            Save.rateSlow += (per - Save.rateSlow) / 180;        // ~3 minutes: steadies LumpRate
            earnedThisSecond = 0; rateT = 0;
        }
        saveT += dt;
        if (saveT > (dirty ? 3f : 6f)) { saveT = 0; Persist(); }
        if (Dev && Application.absoluteURL.Contains("cheat=1") && Input.GetKeyDown(KeyCode.M)) AddMoney(1000 * DepotMult, true);
    }

    float qT, qFrames; int qLevel;
    void AdaptQuality()
    {
        if (qLevel >= 2) return;
        qT += Time.unscaledDeltaTime; qFrames++;
        if (qT < (qLevel == 0 ? 6f : 4f)) return;
        float fps = qFrames / qT; qT = 0; qFrames = 0;
        if (fps >= 40f) { qLevel = 2; return; }
        qLevel++;
        if (qLevel == 1) { sun.shadows = LightShadows.None; QualitySettings.antiAliasing = 0; }
        WebBridge.Event("quality_drop", (int)fps);
    }

    // ---------------------------------------------------------------- camera
    // The follow camera plus three small moments, all gentle and none of them ever in the player's way:
    //   CamKick  a nudge of a few pixels that is gone in ~0.15 s (a bin going out)
    //   Glance   a build finished near the edge of the screen: the view leans toward it for ~0.6 s and comes back; any input cancels it
    //   the fade a new depot opens behind a short fade to its sky colour (NextDepotSeq), never a hard cut
    Vector3 camBase, camFocus;        // the smoothed follow position (kick and glance never feed back into it) and the point it frames
    bool camSnap;
    float camKick;
    float lookT = -1f; Vector3 lookShift;
    const float LookIn = 0.4f, LookHold = 0.25f, LookOut = 0.45f, LookReach = 3.5f;
    float fadeA; bool fadeRising; int fadeHold; Color fadeColor;
    const float FadeIn = 0.55f;
    Canvas fadeCanvas; UnityEngine.UI.Image fadeImg;

    // A tiny one-shot nudge (world units at the floor; 0.08 is about ten pixels on a phone). Several at once don't add up.
    public void CamKick(float amount = 0.08f)
    {
        if (launching) return;
        camKick = Mathf.Clamp(amount, camKick, 0.3f);
    }

    // a hand on the controls: the stick (touch or mouse drag), a key, or the autoplay bot walking
    bool HandsOn => UI.I.Joy.sqrMagnitude > 0.0001f || Input.touchCount > 0 || Input.anyKey || AutoPlay && Player.Velocity.sqrMagnitude > 0.04f;

    // Lean the view toward something that was just built, but only if it isn't comfortably on screen already,
    // and never while the player is steering.
    void Glance(Vector3 at)
    {
        if (restoring || launching || !Player || UI.I.Blocking || HandsOn) return;
        var v = Cam.WorldToViewportPoint(at + Vector3.up * 0.8f);
        if (v.z > 0 && v.x > 0.16f && v.x < 0.84f && v.y > 0.22f && v.y < 0.84f) return;   // the HUD covers more at the bottom than at the top
        var to = at - camFocus; to.y = 0;
        lookShift = Vector3.ClampMagnitude(to * 0.6f, LookReach);   // far enough to bring it in, never a whip pan
        lookT = 0f;
    }

    void LateUpdate()
    {
        StepFade();
        if (!Player || launching) return;
        float dt = Time.deltaTime;
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        // landscape shows nearly the whole floor; portrait (phones) frames the player's part of it and follows closely
        float t = Mathf.InverseLerp(0.46f, 1.4f, aspect);
        float dist = Mathf.Lerp(32f, 31f, t), follow = Mathf.Lerp(0.95f, 0.35f, t);
        var p = Player.transform.position;
        var focus = new Vector3(Mathf.Clamp(p.x * follow, -Mathf.Lerp(9.5f, 6f, t), Mathf.Lerp(9.5f, 6f, t)), 0,
            Mathf.Clamp(-0.6f + (p.z + 0.6f) * follow, Mathf.Lerp(-1.8f, -5f, t), Mathf.Lerp(5.5f, 3.5f, t)));
        camFocus = focus;
        if (lookT >= 0f)
        {
            lookT += dt;
            // any input hands the view straight back: the target returns at once and the follow smoothing below carries the camera home
            if (HandsOn || UI.I.Blocking || lookT >= LookIn + LookHold + LookOut) lookT = -1f;
            else
            {
                float w = lookT < LookIn ? lookT / LookIn : lookT < LookIn + LookHold ? 1f : 1f - (lookT - LookIn - LookHold) / LookOut;
                focus += lookShift * (w * w * (3f - 2f * w));
            }
        }
        var rot = Quaternion.Euler(Sign.Pitch, 0, 0);
        var want = focus + rot * Vector3.back * dist;
        if (camSnap) { camSnap = false; camBase = want + Vector3.up * 2f; }
        camBase = Vector3.Lerp(camBase, want, 1f - Mathf.Exp(-dt * 6f));
        if (camKick > 0f) camKick = camKick < 0.002f ? 0f : camKick * Mathf.Exp(-dt * 20f);   // 5% left after 0.15 s
        Cam.transform.position = camBase + rot * Vector3.down * camKick;
        Cam.transform.rotation = rot;
    }

    // The full-screen fade: a plain image on its own overlay canvas above the HUD, with no raycaster, so it never takes a touch.
    // NextDepotSeq raises fadeA; from there this lowers it again, on unscaled time, so it can never be left up.
    void StepFade()
    {
        if (fadeA <= 0f) return;   // the usual case: nothing to do, nothing drawn
        if (!fadeRising)
        {
            if (fadeHold > 0) fadeHold--;
            else fadeA = Mathf.Max(0f, fadeA - Mathf.Min(Time.unscaledDeltaTime, 0.05f) / FadeIn);
        }
        float a = UI.I.Paused ? 0f : fadeA * fadeA * (3f - 2f * fadeA);   // the pause menu is never hidden behind it
        if (a <= 0f) { if (fadeCanvas) fadeCanvas.enabled = false; return; }
        if (!fadeCanvas)
        {
            var go = new GameObject("Fade", typeof(RectTransform));
            fadeCanvas = go.AddComponent<Canvas>();
            fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay; fadeCanvas.sortingOrder = 1000;
            var img = new GameObject("cover", typeof(RectTransform));
            img.transform.SetParent(go.transform, false);
            var rt = (RectTransform)img.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            fadeImg = img.AddComponent<UnityEngine.UI.Image>(); fadeImg.raycastTarget = false;
        }
        fadeCanvas.enabled = true;
        if (fadeImg.color != fadeColor) fadeImg.color = fadeColor;
        fadeImg.canvasRenderer.SetAlpha(a);
    }

    // dev: SendMessage("Game", "DevLog", "")
    public void DevLog(string _)
    {
        if (!Dev) return;
        Debug.Log("[DEV] pos=" + Player.transform.position.ToString("F1") + " hands=" + Player.Stack.Count + (Player.Stack.Empty ? "" : " " + Player.Stack.TopType) + " tut=" + (TutStep)Save.tut + " " + Player.DebugState + " rack=" + Rack.Stock + " orders=" + Orders + " money=" + (int)Money);
        foreach (var w in Workers) Debug.Log("[DEV]   " + w.Debug);
    }

    // ======================================================================
    // FX
    public void Toast(string msg)
    {
        if (restoring || !Player) return;
        UI.I.FloatText(Player.transform.position + Vector3.up * 2.8f, msg, Color.white, 40);
    }

    // Says why a station won't hand anything over, once per visit to its zone.
    Zone blockedAt;
    public void Blocked(Zone z, string why)
    {
        if (blockedAt == z) return;
        blockedAt = z;
        Toast(why);
    }

    public void Burst(Vector3 pos, Color c) => StartCoroutine(BurstRing(pos, c));

    readonly Stack<MeshRenderer> burstPool = new Stack<MeshRenderer>();   // rings are reused: one fires on every build, hire and Power Pack

    IEnumerator BurstRing(Vector3 pos, Color c)
    {
        MeshRenderer ring = null; while (burstPool.Count > 0 && !ring) ring = burstPool.Pop();
        if (ring) { ring.transform.position = pos + Vector3.up * 0.05f; ring.gameObject.SetActive(true); } else ring = Kit.FloorQuad("burst", Kit.Ring, c, 0.5f, null, pos, 0.05f);
        float k = 0;
        while (k < 1f)
        {
            k += Time.deltaTime / 0.45f;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 4f, 1f - (1f - k) * (1f - k));
            ring.sharedMaterial.color = Kit.A(c, 1f - k);
            yield return null;
        }
        ring.gameObject.SetActive(false); burstPool.Push(ring);
    }

    IEnumerator PopIn(Transform t)
    {
        if (!t) yield break;
        var s = t.localScale;
        float k = 0;
        while (k < 1f && t)
        {
            k += Time.deltaTime / 0.45f;
            t.localScale = s * Kit.EaseOutBack(Mathf.Clamp01(k));
            yield return null;
        }
        if (t) t.localScale = s;
        NavGrid.MarkDirty();
    }
}
