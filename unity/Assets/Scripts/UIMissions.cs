using System;
using UnityEngine;
using UnityEngine.UI;

// The DAILY button and its missions card, and the button that appears when a crate is waiting (see GameDaily.cs).
public partial class UI
{
    RectTransform dailyBtn, dailyBadge, dropBtn;
    Text dailyCount;

    void BuildDailyButtons()
    {
        // the right-hand column: pause at -72, DAILY at -204, LEVEL at -336 (UIMeta.cs), SUPPLY DROP at -468, each 124 x 112 with 20 between (132 apart, so the 124 tap areas never touch)
        dailyBtn = (RectTransform)Button(hud, "DAILY", new Vector2(1, 1), new Vector2(-92, -204), new Vector2(124, 112), Kit.A(Panel, 0.95f), Color.white, OpenMissions, out var dt).transform;
        dt.fontSize = 30;
        var badge = Img(dailyBtn, HudArt.Disc, new Vector2(1, 1), new Vector2(-8, -14), new Vector2(48, 48)); badge.color = Kit.Hex("#ff3b4e");   // the button grew 6 upward: the badge stays where it was, clear of the pause button
        dailyBadge = badge.rectTransform;
        dailyCount = Txt(dailyBadge, "", 28, new Vector2(.5f, .5f), Vector2.zero, Color.white, TextAnchor.MiddleCenter, 48);
        dropBtn = (RectTransform)Button(hud, "SUPPLY\nDROP", new Vector2(1, 1), new Vector2(-92, -468), new Vector2(124, 112), Gold, Ink, () => Game.I.OpenDrop(), out var pt).transform;
        pt.fontSize = 28; pt.rectTransform.sizeDelta = new Vector2(124, 112);
    }

    void RefreshDailyButtons()
    {
        var g = Game.I;
        bool hub = g.DailyHubOpen && !Blocking;
        dailyBtn.gameObject.SetActive(hub);
        int n = hub ? g.ClaimsWaiting : 0;
        dailyBadge.gameObject.SetActive(n > 0);
        if (n > 0) { dailyCount.text = n.ToString(); dailyBadge.localScale = Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.08f); }
        bool drop = hub && g.DropReady;
        dropBtn.gameObject.SetActive(drop);
        if (drop) dropBtn.localScale = Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.05f);
    }

    // Runs a payout and, if the money landed there and then (no video in between), sends bills from `from` (a screen
    // point, usually the tapped button) to the wallet, which bumps as each one lands.
    void PayWithBills(Vector3 from, int bills, Action pay)
    {
        double before = Game.I.Money;
        pay();
        if (Game.I.Money > before) CashBurst(from, bills);
    }

    public void OpenMissions()
    {
        var g = Game.I;
        if (g.MissionCount == 0) return;
        // the amounts on the card are the amounts paid, however long it stays open
        double reward = g.MissionReward, bonus = g.MissionBonus;
        bool ad = g.AllMissionsClaimed && !g.MissionBonusClaimed && WebBridge.AdsAvailable;
        var card = Modal(ad ? 1130 : 1000);
        var t = Txt(card, "DAILY MISSIONS", 60, new Vector2(.5f, 1), new Vector2(0, -88), Color.white); Shadow(t, 3);
        var left = DateTime.Now.Date.AddDays(1) - DateTime.Now;
        string streak = g.StreakDays > 0 ? "DAY " + g.StreakDays + " STREAK · " : "";
        Txt(card, streak + "NEW MISSIONS IN " + (left.Hours > 0 ? left.Hours + "H " : "") + left.Minutes + "M", 28, new Vector2(.5f, 1), new Vector2(0, -152), Soft, TextAnchor.MiddleCenter, 800);
        Button(card, "X", new Vector2(1, 1), new Vector2(-70, -74), new Vector2(84, 84), new Color(1, 1, 1, 0.1f), Color.white, CloseModal, out _);
        for (int i = 0; i < g.MissionCount; i++)
        {
            int at = i;
            bool done = g.MissionDone(i), claimed = g.MissionClaimed(i);
            var row = PanelBox(card, new Vector2(.5f, 1), new Vector2(0, -270 - i * 168), new Vector2(860, 148), Kit.A(done ? Green : Cyan, done ? 0.6f : 0.25f), 0.9f);
            var name = Txt(row, g.MissionText(i), 34, new Vector2(0, .5f), new Vector2(36, 34), Color.white, TextAnchor.MiddleLeft, 540); name.rectTransform.pivot = new Vector2(0, .5f);
            FitWidth(name, 34, 550);   // the claim button starts at 605
            var bar = new HudBar(row, new Vector2(0, .5f), new Vector2(36 + 180, -12), new Vector2(360, 22), done ? Green : Gold, Color.white, 0, 0, F);
            bar.Set(g.MissionProgress(i), 10f);
            var count = Txt(row, g.MissionCountText(i), 30, new Vector2(0, .5f), new Vector2(36, -48), Soft, TextAnchor.MiddleLeft, 400); count.rectTransform.pivot = new Vector2(0, .5f);
            if (claimed) Txt(row, "CLAIMED", 32, new Vector2(1, .5f), new Vector2(-140, 0), Green, TextAnchor.MiddleCenter, 230);
            else if (done)
            {
                // Game.ClaimMission plays the claim sound, the buzz and the coins; the card adds bills from this button to the wallet.
                // The card rebuilds inside the payout, so the button's place is read first and the bills start once the new card is up.
                Button cb = null;
                cb = Button(row, "+" + Kit.Money(reward), new Vector2(1, .5f), new Vector2(-140, 0), new Vector2(230, 116), Kit.Hex("#35C46A"), Color.white, () => PayWithBills(cb.transform.position, 6, () => { g.ClaimMission(at, reward); OpenMissions(); }), out var bt);
                bt.fontSize = 38;
            }
            else { Txt(row, "+" + Kit.Money(reward), 38, new Vector2(1, .5f), new Vector2(-140, 0), Gold, TextAnchor.MiddleCenter, 230); }
        }
        if (g.MissionBonusClaimed) Txt(card, "ALL DONE! NEW MISSIONS TOMORROW", 34, new Vector2(.5f, 0), new Vector2(0, 150), Green, TextAnchor.MiddleCenter, 820);
        else if (g.AllMissionsClaimed)
        {
            Button adBtn = null, okBtn = null;
            if (ad) adBtn = Button(card, (WebBridge.AdFree ? "FREE: " : "WATCH AD: ") + "BONUS 2× (" + Kit.Money(bonus * 2) + ")", new Vector2(.5f, 0), new Vector2(0, 260), new Vector2(760, 120), Gold, Ink, () => PayWithBills(adBtn.transform.position, 10, () => { CloseModal(); g.ClaimMissionBonus(bonus, true); }), out _);
            okBtn = Button(card, "CLAIM BONUS " + Kit.Money(bonus), new Vector2(.5f, 0), new Vector2(0, 110), new Vector2(760, 120), Kit.Hex("#35C46A"), Color.white, () => PayWithBills(okBtn.transform.position, 10, () => { CloseModal(); g.ClaimMissionBonus(bonus, false); }), out _);
        }
        else Txt(card, "FINISH ALL 3 FOR A " + Kit.Money(bonus) + " BONUS", 34, new Vector2(.5f, 0), new Vector2(0, 150), Gold, TextAnchor.MiddleCenter, 820);
        WebBridge.Event("open_missions");
    }
}
