using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// What brings players back each day, and the optional videos around it:
//   - three daily missions with a bonus for finishing all three
//   - SUPPLY DROP: a crate every few minutes of play, worth exactly what the card says (a video triples it)
//   - streak saver: one missed day can be rescued instead of starting the daily reward over
//   - Apple's own rating prompt, asked once per version right after a win
//   - the NO ADS offer, after the player has chosen to watch a few videos
// House rules: every amount is shown before the tap, a video only ever follows a tap, nothing depends on what a player
// spends, and there are no random prizes.
public enum MissionType { Ship, Pack, Earn, Buy, Drop }

public partial class Game
{
    struct MissionKind { public string text; public bool money; public Func<Game, double> goal; public Func<Game, bool> open; }
    static readonly MissionKind[] MissionKinds =
    {
        new MissionKind { text = "Ship {0} boxes", goal = g => 40 + 30 * g.StaffCount },
        new MissionKind { text = "Pack {0} boxes", goal = g => 40 + 30 * g.StaffCount },
        new MissionKind { text = "Earn {0}", money = true, goal = g => Math.Max(200 * g.DepotMult, g.IncomePerMin * 8) },
        new MissionKind { text = "Buy {0} upgrades or expansions", goal = g => 2, open = g => g.ThingsToBuy >= 4 },
        new MissionKind { text = "Open {0} supply drops", goal = g => 2 },
    };

    // ---------------------------------------------------------------- daily missions
    public int MissionCount => Save.mKind.Count;
    public string MissionText(int i) { var k = MissionKinds[Save.mKind[i]]; return string.Format(k.text, k.money ? Kit.Money(Save.mGoal[i]) : Save.mGoal[i].ToString()); }
    public float MissionProgress(int i) => (float)Math.Min(1, Save.mProg[i] / Save.mGoal[i]);
    public string MissionCountText(int i)
    {
        double p = Math.Min(Save.mProg[i], Save.mGoal[i]);
        return MissionKinds[Save.mKind[i]].money ? Kit.Money(Math.Floor(p)) + " / " + Kit.Money(Save.mGoal[i]) : Math.Floor(p) + " / " + Save.mGoal[i];
    }
    public bool MissionDone(int i) => Save.mProg[i] >= Save.mGoal[i];
    public bool MissionClaimed(int i) => Save.mClaimed[i];
    public bool AllMissionsClaimed { get { foreach (var c in Save.mClaimed) if (!c) return false; return Save.mClaimed.Count > 0; } }
    public bool MissionBonusClaimed => Save.mBonus;
    public double MissionReward => Math.Round(Math.Max(80 * DepotMult, LumpPerMin * 2));
    public double MissionBonus => Math.Round(Math.Max(250 * DepotMult, LumpPerMin * 6));
    // the DAILY button appears after the first quest, once its banner has cleared (players who already had the hub keep it: see DailyUnlocked)
    public bool DailyHubOpen => DailyUnlocked && (dailyQuietT <= 0 || Save.mDay > 0);
    public int ClaimsWaiting
    {
        get
        {
            int n = AllMissionsClaimed && !Save.mBonus ? 1 : 0;
            for (int i = 0; i < MissionCount; i++) if (MissionDone(i) && !MissionClaimed(i)) n++;
            return n;
        }
    }
    public int StreakDays => Save.dailyDay > 0 && Today - Save.dailyDay <= 1 ? Save.dailyStreak + 1 : 0;

    // upgrades and expansions still on sale here, so "buy 2" is never asked of a finished floor
    int ThingsToBuy
    {
        get
        {
            int n = 0;
            foreach (var d in padDefs) if (d.id != "newdepot" && !Save.done.Contains(d.id)) n++;
            if (TerminalZone) n += UpgradeMax[0] + UpgradeMax[1] + UpgradeMax[2] - Save.lvSpeed - Save.lvCap - Save.lvProfit;
            return n;
        }
    }

    // Three different missions a day, the same all day. Goals are fixed when the day's set is dealt.
    void DealMissions()
    {
        Save.mDay = Today; Save.mBonus = false;
        Save.mKind.Clear(); Save.mGoal.Clear(); Save.mProg.Clear(); Save.mClaimed.Clear();
        var pool = new List<int>();
        for (int k = 0; k < MissionKinds.Length; k++) if (MissionKinds[k].open == null || MissionKinds[k].open(this)) pool.Add(k);
        var rng = new System.Random(Today);
        for (int i = 0; i < 3; i++)
        {
            int at = rng.Next(pool.Count), kind = pool[at]; pool.RemoveAt(at);
            Save.mKind.Add(kind); Save.mGoal.Add(Math.Round(MissionKinds[kind].goal(this))); Save.mProg.Add(0); Save.mClaimed.Add(false);
        }
        dirty = true;
    }

    public void Progress(MissionType type, double amount = 1)
    {
        if (Save.mDay != Today) return;
        int i = Save.mKind.IndexOf((int)type);
        if (i < 0 || Save.mClaimed[i] || MissionDone(i)) return;
        Save.mProg[i] += amount;
        dirty = true;
        if (MissionDone(i)) { Sfx.I.QuestDone(); Toast("MISSION DONE: " + MissionText(i).ToUpper()); }
    }

    public void ClaimMission(int i, double amount)
    {
        if (i >= MissionCount || !MissionDone(i) || Save.mClaimed[i]) return;
        Save.mClaimed[i] = true;
        Meta.OnMission();
        AddMoney(amount, true, true);
        ClaimFeel();
        WebBridge.Event("mission_" + (MissionType)Save.mKind[i]);
        Persist();
    }

    public void ClaimMissionBonus(double amount, bool video)
    {
        if (!AllMissionsClaimed || Save.mBonus) return;
        void Pay(int mult)
        {
            if (Save.mBonus) return;
            Save.mBonus = true;
            AddMoney(amount * mult, true, true);
            ClaimFeel();
            UI.I.Celebrate("ALL MISSIONS DONE", "+" + Kit.Money(amount * mult), "Your crew is proud of you", Kit.Hex("#FFC93C"));
            WebBridge.Event("missions_bonus");
            Persist();
            AskForReview();
        }
        if (video) Rewarded("ad_missions2x", ok => Pay(ok ? 2 : 1)); else Pay(1);
    }

    // a claimed reward lands the same way every time: its own sound, a tap in the hand, coins at your feet
    void ClaimFeel()
    {
        Sfx.I.Claim();
        Haptic.Medium();
        if (Player) Fx.Coins(Player.transform.position);
    }

    // ---------------------------------------------------------------- supply drop
    const float DropEvery = 300f;
    float dropT = 120f;
    public bool DropReady { get; private set; }
    public void OpenDrop()
    {
        if (!DropReady || UI.I.Blocking) return;
        double amount = Math.Round(Math.Max(40 * DepotMult, LumpPerMin) * Meta.DropMult);
        void Take(int mult)
        {
            if (!DropReady) return;
            DropReady = false; dropT = DropEvery;
            AddMoney(amount * mult, true, true);
            Sfx.I.Claim();
            Toast("+" + Kit.Money(amount * mult));
            Progress(MissionType.Drop);
            Meta.OnCrate();
        }
        string body = "A passing freighter left a crate on your dock.\nInside: " + Kit.Money(amount) + ".";
        if (WebBridge.AdsAvailable)
            UI.I.Confirm("SUPPLY DROP", body, "TAKE " + Kit.Money(amount), () => Take(1), "TAKE 3× (" + Kit.Money(amount * 3) + ")", () => Rewarded("ad_drop3x", ok => Take(ok ? 3 : 1)));
        else UI.I.Confirm("SUPPLY DROP", body, "TAKE " + Kit.Money(amount), () => Take(1));
    }

    // ---------------------------------------------------------------- streak saver
    // Exactly one missed day with a streak worth keeping. With no video to show, the rescue is free.
    bool StreakAtRisk => Save.dailyDay > 0 && Save.dailyStreak >= 1 && Today - Save.dailyDay == 2 && Save.streakSaved != Today;
    void OfferStreakSave()
    {
        void Keep() { Save.streakSaved = Today; Persist(); OpenDaily(); }
        string body = "You missed a shift yesterday. Keep your " + (Save.dailyStreak + 1) + "-day streak going, or start again from day 1?";
        if (!WebBridge.AdsAvailable) { UI.I.Confirm("STREAK SAVED!", "You missed a shift yesterday. This one's on us: your " + (Save.dailyStreak + 1) + "-day streak carries on.", "THANKS!", Keep); return; }
        UI.I.Confirm("STREAK AT RISK", body, "START AGAIN", OpenDaily, "KEEP MY STREAK", () => Rewarded("ad_streak", ok => { if (ok) Keep(); else dailyShownOn = 0; }));   // closed early: ask again
    }

    // ---------------------------------------------------------------- videos, the NO ADS offer, ratings
    void Rewarded(string evt, Action<bool> done)
    {
        bool video = !WebBridge.AdFree;
        if (video) WebBridge.Event(evt + "_tap");   // tapped; evt itself is logged once the reward is earned
        WebBridge.I.ShowRewarded(ok =>
        {
            if (ok) { WebBridge.Event(evt); if (video) Save.videos++; }
            done(ok);
        });
    }

    // After every 4th video the player chose to watch, at most once every 3 days: one card that can simply be closed.
    float offerT;
    bool NoAdsOfferDue => Mobile.Native && !Ads.AdFree && Ads.CanBuyRemoveAds && Save.videos - Save.offerVideos >= 4 && Today - Save.offerDay >= 3;
    void OfferNoAds()
    {
        Save.offerVideos = Save.videos; Save.offerDay = Today;
        WebBridge.Event("noads_offer");
        Persist();
        UI.I.Confirm("SKIP THE VIDEOS?", "NO ADS gives you every video reward instantly, for good. One payment of " + Ads.RemoveAdsPrice + ", no subscription.", "GET NO ADS", () => { WebBridge.Event("noads_offer_buy"); Ads.BuyRemoveAds(); }, null, null, "NOT NOW");
    }

    // Apple's own prompt (it decides whether to show, at most 3 times a year). Asked after a new depot, a finished mission set or a day-3 streak.
    void AskForReview()
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (PlayerPrefs.GetString("review_asked", "") == Application.version) return;
        StartCoroutine(Review());
#endif
    }
#if UNITY_IOS && !UNITY_EDITOR
    IEnumerator Review()
    {
        yield return new WaitForSecondsRealtime(3.5f);   // let the celebration finish
        if (UI.I.Blocking || Ads.Showing) yield break;
        PlayerPrefs.SetString("review_asked", Application.version); PlayerPrefs.Save();
        systemPromptUntil = Time.unscaledTime + 3f;      // the prompt takes focus: that isn't leaving
        UnityEngine.iOS.Device.RequestStoreReview();
    }
#endif

    void UpdateDaily(float dt)
    {
        if (!DailyHubOpen) return;
        if (Save.mDay != Today && !UI.I.Blocking) DealMissions();
        if (!DropReady && (dropT -= dt) <= 0) { DropReady = true; Sfx.I.Pop(false); }
        offerT = UI.I.Blocking ? 0 : offerT + Time.unscaledDeltaTime;
        if (offerT > 6f && NoAdsOfferDue) OfferNoAds();   // only once play has been quiet for a few seconds
    }

    void NotifyComeback() => Mobile.Notify("comeback", "Your crew misses you", "The floor at " + DepotName + " is waiting. Clock back in and collect your pay.", 3 * 24 * 3600);
}
