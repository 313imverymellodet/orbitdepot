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
        dailyBtn = (RectTransform)Button(hud, "DAILY", new Vector2(1, 1), new Vector2(-92, -204), new Vector2(124, 100), Kit.A(Panel, 0.95f), Color.white, OpenMissions, out var dt).transform;
        dt.fontSize = 30;
        var badge = Img(dailyBtn, HudArt.Disc, new Vector2(1, 1), new Vector2(-8, -8), new Vector2(48, 48)); badge.color = Kit.Hex("#ff3b4e");
        dailyBadge = badge.rectTransform;
        dailyCount = Txt(dailyBadge, "", 28, new Vector2(.5f, .5f), Vector2.zero, Color.white, TextAnchor.MiddleCenter, 48);
        dropBtn = (RectTransform)Button(hud, "SUPPLY\nDROP", new Vector2(1, 1), new Vector2(-92, -324), new Vector2(124, 100), Gold, Ink, () => Game.I.OpenDrop(), out var pt).transform;
        pt.fontSize = 26; pt.rectTransform.sizeDelta = new Vector2(124, 100);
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
            var bar = new HudBar(row, new Vector2(0, .5f), new Vector2(36 + 180, -12), new Vector2(360, 22), done ? Green : Gold, Color.white, 0, 0, F);
            bar.Set(g.MissionProgress(i), 10f);
            var count = Txt(row, g.MissionCountText(i), 26, new Vector2(0, .5f), new Vector2(36, -46), Soft, TextAnchor.MiddleLeft, 400); count.rectTransform.pivot = new Vector2(0, .5f);
            if (claimed) Txt(row, "CLAIMED", 32, new Vector2(1, .5f), new Vector2(-140, 0), Green, TextAnchor.MiddleCenter, 230);
            else if (done) { Button(row, "+" + Kit.Money(reward), new Vector2(1, .5f), new Vector2(-140, 0), new Vector2(230, 100), Kit.Hex("#35C46A"), Color.white, () => { g.ClaimMission(at, reward); OpenMissions(); }, out var bt); bt.fontSize = 38; }
            else { Txt(row, "+" + Kit.Money(reward), 38, new Vector2(1, .5f), new Vector2(-140, 0), Gold, TextAnchor.MiddleCenter, 230); }
        }
        if (g.MissionBonusClaimed) Txt(card, "ALL DONE! NEW MISSIONS TOMORROW", 34, new Vector2(.5f, 0), new Vector2(0, 150), Green, TextAnchor.MiddleCenter, 820);
        else if (g.AllMissionsClaimed)
        {
            if (ad) Button(card, (WebBridge.AdFree ? "FREE: " : "WATCH AD: ") + "BONUS 2× (" + Kit.Money(bonus * 2) + ")", new Vector2(.5f, 0), new Vector2(0, 260), new Vector2(760, 120), Gold, Ink, () => { CloseModal(); g.ClaimMissionBonus(bonus, true); }, out _);
            Button(card, "CLAIM BONUS " + Kit.Money(bonus), new Vector2(.5f, 0), new Vector2(0, 110), new Vector2(760, 120), Kit.Hex("#35C46A"), Color.white, () => { CloseModal(); g.ClaimMissionBonus(bonus, false); }, out _);
        }
        else Txt(card, "FINISH ALL 3 FOR A " + Kit.Money(bonus) + " BONUS", 34, new Vector2(.5f, 0), new Vector2(0, 150), Gold, TextAnchor.MiddleCenter, 820);
        WebBridge.Event("open_missions");
    }
}
