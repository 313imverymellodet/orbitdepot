using System.Collections;
using UnityEngine;

// Synthesized SFX, station ambience and layered music with a theme per depot. No audio files shipped.
public class Sfx : MonoBehaviour
{
    public static Sfx I;
    const int SR = 22050;
    const float TAU = Mathf.PI * 2f;

    AudioSource[] voices; int next;
    AudioClip pop, drop, coin, register, unlock, whoosh, click, trash, deny, levelUp, scan, tape, lift;
    AudioClip horn, maxThunk, powerDown, claim, questDone, airlock, chime;
    float lastScan;
    public bool Muted { get; private set; }
    System.Random rnd = new System.Random(3);
    float N() => (float)(rnd.NextDouble() * 2 - 1);
    // The newer clips take their noise from a second generator, so adding one never changes the noise in the older ones. (The music has its own: Nz.)
    System.Random rnd2 = new System.Random(11);
    float N2() => (float)(rnd2.NextDouble() * 2 - 1);
    // pitch runs: one step counter per sound
    const int RunPop = 0, RunDrop = 1, RunScan = 2, RunTape = 3, RunCoin = 4;
    readonly float[] runLast = new float[5];
    readonly int[] runStep = new int[5];

    void Awake()
    {
        I = this;
        voices = new AudioSource[8];
        for (int i = 0; i < voices.Length; i++) { voices[i] = gameObject.AddComponent<AudioSource>(); voices[i].playOnAwake = false; }
        // Music and hum are synthesized a few milliseconds a frame from the first Update (see Generate): nothing heavy here.
        deck = new AudioSource[2][];
        for (int k = 0; k < 2; k++)
        {
            deck[k] = new AudioSource[3];
            for (int s = 0; s < 3; s++) deck[k][s] = Loop(MusicOff);
        }
        hum = Loop(MusicOff);
        AudioSettings.OnAudioConfigurationChanged += OnAudioReset;
        Build();
    }

    AudioSource Loop(bool mute)
    {
        var a = gameObject.AddComponent<AudioSource>();
        a.loop = true; a.volume = 0f; a.playOnAwake = false; a.mute = mute; a.priority = 0;   // never the voice that gets dropped
        return a;
    }

    public void SetMuted(bool m) { Muted = m; AudioListener.volume = m ? 0 : 1; }
    public static bool MusicOff => PlayerPrefs.GetInt("music_off", 0) == 1;
    // The music toggle mutes the stems and the hum and leaves them running, as it did the old loop: with music off no loop is heard.
    public void SetMusic(bool on)
    {
        PlayerPrefs.SetInt("music_off", on ? 0 : 1); PlayerPrefs.Save();
        for (int k = 0; k < 2; k++) for (int s = 0; s < 3; s++) deck[k][s].mute = !on;
        hum.mute = !on;
    }

    void Play(AudioClip c, float vol, float pitch = 1f)
    {
        var s = voices[next]; next = (next + 1) % voices.Length;
        s.pitch = pitch; s.PlayOneShot(c, vol);
    }

    // Pop, Drop, Scan and Tape climb like coins do; the random detune stays, but small enough that a 4% step still reads as a step.
    // run = false for crew, trucks and belts: only the player's own carrying climbs, or their bursts would push the run to its top note.
    public void Pop(bool run = true) => Play(pop, 0.35f, (run ? Run(RunPop) : 1f) * Random.Range(0.985f, 1.015f));
    public void Drop(bool run = true) => Play(drop, 0.35f, (run ? Run(RunDrop) : 1f) * Random.Range(0.985f, 1.015f));
    public void Register() => Play(register, 0.55f);
    public void Unlock() => Play(unlock, 0.6f);
    public void Whoosh() => Play(whoosh, 0.5f);
    public void Click() => Play(click, 0.4f);
    public void Trash() => Play(trash, 0.4f, Random.Range(0.9f, 1.1f));
    public void Deny() => Play(deny, 0.35f);
    public void LevelUp() => Play(levelUp, 0.6f);
    // warehouse sounds: barcode scanner beep, packing-tape zip, forklift hydraulics
    // Scan and Tape get a 0.5 s window: a pick takes 0.42 s, so at 0.4 s the player's own picking would never chain.
    // run = false for crew and machines, which scan nonstop and would hold the run at its top note.
    public void Scan(bool run = true) { if (Time.unscaledTime - lastScan < 0.06f) return; lastScan = Time.unscaledTime; Play(scan, 0.28f, (run ? Run(RunScan, 0.5f) : 1f) * Random.Range(0.99f, 1.01f)); }
    public void Tape() => Play(tape, 0.4f, Run(RunTape, 0.5f) * Random.Range(0.98f, 1.02f));
    public void Lift() => Play(lift, 0.45f);
    public void MusicBoost() => musicVol = 0.72f;
    // Peak season no longer pitches the track up: it brings in the drive stem (Poll also sees RushLeft, so a restored save gets it too).
    // It opens on the unlock jingle pitched up, then the PA chime once the jingle's run is over.
    public void Rush() { Play(unlock, 0.7f, 1.25f); chimeAt = Time.unscaledTime + 0.5f; rush = true; rushSeen = false; driveGoal = 1f; }
    // ...so it closes on the descending sting pitched up.
    public void RushEnd() { rush = rushSeen = false; Play(powerDown, 0.4f, 1.26f); }
    // Station one-shots: a dock seal letting go (a truck docking), and the two-note PA chime.
    public void Airlock() => Play(airlock, 0.4f, Random.Range(0.95f, 1.05f));
    public void Chime() => Play(chime, 0.5f);
    public void Horn() => Play(horn, 0.45f);
    public void MaxThunk() => Play(maxThunk, 0.5f);
    public void PowerDown() => Play(powerDown, 0.5f);
    public void Claim() => Play(claim, 0.55f);
    public void QuestDone() => Play(questDone, 0.6f);

    // Rapid coins climb in pitch — the "money vacuum" feeling.
    public void Coin() => Play(coin, 0.3f, Run(RunCoin, 0.5f));

    // Each call inside the window is 4% higher than the last (14 steps at most); a pause starts the run over.
    float Run(int id, float window = 0.4f)
    {
        float now = Time.unscaledTime;
        if (now - runLast[id] > window) runStep[id] = 0;
        runLast[id] = now;
        return 1f + Mathf.Min(runStep[id]++, 14) * 0.04f;
    }

    static AudioClip Clip(string n, float[] d) { var c = AudioClip.Create(n, d.Length, 1, SR, false); c.SetData(d, 0); return c; }
    delegate float Gen(float t, float dt);
    static float[] R(float dur, Gen g)
    {
        int n = (int)(SR * dur); var d = new float[n]; float dt = 1f / SR;
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(g(i * dt, dt) * Mathf.Clamp01((n - i) / (SR * 0.01f)), -1, 1);
        return d;
    }

    void Build()
    {
        float ph = 0;
        pop = Clip("pop", R(0.08f, (t, dt) => { ph += TAU * Mathf.Lerp(380, 900, t / 0.08f) * dt; return Mathf.Sin(ph) * Mathf.Exp(-t * 45) * 0.8f; }));
        ph = 0;
        drop = Clip("drop", R(0.09f, (t, dt) => { ph += TAU * Mathf.Lerp(700, 300, t / 0.09f) * dt; return Mathf.Sin(ph) * Mathf.Exp(-t * 40) * 0.8f; }));
        ph = 0;
        coin = Clip("coin", R(0.16f, (t, dt) => { ph += TAU * (t < 0.04f ? 1760 : 2637) * dt; return (Mathf.Sin(ph) + 0.3f * Mathf.Sin(ph * 2)) * Mathf.Exp(-t * 22) * 0.5f; }));
        float[] rn = { 1046.5f, 1318.5f, 1568f };
        ph = 0;
        register = Clip("register", R(0.45f, (t, dt) =>
        {
            float bell = 0;
            int k = Mathf.Min((int)(t / 0.06f), 2);
            ph += TAU * rn[k] * dt;
            bell = Mathf.Sin(ph) * Mathf.Exp(-(t - k * 0.06f) * (k < 2 ? 20 : 7)) * 0.45f;
            float ching = t < 0.03f ? N() * 0.4f * (1 - t / 0.03f) : 0;
            return bell + ching;
        }));
        float[] un = { 523.25f, 659.25f, 783.99f, 1046.5f, 783.99f, 1046.5f, 1318.5f };
        ph = 0;
        unlock = Clip("unlock", R(1.0f, (t, dt) =>
        {
            int k = Mathf.Min((int)(t / 0.075f), 6);
            ph += TAU * un[k] * dt;
            float env = Mathf.Exp(-(t - k * 0.075f) * (k < 6 ? 12 : 3.5f));
            return (Mathf.Sin(ph) + 0.3f * Mathf.Sin(ph * 2) + 0.15f * Mathf.Sin(ph * 3)) * env * 0.38f;
        }));
        float lp = 0;
        whoosh = Clip("whoosh", R(0.5f, (t, dt) => { lp += (N() - lp) * Mathf.Lerp(0.03f, 0.35f, Mathf.Sin(t / 0.5f * Mathf.PI)); return lp * Mathf.Sin(t / 0.5f * Mathf.PI) * 1.2f; }));
        ph = 0;
        click = Clip("click", R(0.04f, (t, dt) => { ph += TAU * 1300 * dt; return Mathf.Sin(ph) * Mathf.Exp(-t * 90) * 0.6f; }));
        lp = 0;
        trash = Clip("trash", R(0.18f, (t, dt) => { lp += (N() - lp) * 0.25f; ph += TAU * 180 * dt; return (lp * 0.8f + Mathf.Sin(ph) * 0.3f) * Mathf.Exp(-t * 18); }));
        ph = 0;
        deny = Clip("deny", R(0.18f, (t, dt) => { ph += TAU * 160 * dt; return Mathf.Sign(Mathf.Sin(ph)) * 0.25f * Mathf.Exp(-t * 10); }));
        ph = 0;
        scan = Clip("scan", R(0.11f, (t, dt) => { ph += TAU * 2900 * dt; return (Mathf.Sin(ph) > 0 ? 0.22f : -0.22f) * (t < 0.1f ? 1f : 0f) * (1f - t / 0.11f); }));
        lp = 0;
        tape = Clip("tape", R(0.32f, (t, dt) => { lp += (N() - lp) * 0.6f; float rasp = Mathf.Sin(t * TAU * 55f) > 0 ? 1f : 0.4f; return lp * rasp * 0.5f * Mathf.Sin(Mathf.Clamp01(t / 0.32f) * Mathf.PI); }));
        ph = 0; lp = 0;
        lift = Clip("lift", R(0.45f, (t, dt) => { ph += TAU * Mathf.Lerp(90, 160, t / 0.45f) * dt; lp += (N() - lp) * 0.1f; return (Mathf.Sin(ph) * 0.35f + lp * 0.25f) * Mathf.Sin(t / 0.45f * Mathf.PI); }));
        float[] lu = { 392f, 523.25f, 659.25f, 783.99f, 1046.5f };
        ph = 0;
        levelUp = Clip("levelup", R(0.7f, (t, dt) =>
        {
            int k = Mathf.Min((int)(t / 0.06f), 4);
            ph += TAU * lu[k] * dt;
            return (Mathf.Sin(ph) + 0.25f * Mathf.Sin(ph * 3)) * Mathf.Exp(-(t - k * 0.06f) * (k < 4 ? 14 : 4)) * 0.4f;
        }));

        // ---- game-feel clips (noise comes from N2, see above)
        float ph2 = 0;
        ph = 0;
        horn = Clip("horn", R(0.42f, (t, dt) =>
        {
            // two toots of a major third (G4 + B4), with a few harmonics so it honks instead of beeping
            bool second = t >= 0.17f;
            float u = second ? t - 0.17f : t;
            float env = Mathf.Clamp01(u / 0.012f) * Mathf.Clamp01(((second ? 0.25f : 0.12f) - u) / (second ? 0.08f : 0.02f));
            ph += TAU * 392f * dt; ph2 += TAU * 493.88f * dt;
            return (Mathf.Sin(ph) + 0.4f * Mathf.Sin(ph * 2) + 0.2f * Mathf.Sin(ph * 3) + Mathf.Sin(ph2) + 0.4f * Mathf.Sin(ph2 * 2) + 0.2f * Mathf.Sin(ph2 * 3)) * env * 0.19f;
        }));
        ph = 0; lp = 0;
        maxThunk = Clip("maxthunk", R(0.16f, (t, dt) =>
        {
            // a low body dropping in pitch, with overtones so it survives a phone speaker, under a soft noise thud
            ph += TAU * Mathf.Lerp(210, 105, Mathf.Clamp01(t / 0.06f)) * dt;
            lp += (N2() - lp) * 0.12f;
            return ((Mathf.Sin(ph) + 0.5f * Mathf.Sin(ph * 2) + 0.2f * Mathf.Sin(ph * 3)) * 0.42f + lp * Mathf.Exp(-t * 70) * 0.9f) * Mathf.Exp(-t * 24) * Mathf.Clamp01(t / 0.004f);
        }));
        float[] pd = { 783.99f, 659.25f, 523.25f, 392f };
        ph = 0;
        powerDown = Clip("powerdown", R(0.5f, (t, dt) =>
        {
            int k = Mathf.Min((int)(t / 0.08f), 3);
            float u = t - k * 0.08f;
            ph += TAU * pd[k] * (k < 3 ? 1f : 1f - 0.25f * Mathf.Clamp01(u / 0.26f)) * dt;   // the last note sags, like something winding down
            return (Mathf.Sin(ph) + 0.3f * Mathf.Sin(ph * 2)) * Mathf.Exp(-u * (k < 3 ? 12 : 6)) * 0.4f;
        }));
        float hp = 0;
        ph = 0; ph2 = 0;
        claim = Clip("claim", R(0.5f, (t, dt) =>
        {
            // "cha": two quick shakes of hiss (the drawer); "ching": a bright two-partial bell with a little shimmer
            float nz = N2(), hiss = nz - hp; hp = nz;
            float cha = t < 0.1f ? hiss * 0.22f * Mathf.Exp(-(t % 0.05f) * 70) : 0;
            float u = t - 0.1f, ching = 0;
            if (u >= 0) { ph += TAU * 2093f * dt; ph2 += TAU * 3135.96f * dt; ching = (Mathf.Sin(ph) + 0.6f * Mathf.Sin(ph2)) * (1f + 0.2f * Mathf.Sin(TAU * 30f * u)) * Mathf.Exp(-u * 9) * 0.36f; }
            return cha + ching;
        }));
        float[] qf = { 659.25f, 659.25f, 783.99f, 1046.5f }, qs = { 0f, 0.11f, 0.19f, 0.3f };
        ph = 0; ph2 = 0;
        questDone = Clip("questdone", R(0.8f, (t, dt) =>
        {
            // "ta, ta-ta, TAAA": the repeated note, the rhythm and the brassier partials keep it apart from LevelUp's even arpeggio
            int k = t < qs[1] ? 0 : t < qs[2] ? 1 : t < qs[3] ? 2 : 3;
            float u = t - qs[k];
            ph += TAU * qf[k] * dt;
            float v = Mathf.Sin(ph) + 0.45f * Mathf.Sin(ph * 2) + 0.25f * Mathf.Sin(ph * 3);
            if (k == 3) { ph2 += TAU * 1318.5f * dt; v += 0.6f * Mathf.Sin(ph2); }   // the held note gets a third on top
            return v * Mathf.Clamp01(u / 0.006f) * Mathf.Exp(-u * (k < 3 ? 10 : 3.5f)) * 0.3f;
        }));

        // ---- station one-shots
        ph = 0; lp = 0; hp = 0;
        airlock = Clip("airlock", R(0.6f, (t, dt) =>
        {
            // a soft clunk as the seal lets go, then a hiss that darkens as the pressure runs out
            float nz = N2(), hiss = nz - hp; hp = nz;
            lp += (hiss - lp) * Mathf.Lerp(0.9f, 0.2f, t / 0.6f);
            ph += TAU * Mathf.Lerp(130, 70, Mathf.Clamp01(t / 0.05f)) * dt;
            return lp * Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 7f) * 0.3f + Mathf.Sin(ph) * Mathf.Exp(-t * 40f) * 0.3f;
        }));
        ph = 0; ph2 = 0;
        chime = Clip("chime", R(2.0f, (t, dt) =>
        {
            // "bing-bong": two struck bars, B5 down to E5. Both notes are in every depot's scale and in the key of the peak-season jingle.
            ph += TAU * 987.77f * dt;
            float v = (Mathf.Sin(ph) + 0.22f * Mathf.Sin(ph * 4f) * Mathf.Exp(-t * 10f)) * Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 3.2f);
            float u = t - 0.42f;
            if (u >= 0) { ph2 += TAU * 659.25f * dt; v += (Mathf.Sin(ph2) + 0.22f * Mathf.Sin(ph2 * 4f) * Mathf.Exp(-u * 10f)) * Mathf.Clamp01(u / 0.004f) * Mathf.Exp(-u * 2.6f); }
            return v * 0.3f;
        }));
    }

    // ================================================================== music
    // One kit, three depot themes, all on the white keys so a cross-fade between any two never clashes:
    //   Luna    84 bpm  Fmaj7 Em7 Dm7 Cmaj7, then Fmaj7 Em7 Am7 G9sus: the original lo-fi loop plus a second four bars
    //   Mars    90 bpm  D dorian (Dm9 G9 vamp, then Fmaj9 Em7 Dm9 G9), syncopated overdriven bass, a shaker
    //   Europa  72 bpm  A minor with a lydian B (Am9 Fmaj7 Cmaj9 Gadd9, then Fmaj7#11 Em7 Dm9 Gsus), glass bells, a pad, half-time drums
    // Each is rendered as three stems: bed (always on), lead (crew of 3 or more), drive (sixteenth hats: Power Pack and peak season).
    // The bed and lead are 8 bars; the drive is 2 bars, exactly a quarter of the loop in samples. All three start on one
    // dspTime with PlayScheduled and are only ever faded, never stopped apart, so they stay sample-locked.
    const int Bed = 0, Lead = 1, Drive = 2;
    static readonly int[] BeatLen = { 15750, 14700, 18375 };   // samples per beat: these tempos land on whole samples
    static readonly float[] BedGain = { 0.9f, 0.9f, 0.9f }, LeadGain = { 1f, 1f, 1f }, DriveGain = { 1.6f, 1.6f, 2.2f };
    // MIDI notes. Chords: 8 bars x 4 voices.
    static readonly byte[][] Chords =
    {
        new byte[] { 53,57,60,64, 52,55,59,62, 50,53,57,60, 48,52,55,59,   53,57,60,64, 52,55,59,62, 55,57,60,64, 53,57,60,62 },
        new byte[] { 53,57,60,64, 53,57,59,62, 53,57,60,64, 53,57,59,62,   52,55,57,60, 52,55,59,62, 53,57,60,64, 53,57,59,62 },
        new byte[] { 60,64,67,71, 60,64,65,69, 59,62,64,67, 59,62,67,69,   60,64,69,71, 59,62,64,67, 60,64,65,69, 60,62,67,69 },
    };
    static readonly byte[][] Roots =
    {
        new byte[] { 41, 40, 38, 36, 41, 40, 45, 43 },
        new byte[] { 38, 43, 38, 43, 41, 40, 38, 43 },
        new byte[] { 45, 41, 48, 43, 41, 40, 38, 43 },
    };
    // Mars: the three eighths that end each bar of the bass riff
    static readonly byte[] MarsRiff = { 41,43,45, 47,45,40, 45,48,45, 50,47,43, 45,48,45, 43,47,43, 41,43,45, 47,45,40 };
    // the bed's sparse bell: beats 1 and 3 of each bar
    static readonly byte[][] Bells =
    {
        new byte[] { 76,72, 76,76, 76,72, 76,76,   76,72, 74,71, 72,76, 74,69 },
        new byte[] { 74,81, 79,83, 74,81, 79,74,   76,84, 74,83, 74,81, 79,83 },
        new byte[] { 76,83, 84,81, 79,76, 74,83,   84,81, 83,79, 81,77, 79,74 },
    };
    // lead stems: pairs of (sixteenth step in the 8-bar loop, note). They play off the beat, between the bells.
    static readonly byte[][] Leads =
    {
        new byte[] { 4,69, 6,72, 10,69, 12,67,   20,67, 22,71, 26,74, 30,71,   36,69, 38,72, 42,74, 44,77,   52,76, 54,74, 58,71, 60,67,
                     66,69, 68,72, 70,76, 74,79, 78,76,   84,74, 86,71, 90,67, 92,69, 94,71,   100,72, 102,76, 106,79, 108,76,   116,74, 118,72, 122,69, 124,67 },
        new byte[] { 2,69, 4,74, 6,77, 10,76, 12,74,   18,71, 20,74, 22,77, 26,76, 28,74, 30,71,   34,69, 36,74, 38,76, 42,77, 44,81,   50,79, 52,77, 54,74, 58,71, 60,74,
                     66,72, 68,76, 70,79, 74,81, 76,79, 78,76,   82,74, 84,76, 86,79, 90,71, 92,74,   98,77, 100,76, 102,74, 106,72, 108,69,   114,71, 116,74, 118,77, 122,76, 124,74 },
        new byte[] { 2,69, 4,72, 6,76, 12,79, 14,76,   18,69, 20,72, 22,77, 28,76, 30,72,   34,67, 36,72, 38,74, 44,76, 46,79,   50,67, 52,71, 54,74, 60,81, 62,74,
                     66,69, 68,72, 70,76, 76,83, 78,81,   82,67, 84,71, 86,76, 92,79, 94,74,   98,65, 100,69, 102,74, 108,74, 110,77,   114,67, 116,72, 118,74, 124,79, 126,74 },
    };

    const float MusicVol = 0.6f, HumVol = 0.12f;
    const float StartLead = 0.15f;          // PlayScheduled this far ahead: longer than any device's mix buffer
    const double GenBudget = 0.003;         // seconds of synthesis per frame while a theme is being built
    AudioSource[][] deck;                   // two decks of three stems: one plays, the other is free for the next depot
    AudioSource hum;
    readonly AudioClip[][] deckClip = { new AudioClip[3], new AudioClip[3] };
    readonly int[] deckDepot = { -1, -1 };  // which depot's clips a deck holds, -1 = none
    readonly bool[] deckOn = new bool[2];
    readonly float[] deckGain = new float[2], deckQuiet = new float[2];
    int live = -1, pending = -1;            // the deck that should be heard; a deck whose clips are ready but not started
    bool started, genBusy, rush, rushSeen, humOn, relaunch;
    int deadPolls;
    float musicVol = MusicVol, xfade = 0.6f, xfadeWait, leadGain, driveGain, leadGoal, driveGoal, humGain, pollT, chimeAt;
    AudioClip humClip;

    public void StartMusic() { started = true; }

    void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (chimeAt > 0f && Time.unscaledTime >= chimeAt) { chimeAt = 0f; Chime(); }
        if ((pollT -= dt) <= 0f) { pollT = 0.25f; Poll(); }
        if (!started) return;
        if (relaunch) { relaunch = false; Relaunch(); }
        if (humClip != null && !humOn) { humOn = true; hum.clip = humClip; hum.volume = 0f; hum.Play(); }
        if (humOn && humGain < 1f) { humGain = Mathf.MoveTowards(humGain, 1f, dt / 1.5f); hum.volume = HumVol * humGain; }
        if (pending >= 0) { Launch(pending); xfade = live < 0 ? 0.6f : 1.5f; live = pending; pending = -1; }

        leadGain = Mathf.MoveTowards(leadGain, leadGoal, dt / 0.9f);
        driveGain = Mathf.MoveTowards(driveGain, driveGoal, dt / 0.6f);
        if (xfadeWait > 0f) { xfadeWait -= dt; return; }   // the new deck has not reached its start time yet: hold both where they are
        for (int k = 0; k < 2; k++)
        {
            if (!deckOn[k]) continue;
            if (k != live && deckGain[k] <= 0f)
            {
                if ((deckQuiet[k] += dt) > 0.1f) Retire(k);   // the mixer has had its zero volume for a few blocks: stopping it now cannot pop
                continue;
            }
            deckGain[k] = Mathf.MoveTowards(deckGain[k], k == live ? 1f : 0f, dt / xfade);
            SetDeckVolume(k);
        }
    }

    void SetDeckVolume(int k)
    {
        // equal-power across the two decks; smoothstep for the layers inside one
        float v = musicVol * Mathf.Sin(deckGain[k] * Mathf.PI * 0.5f);
        var s = deck[k];
        s[Bed].volume = v;
        s[Lead].volume = v * leadGain * leadGain * (3f - 2f * leadGain);
        s[Drive].volume = v * driveGain * driveGain * (3f - 2f * driveGain);
    }

    // Four times a second: read the game and set what the music should be doing. Rush()/RushEnd() also set it at once.
    void Poll()
    {
        var g = Game.I;
        int depot = 0, crew = 0; bool hot = rush;
        if (g != null)
        {
            depot = ((g.DepotIndex % 3) + 3) % 3; crew = g.StaffCount;
            // Rush() holds the drive until RushEnd(), or until the game's own timer has been seen to run and stop (so it cannot stick on)
            if (g.RushLeft > 0f) rushSeen = true; else if (rushSeen) rush = rushSeen = false;
            hot = rush || g.PowerLeft > 0f || g.RushLeft > 0f;
        }
        leadGoal = crew >= 3 ? 1f : 0f;
        driveGoal = hot ? 1f : 0f;
        // A call, Siri or an alarm can stop the loops without an audio reset being reported: if the live deck or the hum has been
        // silent for two polls while it should be playing, start it again (the old loop came back on the next touch).
        bool can = started && !AudioListener.pause && xfadeWait <= 0f;
        bool deckDead = can && live >= 0 && deckOn[live] && !deck[live][Bed].isPlaying, humDead = can && humOn && !hum.isPlaying;
        deadPolls = deckDead || humDead ? deadPolls + 1 : 0;
        if (deadPolls >= 2)
        {
            deadPolls = -6;   // if it does not take (the interruption is still on), try again every two seconds, not every poll
            if (deckDead) relaunch = true; else hum.Play();
        }
        if (genBusy || pending >= 0 || (live >= 0 && deckDepot[live] == depot)) return;
        int k = live < 0 ? 0 : 1 - live;
        if (deckDepot[k] < 0) StartCoroutine(Generate(depot, k));   // else the last cross-fade is still clearing that deck: next poll
    }

    void Launch(int k)
    {
        double at = AudioSettings.dspTime + StartLead;
        for (int s = 0; s < 3; s++) { var a = deck[k][s]; a.clip = deckClip[k][s]; a.volume = 0f; a.PlayScheduled(at); }
        deckOn[k] = true; deckGain[k] = 0f; deckQuiet[k] = 0f; xfadeWait = StartLead;
    }

    void Retire(int k)
    {
        for (int s = 0; s < 3; s++)
        {
            var a = deck[k][s]; a.Stop(); a.clip = null;
            if (deckClip[k][s] != null) Destroy(deckClip[k][s]);
            deckClip[k][s] = null;
        }
        deckOn[k] = false; deckGain[k] = 0f; deckDepot[k] = -1;
    }

    // An audio device change resets Unity's audio and stops every source: put the music back (the old loop came back on the next touch).
    void OnAudioReset(bool deviceChanged) { relaunch = true; }
    void Relaunch()
    {
        if (live >= 0)
        {
            if (deckOn[1 - live]) Retire(1 - live);
            Launch(live);
        }
        if (humOn && !hum.isPlaying) hum.Play();
    }
    void OnDestroy() { AudioSettings.OnAudioConfigurationChanged -= OnAudioReset; }

    // ---- synthesis, a few milliseconds a frame
    float[] gBed, gRaw, gLead, gDrive;
    int gTh, gBeat;
    float bassLp, bassLp2, bassDuck;
    uint rs;
    double sliceEnd;
    float Nz() { rs ^= rs << 13; rs ^= rs >> 17; rs ^= rs << 5; return (int)rs * (1f / 2147483648f); }
    bool SliceOver() => Time.realtimeSinceStartupAsDouble >= sliceEnd;
    void NewSlice() { sliceEnd = Time.realtimeSinceStartupAsDouble + GenBudget; }

    const int Parts = 10;
    IEnumerator Generate(int th, int k)
    {
        genBusy = true;
        yield return null;
        gTh = th; gBeat = BeatLen[th];
        int n = gBeat * 32;
        gBed = new float[n];
        yield return null;
        gRaw = new float[n];
        yield return null;
        NewSlice();
        rs = 0x2545F491u + (uint)th * 7919u;
        // A step is one part of one bar, the heavy parts split four ways again: each is well under a millisecond of work.
        for (int part = 0; part < Parts; part++)
        {
            if (part == 7)   // the bed is finished: make its clip (SetData copies), and its buffer becomes the lead's
            {
                yield return null;
                deckClip[k][Bed] = Clip("bed" + th, Finish(gBed, BedGain[th]));
                gLead = gBed; gBed = null;
                yield return null;
                NewSlice();
            }
            else if (part == 9)
            {
                yield return null;
                deckClip[k][Lead] = Clip("lead" + th, Finish(gLead, LeadGain[th]));
                gLead = null; gDrive = new float[gBeat * 8];
                yield return null;
                NewSlice();
            }
            for (int bar = 0; bar < (part == 9 ? 2 : 8); bar++)
                for (int sub = 0; sub < 4; sub++)
                {
                    RenderPart(part, bar, sub);
                    if (SliceOver()) { yield return null; NewSlice(); }
                }
        }
        yield return null;
        deckClip[k][Drive] = Clip("drive" + th, Finish(gDrive, DriveGain[th]));
        gDrive = null; gRaw = null;
        deckDepot[k] = th; pending = k;
        if (humClip == null) { yield return null; humClip = Clip("hum", HumLoop()); }
        genBusy = false;
    }

    static float[] Finish(float[] d, float gain)
    {
        for (int i = 0; i < d.Length; i++) d[i] = Mathf.Clamp(d[i] * gain, -1f, 1f);
        return d;
    }

    void RenderPart(int part, int bar, int sub)
    {
        int th = gTh, beat = gBeat, o = bar * 4 * beat, h = beat / 2;
        float sec = (float)beat / SR;
        var c = Chords[th];
        if (sub > 0 && part != 1 && part != 2 && part != 3 && part != 7) return;
        switch (part)
        {
            case 0: Drums(th, bar, o, beat); break;
            case 1:   // e-piano: the bar's chord on beat 1 (one voice per step) ...
                if (th == 0) Stab(bar, sub, o, 4 * beat, 0.05f, 1.6f, 0.4f);
                else if (th == 1) Stab(bar, sub, o, 4 * beat, 0.05f, 2.6f, 0.55f);
                else Stab(bar, sub, o, 4 * beat, 0.03f, 1.1f, 0.3f);
                break;
            case 2:   // ... and again off the beat (Luna: the "and" of 2; Mars adds the "and" of 3). Europa holds a pad instead.
                if (th == 0) Stab(bar, sub, o + 3 * h, 5 * h, 0.03f, 2.2f, 0.4f);
                else if (th == 1) { Stab(bar, sub, o + 3 * h, 5 * h, 0.035f, 4.5f, 0.55f); Stab(bar, sub, o + 5 * h, 3 * h, 0.028f, 4.5f, 0.55f); }
                else Tone(gBed, o, 4f * sec + 0.9f, Hz(c[bar * 4 + sub]), 0.015f, 0f, 0.7f, 1f);
                break;
            case 3:   // bells on beats 1 and 3: plain sines on Luna and Mars, glass with long tails on Europa
                {
                    int i = sub & 1, at = o + i * 2 * beat; float f = Hz(Bells[th][bar * 2 + i]);
                    if (th == 2) Glass(gBed, at, f, i == 0 ? 0.036f : 0.03f, 1.1f, sub < 2);
                    else if (sub < 2) Tone(gBed, at, 1.6f, f, th == 0 ? 0.045f : 0.04f, 5f);
                }
                break;
            case 4:   // Europa's air: a slow breath of dark noise under each bar
                if (th == 2) Hit(gBed, o, 0.05f, 1.2f, 0.2f, 1.3f);
                break;
            case 5:   // bass notes go to their own buffer; part 6 filters, ducks and mixes them
                float r = Hz(Roots[th][bar]);
                if (th == 0) { BassNote(gRaw, o, 3.5f * sec, r, 0f, 0f); BassNote(gRaw, o + 7 * h, 0.5f * sec, r * 1.5f, 0f, 0f); }
                else if (th == 1)
                {
                    BassNote(gRaw, o, 1.4f * sec, r, 2f, 0.2f); BassNote(gRaw, o + 3 * h, 0.95f * sec, r, 2f, 0.2f);
                    for (int i = 0; i < 3; i++) BassNote(gRaw, o + (5 + i) * h, 0.5f * sec, Hz(MarsRiff[bar * 3 + i]), 2f, 0.2f);
                }
                else BassNote(gRaw, o, 3.8f * sec, r, 0f, 0f);
                break;
            case 6:   // (low-pass, second pole, level, duck depth, which eighths duck: every beat, or on Mars under its three kicks)
                if (th == 0) BassMix(bar, 0.2f, 1f, 0.28f, 0.4f, 0x55);
                else if (th == 1) BassMix(bar, 0.3f, 0.1f, 0.69f, 0.35f, 0x29);   // the clipped bass needs a steeper filter, or its fizz is all a phone plays
                else BassMix(bar, 0.15f, 1f, 0.28f, 0.2f, 0x55);
                break;
            case 7:   // the lead, dry, into the bass buffer (free again) ...
                if (bar == 0 && sub == 0) System.Array.Clear(gRaw, 0, gRaw.Length);
                LeadBar(th, bar, sub, beat);
                break;
            case 8:   // ... then into its stem with two echoes a dotted eighth apart. Echoes wrap round the loop like every other tail.
                int n = gRaw.Length, d1 = n - 3 * (beat / 4), d2 = n - 6 * (beat / 4);
                for (int i = o; i < o + 4 * beat; i++) gLead[i] = gRaw[i] + 0.36f * gRaw[(i + d1) % n] + 0.14f * gRaw[(i + d2) % n];
                break;
            case 9: DriveBar(th, bar, o, beat); break;
        }
    }

    void Drums(int th, int bar, int o, int beat)
    {
        var b = gBed; int h = beat / 2, q = beat / 4;
        if (th == 0)
        {
            // the original pattern: kick on 1 and 3, soft snare on 2 and 4, eighth hats
            // (snare 0.142, not the old 0.12: the old snare and hat were one noise source and added in phase; this matches their energy)
            Kick(b, o, 0.5f); Kick(b, o + 2 * beat, 0.5f);
            Hit(b, o + beat, 0.142f, 22f); Hit(b, o + 3 * beat, 0.142f, 22f);
            for (int i = 0; i < 8; i++) Hit(b, o + i * h, 0.05f, 70f);
            if (bar == 5) Kick(b, o + 7 * h, 0.3f);                                               // second half: a pickup kick,
            if (bar == 7) { Hit(b, o + 14 * q, 0.06f, 30f); Hit(b, o + 15 * q, 0.045f, 30f); }    // and two ghost notes that turn the loop around
        }
        else if (th == 1)
        {
            Kick(b, o, 0.5f); Kick(b, o + 3 * h, 0.3f); Kick(b, o + 5 * h, 0.42f);
            Hit(b, o + beat, 0.12f, 24f); Hit(b, o + 3 * beat, 0.12f, 24f);
            for (int i = 0; i < 8; i++) Hit(b, o + i * h, 0.04f, 70f);
            // the shaker: sixteenths with a soft edge, leaning on the off-beat
            for (int i = 0; i < 16; i++) Hit(b, o + i * q, (i & 3) == 2 ? 0.05f : (i & 1) == 1 ? 0.032f : 0.02f, 40f, 0.5f, 0.014f);
            if (bar == 7) { Hit(b, o + 14 * q, 0.06f, 30f); Hit(b, o + 15 * q, 0.045f, 30f); }
        }
        else
        {
            // half time: a rounder kick, a brushed snare on 3 only
            Kick(b, o, 0.42f, 46f, 55f, 7f); Kick(b, o + 5 * h, 0.22f, 46f, 55f, 7f);
            Hit(b, o + 2 * beat, 0.075f, 13f, 0.6f);
            for (int i = 0; i < 8; i++) Hit(b, o + i * h, 0.026f, 60f);
        }
        // vinyl crackle
        int count = th == 2 ? 16 : 38, len = 4 * beat;
        for (int i = 0; i < count; i++) { int at = o + (int)((rs >> 8) % (uint)len); b[at] += Nz() * 0.15f; }
    }

    void Stab(int bar, int v, int at, int len, float amp, float dec, float idx)
    {
        Fm(gBed, at, (float)len / SR, Hz(Chords[gTh][bar * 4 + v]), amp, dec, 2f, idx, 3f);
    }

    void LeadBar(int th, int bar, int sub, int beat)
    {
        var l = Leads[th]; int q = beat / 4;
        for (int i = 0; i < l.Length; i += 2)
        {
            if (l[i] >> 4 != bar || ((i >> 1) & 3) != sub) continue;
            int at = l[i] * q; float f = Hz(l[i + 1]);
            if (th == 0) Fm(gRaw, at, 1.6f, f, 0.062f, 3.2f, 1f, 0.8f, 6f, 0.004f);            // muted e-piano
            else if (th == 1) Fm(gRaw, at, 1.2f, f, 0.05f, 4.5f, 3f, 0.9f, 9f, 0.003f);        // hollow, clav-like pluck
            else { Tone(gRaw, at, 2.6f, f, 0.042f, 2.2f, 0.004f, 0.1f); Tone(gRaw, at, 1.5f, f * 2f, 0.012f, 5.5f, 0.004f); }   // celesta
        }
    }

    void DriveBar(int th, int bar, int o, int beat)
    {
        var b = gDrive; int q = beat / 4;
        for (int i = 0; i < 16; i++)
        {
            int s = i & 3, at = o + i * q;
            if (th == 2)
            {
                Hit(b, at, s == 0 ? 0.022f : s == 2 ? 0.03f : 0.042f, 110f);     // Europa: light ticks,
                if (s == 2) Hit(b, at, 0.03f, 30f, 0.45f, 0.02f);                // and a shaker on the off-beat
            }
            else
            {
                Hit(b, at, (s & 1) == 1 ? 0.06f : 0.034f, th == 1 ? 100f : 85f); // sixteenth hats; the bed already plays the eighths
                if (s == 2) Hit(b, at, 0.034f, 15f, 0.7f);                       // open hat on the off-beat
                if (th == 0 && (s & 1) == 1) Hit(b, at, 0.028f, 34f, 0.5f, 0.016f);   // Luna has no shaker in the bed: it gets one here
            }
        }
        if (bar == 1) for (int i = 0; i < 4; i++) Hit(b, o + 14 * q + i * (q / 2), 0.03f + 0.008f * i, 90f);   // a roll into the repeat
    }

    // ---- voices. Everything is ADDED into a circular buffer: a tail that runs past the end wraps to the start,
    // so the clip is periodic by construction and the loop point is as smooth as any other sample.
    static readonly float[] sinT = SinTable();
    static float[] SinTable() { var t = new float[2050]; for (int i = 0; i < 2050; i++) t[i] = Mathf.Sin(TAU * i / 2048f); return t; }
    // sine of a phase given in cycles, 0 <= c <= 1 (the table runs one entry past a full turn, so a phase that rounds up to 1 is safe)
    static float Sn(float c) { float x = c * 2048f; int i = (int)x; return sinT[i] + (sinT[i + 1] - sinT[i]) * (x - i); }
    static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

    // A decaying sine, run as a two-pole resonator: two multiplies a sample and the decay comes free.
    static void Tone(float[] b, int at, float len, float f, float amp, float dec, float atk = 0.001f, float rel = 0.03f)
    {
        int n = b.Length, m = (int)(len * SR);
        if (dec > 0f) m = Mathf.Min(m, (int)(SR * 8f / dec));   // 70 dB down: nothing left to hear
        int na = Mathf.Max(1, (int)(atk * SR)), nr = Mathf.Max(1, (int)(rel * SR)), j = at % n;
        double w = 2.0 * System.Math.PI * f / SR, r = System.Math.Exp(-dec / SR), c = 2.0 * r * System.Math.Cos(w), r2 = r * r;
        double y1 = -amp * System.Math.Sin(w) / r, y2 = -amp * System.Math.Sin(2.0 * w) / r2;
        for (int i = 0; i < m; i++)
        {
            double y = c * y1 - r2 * y2; y2 = y1; y1 = y;
            if (i < na) y *= (double)i / na; else if (i >= m - nr) y *= (double)(m - i) / nr;
            b[j] += (float)y;
            if (++j == n) j = 0;
        }
    }

    // Two-operator FM (idx in radians, fading at idxDec): the old loop's e-piano is ratio 2, idx 0.4. The modulator is a resonator too.
    static void Fm(float[] b, int at, float len, float f, float amp, float dec, float ratio, float idx, float idxDec, float atk = 0.001f, float rel = 0.03f)
    {
        int n = b.Length, m = Mathf.Min((int)(len * SR), (int)(SR * 8f / dec));
        int na = Mathf.Max(1, (int)(atk * SR)), nr = Mathf.Max(1, (int)(rel * SR)), j = at % n;
        double w = 2.0 * System.Math.PI * f * ratio / SR, r = System.Math.Exp(-idxDec / SR), c = 2.0 * r * System.Math.Cos(w), r2 = r * r, x = idx / TAU;
        double y1 = -x * System.Math.Sin(w) / r, y2 = -x * System.Math.Sin(2.0 * w) / r2;
        float p = 0f, dp = f / SR, e = amp, ke = Mathf.Exp(-dec / SR);
        for (int i = 0; i < m; i++)
        {
            double y = c * y1 - r2 * y2; y2 = y1; y1 = y;
            float ph = p + (float)y;
            if (ph < 0f) ph += 1f; else if (ph >= 1f) ph -= 1f;
            float g = e;
            if (i < na) g *= (float)i / na; else if (i >= m - nr) g *= (float)(m - i) / nr;
            b[j] += Sn(ph) * g;
            p += dp; if (p >= 1f) p -= 1f;
            e *= ke;
            if (++j == n) j = 0;
        }
    }

    // Europa's bell: a struck bar's stretched partials, and a twin a hair sharp so the tail shimmers. Rendered in two halves (two steps).
    static void Glass(float[] b, int at, float f, float amp, float dec, bool first)
    {
        if (first) { Tone(b, at, 4.5f, f, amp, dec, 0.002f, 0.2f); Tone(b, at, 3f, f * 2.76f, amp * 0.3f, dec * 3f, 0.002f); }
        else
        {
            Tone(b, at, 4.5f, f * 1.003f, amp * 0.4f, dec * 1.1f, 0.002f, 0.2f);
            if (f * 5.4f < 9500f) Tone(b, at, 2f, f * 5.4f, amp * 0.14f, dec * 6f, 0.002f);
        }
    }

    // The old loop's kick: a sine that drops from f0+sweep to f0.
    static void Kick(float[] b, int at, float amp, float f0 = 50f, float sweep = 70f, float dec = 9f)
    {
        int n = b.Length, m = (int)(SR * 7f / dec), nr = SR / 100, j = at % n;
        float e = amp, ke = Mathf.Exp(-dec / SR), s = sweep, ks = Mathf.Exp(-30f / SR);
        for (int i = 0; i < m; i++)
        {
            float c = (f0 + s) * i / SR; c -= (int)c;
            b[j] += Sn(c) * (i >= m - nr ? e * (m - i) / nr : e);
            e *= ke; s *= ks;
            if (++j == n) j = 0;
        }
    }

    // A burst of differenced (bright) noise: hats and snares. lp < 1 rounds the top off; atk > 0 gives a shaker's soft edge.
    void Hit(float[] b, int at, float amp, float dec, float lp = 1f, float atk = 0f)
    {
        int n = b.Length, na = (int)(atk * SR), m = na + (int)(SR * 6.5f / dec), j = at % n;
        float e = amp, ke = Mathf.Exp(-dec / SR), prev = 0f, y = 0f;
        for (int i = 0; i < m; i++)
        {
            float nz = Nz(); y += (nz - prev - y) * lp; prev = nz;
            if (i < na) b[j] += y * e * i / na; else { b[j] += y * e; e *= ke; }
            if (++j == n) j = 0;
        }
    }

    // Raw bass oscillator: fundamental plus octave (the old loop's bass), with grit a third partial pushed through a soft clip.
    // Each note runs 6 ms past its length, so it cross-fades into the next one.
    static void BassNote(float[] b, int at, float len, float f, float grit, float pluck)
    {
        int n = b.Length, nr = (int)(0.006f * SR), m = (int)(len * SR) + nr, j = at % n;
        float p = 0f, dp = f / SR, e = 1f, ke = Mathf.Exp(-6f / SR);
        for (int i = 0; i < m; i++)
        {
            float p2 = p + p; if (p2 >= 1f) p2 -= 1f;
            float y = Sn(p) + 0.4f * Sn(p2);
            if (grit > 0f)
            {
                float p3 = p2 + p; if (p3 >= 1f) p3 -= 1f;
                y = (y + 0.3f * Sn(p3)) * (1f + grit); y /= 1f + grit * Mathf.Abs(y);
            }
            float g = 1f - pluck + pluck * e;
            if (i < nr) g *= (float)i / nr;
            if (i >= m - nr) g *= (float)(m - i) / nr;
            b[j] += y * g;
            p += dp; if (p >= 1f) p -= 1f;
            e *= ke;
            if (++j == n) j = 0;
        }
    }

    // One bar of bass into the bed: low-pass, then the old loop's duck (with a 3 ms edge instead of a step) on the eighths set in mask.
    void BassMix(int bar, float lp, float lp2, float gain, float duck, int mask)
    {
        float[] raw = gRaw, bed = gBed; int n = raw.Length, h = gBeat / 2, i0 = bar * 8 * h, na = (int)(0.003f * SR);
        if (bar == 0)   // settle the filter on the loop's own tail
        {
            bassLp = bassLp2 = bassDuck = 0f;
            for (int i = n - 512; i < n; i++) { bassLp += (raw[i] - bassLp) * lp; bassLp2 += (bassLp - bassLp2) * lp2; }
        }
        float d = bassDuck, kd = Mathf.Exp(-6f / SR), y = bassLp, z = bassLp2;
        for (int e = 0, i = i0; e < 8; e++)
        {
            bool hit = (mask >> e & 1) != 0;
            if (hit) d = duck;
            for (int k = 0; k < h; k++, i++)
            {
                y += (raw[i] - y) * lp; z += (y - z) * lp2;
                bed[i] += z * gain * (1f - (hit && k < na ? d * k / na : d));
                d *= kd;
            }
        }
        bassLp = y; bassLp2 = z; bassDuck = d;
    }

    // Station air: six seconds of low-passed noise, a duct rumble and a faint fan chord (G and D, whole cycles in the loop).
    // The noise is run twice from the same seed and only the second pass kept: its filters start where the loop ends, so there is no seam.
    float[] HumLoop()
    {
        int n = SR * 6; var d = new float[n];
        float a = 0f, a2 = 0f, r = 0f;
        for (int pass = 0; pass < 2; pass++)
        {
            rs = 0x9E3779B9u;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n, nz = Nz();
                a += (nz - a) * 0.12f; a2 += (a - a2) * 0.12f;
                r += (nz - r) * 0.012f;
                float c1 = t * 588f, c2 = t * 882f, c3 = t * 1176f, c4 = t * 2f, c5 = t * 3f;
                float fan = Sn(c1 - (int)c1) * 0.5f + Sn(c2 - (int)c2) * 0.3f + Sn(c3 - (int)c3) * 0.12f;
                d[i] = a2 * (1f + 0.18f * Sn(c4 - (int)c4)) * 0.5f + r * 0.45f + fan * 0.07f * (1f + 0.3f * Sn(c5 - (int)c5));
            }
        }
        return d;
    }
}
