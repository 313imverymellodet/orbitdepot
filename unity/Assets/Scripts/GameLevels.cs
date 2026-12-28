using System;
using UnityEngine;

// What the progress in Meta.cs pays in cash. Amounts are sized like the other lump rewards (GameDaily.cs), and the card
// passes back the amount it showed, so what is paid is what was on the button.
public partial class Game
{
    public static string TestSave;   // editor checks only: play from this save, and never touch the real one

    public double LevelCash => Math.Round(Math.Max(40 * DepotMult, LumpPerMin));
    public double WeeklyCash => Math.Round(Math.Max(400 * DepotMult, LumpPerMin * 12));

    // Claims every waiting level up to this one. each: the cash the card showed for one level.
    public int ClaimLevels(int upTo, double each)
    {
        int n = Meta.TakeRoad(upTo);
        if (n == 0) return 0;
        AddMoney(each * n, true, true);
        ClaimFeel();
        WebBridge.Event("level_claim", Meta.D.road);
        Persist();
        return n;
    }

    public bool ClaimWeekly(WeekSet set, int i, double cash)
    {
        if (!Meta.TakeWeekly(set, i)) return false;
        AddMoney(cash, true, true);
        ClaimFeel();
        WebBridge.Event("weekly_claim", set.kind[i]);
        Persist();
        return true;
    }

    // Skills and medals pay no cash, but land the same way.
    public void MedalFeel() => ClaimFeel();
}
