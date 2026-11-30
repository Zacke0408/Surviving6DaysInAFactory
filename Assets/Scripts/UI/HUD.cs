using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace S6D
{
    /// <summary>All 2D drawing: HUD, menus, inventory, map, journal, minigames, loading screen. (IMGUI, no setup needed.)</summary>
    public class HUD : MonoBehaviour
    {
        // ---------------------------------------------------------------- state
        enum Panel { None, Inventory, Journal, Map, Pause, Settings, Controls, Note, Keypad, Confirm, Death, EndCard }
        Panel panel = Panel.None;
        Panel menuSub = Panel.None;
        string noteId;
        Door keypadDoor;
        string keypadCode = "";
        string confirmText;
        Action confirmYes;
        int invSel = -1;
        int journalSel = -1;
        int mapFloor;
        Texture2D[] mapTex = new Texture2D[2];
        Vector2 scroll;
        string menuMsg = "";
        float menuMsgT;

        class Line { public string who, text; public float dur; public Color col; }
        readonly List<Line> subs = new List<Line>();
        float subT;
        readonly List<(string text, float t)> notes = new List<(string, float)>();
        string bigTitle, bigSub;
        float bigT;
        string monsterLine;
        float monsterLineT;

        // minigames
        Monster struggle;
        float sProgress, sTime, kickT, kickWindowT, sLimit;
        Action<bool, bool> skillCb;
        bool skillActive;
        float skillAngle, skillZone, skillSize, skillDelay;
        public bool SkillActive => skillActive;

        // effects
        float fade = 1f, fadeTarget = 0f, fadeSpeed = 1f;
        Color fadeColor = Color.black;
        float jumpT;
        Texture2D jumpTex;
        Vector2 jumpOff;
        public bool Letterbox;

        // death / end
        int deathLives;
        Action<List<int>> deathCb;
        readonly List<int> keepSel = new List<int>();
        string endTitle, endBody;
        Color endColor;

        // styles
        GUIStyle sLabel, sCenter, sTitle, sBig, sButton, sSmall, sPaper, sMono, sRight;
        float S => Screen.height / 1080f;
        static Texture2D white, disk, ring;

        public bool BlockingUI => panel != Panel.None;
        bool PausesTime => panel != Panel.None && panel != Panel.EndCard;

        // ================================================================ API
        public void Notify(string text, float dur = 4f) { notes.Add((text, Time.unscaledTime + dur)); if (notes.Count > 5) notes.RemoveAt(0); }

        public void Subtitle(string who, string text, float dur = 3.5f)
        {
            Color c = who == "Bo" || who.StartsWith("Bo ") ? new Color(0.55f, 0.75f, 1f) : who == "Nick" ? new Color(0.95f, 0.9f, 0.7f) : who == "Radio" || who == "News" ? new Color(0.7f, 0.9f, 0.7f) : new Color(0.9f, 0.8f, 1f);
            subs.Add(new Line { who = who, text = text, dur = dur, col = c });
            if (subs.Count == 1) subT = dur;
        }

        public void ClearSubtitles() { subs.Clear(); }
        public bool SubtitlesBusy => subs.Count > 0;
        public void MonsterLine(string text, float dur = 2.8f) { monsterLine = text; monsterLineT = dur; }
        public void BigTitle(string title, string sub) { bigTitle = title; bigSub = sub; bigT = 4.5f; }
        public void ShakeCamera(float dur, float amt) { if (Game.I.Player != null) Game.I.Player.Shake(dur, amt); }

        public void FadeIn(float dur) { fadeTarget = 0f; fadeSpeed = 1f / Mathf.Max(0.01f, dur); }
        public void FadeOut(float dur, Color? c = null) { fadeTarget = 1f; fadeSpeed = 1f / Mathf.Max(0.01f, dur); fadeColor = c ?? Color.black; }
        public void SetFade(float a, Color c) { fade = fadeTarget = a; fadeColor = c; }

        public void OpenPause() { panel = Panel.Pause; }
        public void OpenInventory() { panel = Panel.Inventory; invSel = -1; }
        public void OpenJournal() { panel = Panel.Journal; journalSel = Game.I.Notes.Count - 1; }
        public void OpenMap()
        {
            if (!Game.I.HasFlag("map")) { Notify("You don't have a map yet. Maybe one of the missing workers has one."); return; }
            panel = Panel.Map;
            mapFloor = Game.I.Player.transform.position.y > Level.FH - 1 ? 1 : 0;
        }
        public void ShowNote(string id) { noteId = id; panel = Panel.Note; scroll = Vector2.zero; }
        public void OpenKeypad(Door d) { keypadDoor = d; keypadCode = ""; panel = Panel.Keypad; }
        public void Confirm(string q, Action yes) { confirmText = q; confirmYes = yes; panel = Panel.Confirm; }
        public void ShowDeathScreen(int lives, Action<List<int>> cb) { deathLives = lives; deathCb = cb; keepSel.Clear(); panel = Panel.Death; }
        public void ShowEndCard(string title, string body, Color c) { endTitle = title; endBody = body; endColor = c; panel = Panel.EndCard; }

        public void StartStruggle(Monster m)
        {
            struggle = m;
            sProgress = 0.15f;
            sTime = 0;
            kickT = UnityEngine.Random.Range(0.6f, 1.4f);
            kickWindowT = 0;
            sLimit = m.kind == MonsterKind.Crawler ? 3f : m.isBoss ? 3.2f : 3.6f;
        }

        public void EndStruggle() { struggle = null; }
        public void HelpStruggle(float amount) { if (struggle != null) sProgress += amount; }

        public void StartSkillCheck(Action<bool, bool> cb)
        {
            skillCb = cb;
            skillActive = true;
            skillAngle = 0f;
            skillDelay = 0.55f;
            skillSize = Diff.SkillZoneDeg;
            skillZone = UnityEngine.Random.Range(110f, 300f - skillSize);
            AudioManager.I.Play2D("skill_tick", 0.8f);
        }

        public void CancelSkillCheck() { skillActive = false; skillCb = null; }

        public void Jumpscare(MonsterKind kind)
        {
            jumpTex = AssetLib.UI("Jumpscare_" + kind);
            if (jumpTex == null) jumpTex = TexGen.JumpscareFace(kind);
            jumpT = 0.55f;
            AudioManager.I.Play2D("screech", 1f, UnityEngine.Random.Range(0.9f, 1.1f));
            Game.I.Fx.Kick(1f);
        }

        // ================================================================ update
        void Update()
        {
            var g = Game.I;
            float udt = Time.unscaledDeltaTime;
            fade = Mathf.MoveTowards(fade, fadeTarget, udt * fadeSpeed);
            bigT -= udt;
            monsterLineT -= udt;
            jumpT -= udt;
            if (jumpT > 0) jumpOff = UnityEngine.Random.insideUnitCircle * 25f * S;
            if (subs.Count > 0)
            {
                subT -= udt;
                if (subT <= 0) { subs.RemoveAt(0); if (subs.Count > 0) subT = subs[0].dur; }
            }
            notes.RemoveAll(n => n.t < Time.unscaledTime);

            if (g == null) return;
            bool playLike = g.State == GameState.Playing || g.State == GameState.Dead;
            Time.timeScale = playLike && PausesTime ? 0f : 1f;

            // panel keyboard shortcuts
            switch (panel)
            {
                case Panel.Inventory:
                    if (InputX.Down(Key.Tab) || InputX.Down(Key.I) || InputX.Down(Key.Escape)) panel = Panel.None;
                    break;
                case Panel.Journal:
                    if (InputX.Down(Key.J) || InputX.Down(Key.Escape) || InputX.Down(Key.Tab)) panel = Panel.None;
                    break;
                case Panel.Map:
                    if (InputX.Down(Key.M) || InputX.Down(Key.Escape) || InputX.Down(Key.Tab)) panel = Panel.None;
                    if (InputX.Down(Key.PageUp) || InputX.Down(Key.Digit2)) mapFloor = 1;
                    if (InputX.Down(Key.PageDown) || InputX.Down(Key.Digit1)) mapFloor = 0;
                    break;
                case Panel.Note:
                    if (InputX.Down(Key.E) || InputX.Down(Key.Escape) || InputX.Down(Key.Tab)) panel = Panel.None;
                    break;
                case Panel.Pause:
                    if (InputX.Down(Key.Escape)) panel = Panel.None;
                    break;
                case Panel.Settings:
                case Panel.Controls:
                    if (InputX.Down(Key.Escape)) { Settings.Save(); panel = Panel.Pause; }
                    break;
                case Panel.Keypad:
                    int dgt = InputX.DigitDown();
                    if (dgt >= 0) KeypadPress(dgt.ToString());
                    if (InputX.Down(Key.Enter) || InputX.Down(Key.NumpadEnter)) KeypadPress("OK");
                    if (InputX.Down(Key.Backspace)) KeypadPress("C");
                    if (InputX.Down(Key.Escape)) panel = Panel.None;
                    break;
                case Panel.Confirm:
                    if (InputX.Down(Key.Y) || InputX.Down(Key.Enter)) { panel = Panel.None; confirmYes?.Invoke(); }
                    else if (InputX.Down(Key.N) || InputX.Down(Key.Escape)) panel = Panel.None;
                    break;
            }

            if (g.State == GameState.Playing && panel == Panel.None)
            {
                StruggleUpdate(Time.deltaTime);
                SkillUpdate(Time.deltaTime);
            }
        }

        void StruggleUpdate(float dt)
        {
            if (struggle == null) return;
            sTime += dt;
            sProgress -= dt * 0.22f;
            if (InputX.Down(Key.Space) || InputX.Down(Key.E)) sProgress += Diff.MashPower;
            kickT -= dt;
            if (kickT <= 0 && kickWindowT <= 0) { kickWindowT = 0.55f; kickT = UnityEngine.Random.Range(1.0f, 1.8f); }
            bool kicked = false;
            if (kickWindowT > 0)
            {
                kickWindowT -= dt;
                if (InputX.Down(Key.V)) kicked = true;
            }
            else if (InputX.Down(Key.V)) sProgress -= 0.1f;
            sProgress = Mathf.Clamp(sProgress, 0f, 1.2f);
            if (kicked || sProgress >= 1f)
            {
                var m = struggle;
                struggle = null;
                Notify(kicked ? "You kicked it in the face!" : "You broke free!");
                m.ResolveGrab(true, kicked);
            }
            else if (sTime > sLimit)
            {
                var m = struggle;
                struggle = null;
                m.ResolveGrab(false, false);
            }
        }

        void SkillUpdate(float dt)
        {
            if (!skillActive) return;
            if (!Game.I.Player.IsHidden) { CancelSkillCheck(); return; }
            if (skillDelay > 0) { skillDelay -= dt; return; }
            skillAngle += dt * 330f;
            bool pressed = InputX.Down(Key.Space);
            if (pressed || skillAngle > skillZone + skillSize + 10f || skillAngle >= 360f)
            {
                bool ok = pressed && skillAngle >= skillZone && skillAngle <= skillZone + skillSize;
                bool great = ok && skillAngle <= skillZone + 12f;
                skillActive = false;
                AudioManager.I.Play2D(ok ? "skill_good" : "skill_fail", 0.8f);
                if (ok) Notify(great ? "GREAT! Nick calms down." : "Nick calms down a little.");
                var cb = skillCb;
                skillCb = null;
                cb?.Invoke(ok, great);
            }
        }

        void KeypadPress(string k)
        {
            AudioManager.I.Play2D("keypad_beep", 0.6f);
            if (k == "C") { keypadCode = ""; return; }
            if (k == "OK")
            {
                if (keypadCode == "1907")
                {
                    AudioManager.I.Play2D("keypad_ok", 0.8f);
                    var d = keypadDoor;
                    panel = Panel.None;
                    d.Unlock();
                    d.OpenFrom(Game.I.Player.transform.position, false);
                    Notify("ACCESS GRANTED");
                }
                else
                {
                    AudioManager.I.Play2D("keypad_wrong", 0.8f);
                    NoiseSystem.Emit(Game.I.Player.transform.position, 8f, 0.3f, true);
                    keypadCode = "";
                    Notify("WRONG CODE");
                }
                return;
            }
            if (keypadCode.Length < 4) keypadCode += k;
        }

        // ================================================================ drawing helpers
        void Styles()
        {
            if (sLabel != null && Mathf.Approximately(lastScale, S)) return;
            lastScale = S;
            if (white == null)
            {
                white = Texture2D.whiteTexture;
                disk = MakeDisk(64, false);
                ring = MakeDisk(128, true);
            }
            sLabel = new GUIStyle(GUI.skin.label) { fontSize = Fs(22), wordWrap = true, richText = true };
            sLabel.normal.textColor = new Color(0.9f, 0.9f, 0.88f);
            sSmall = new GUIStyle(sLabel) { fontSize = Fs(17) };
            sRight = new GUIStyle(sLabel) { alignment = TextAnchor.UpperRight };
            sCenter = new GUIStyle(sLabel) { alignment = TextAnchor.MiddleCenter };
            sTitle = new GUIStyle(sCenter) { fontSize = Fs(44), fontStyle = FontStyle.Bold };
            sBig = new GUIStyle(sCenter) { fontSize = Fs(72), fontStyle = FontStyle.Bold };
            sMono = new GUIStyle(sCenter) { fontSize = Fs(48), fontStyle = FontStyle.Bold };
            sMono.normal.textColor = new Color(0.3f, 1f, 0.4f);
            sPaper = new GUIStyle(sLabel) { fontSize = Fs(22), padding = new RectOffset(Fs(30), Fs(30), Fs(30), Fs(30)) };
            sPaper.normal.textColor = new Color(0.12f, 0.1f, 0.08f);
            sButton = new GUIStyle(GUI.skin.button) { fontSize = Fs(24), alignment = TextAnchor.MiddleCenter };
            sButton.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
            sButton.hover.textColor = new Color(1f, 0.3f, 0.25f);
            var bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.09f, 0.85f)); bg.Apply();
            var bgh = new Texture2D(1, 1); bgh.SetPixel(0, 0, new Color(0.2f, 0.06f, 0.05f, 0.95f)); bgh.Apply();
            sButton.normal.background = bg;
            sButton.hover.background = bgh;
            sButton.active.background = bgh;
        }
        float lastScale;

        int Fs(float f) => Mathf.Max(8, Mathf.RoundToInt(f * S));

        static Texture2D MakeDisk(int s, bool isRing)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = new Vector2(x - s / 2f + 0.5f, y - s / 2f + 0.5f).magnitude / (s / 2f);
                    float a = isRing ? Mathf.Clamp01(1f - Mathf.Abs(d - 0.9f) * 18f) : Mathf.Clamp01((1f - d) * s * 0.25f);
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            t.Apply();
            return t;
        }

        static void Box(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }
        static void Tex(Rect r, Texture t, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, t); GUI.color = o; }

        static void RotBox(Vector2 center, Vector2 size, float angle, Color c)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, center);
            Box(new Rect(center - size * 0.5f, size), c);
            GUI.matrix = m;
        }

        static void Disk(Vector2 c, float r, Color col) => Tex(new Rect(c.x - r, c.y - r, r * 2, r * 2), disk, col);

        void Shadow(Rect r, string text, GUIStyle st, Color? col = null)
        {
            var o = st.normal.textColor;
            st.normal.textColor = new Color(0, 0, 0, 0.85f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, st);
            st.normal.textColor = col ?? o;
            GUI.Label(r, text, st);
            st.normal.textColor = o;
        }

        void Bar(Rect r, float v, Color c, string label)
        {
            Box(r, new Color(0, 0, 0, 0.55f));
            Box(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(v), r.height - 4), c);
            if (label != null) Shadow(new Rect(r.x + 6, r.y - 2, r.width, r.height + 4), label, sSmall);
        }

        bool Btn(Rect r, string text, bool enabled = true)
        {
            var o = GUI.enabled;
            GUI.enabled = o && enabled;
            bool b = GUI.Button(r, text, sButton);
            GUI.enabled = o;
            if (b) AudioManager.I.Play2D("ui_click", 0.6f);
            return b;
        }

        // ================================================================ OnGUI
        void OnGUI()
        {
            var g = Game.I;
            if (g == null) return;
            Styles();
            GUI.depth = 0;
            float W = Screen.width, H = Screen.height, s = S;

            if (g.State == GameState.Loading) { DrawLoading(g); return; }

            if (g.State == GameState.Playing || g.State == GameState.Dead) DrawGameHUD(g, W, H, s);
            if (Letterbox)
            {
                Box(new Rect(0, 0, W, H * 0.1f), Color.black);
                Box(new Rect(0, H * 0.9f, W, H * 0.1f), Color.black);
            }

            // jumpscare
            if (jumpT > 0 && jumpTex != null)
            {
                float k = Mathf.Clamp01(jumpT / 0.55f);
                Tex(new Rect(-40 * s + jumpOff.x, -40 * s + jumpOff.y, W + 80 * s, H + 80 * s), jumpTex, new Color(1, 1, 1, Mathf.Min(1f, k * 2f)));
                Box(new Rect(0, 0, W, H), new Color(0.6f, 0, 0, 0.25f * k));
            }

            // subtitles
            DrawSubtitles(W, H, s);

            // big title
            if (bigT > 0)
            {
                float a = Mathf.Clamp01(bigT) * Mathf.Clamp01((4.5f - bigT) * 2f);
                Shadow(new Rect(0, H * 0.3f, W, 90 * s), bigTitle, sBig, new Color(0.9f, 0.15f, 0.1f, a));
                Shadow(new Rect(0, H * 0.3f + 85 * s, W, 40 * s), bigSub, sCenter, new Color(0.9f, 0.9f, 0.9f, a));
            }
            // monster speech
            if (monsterLineT > 0)
            {
                float a = Mathf.Clamp01(monsterLineT);
                var st = new GUIStyle(sTitle) { fontSize = Fs(52) };
                Shadow(new Rect(UnityEngine.Random.Range(-3f, 3f) * s, H * 0.18f + UnityEngine.Random.Range(-3f, 3f) * s, W, 80 * s), "\"" + monsterLine + "\"", st, new Color(1f, 0.1f, 0.05f, a));
            }

            if (g.State == GameState.Menu) DrawMenu(g, W, H, s);

            // panels
            switch (panel)
            {
                case Panel.Inventory: DrawInventory(g, W, H, s); break;
                case Panel.Journal: DrawJournal(g, W, H, s); break;
                case Panel.Map: DrawMap(g, W, H, s); break;
                case Panel.Pause: DrawPause(g, W, H, s); break;
                case Panel.Settings: DrawSettings(W, H, s, () => panel = Panel.Pause); break;
                case Panel.Controls: DrawControls(W, H, s, () => panel = Panel.Pause); break;
                case Panel.Note: DrawNote(W, H, s); break;
                case Panel.Keypad: DrawKeypad(W, H, s); break;
                case Panel.Confirm: DrawConfirm(W, H, s); break;
            }

            // notifications
            float ny = H * 0.62f;
            foreach (var n in notes)
            {
                Shadow(new Rect(W * 0.55f, ny, W * 0.43f, 32 * s), n.text, sRight, new Color(1f, 0.92f, 0.7f));
                ny += 32 * s;
            }

            // fade
            if (fade > 0.001f) Box(new Rect(0, 0, W, H), new Color(fadeColor.r, fadeColor.g, fadeColor.b, fade));
            // panels that live on top of the fade
            if (panel == Panel.Death) DrawDeath(g, W, H, s);
            else if (panel == Panel.EndCard) DrawEndCard(W, H, s);
        }

        void DrawSubtitles(float W, float H, float s)
        {
            if (subs.Count == 0) return;
            var l = subs[0];
            var st = new GUIStyle(sCenter) { fontSize = Fs(26) };
            string txt = "<b>" + l.who + ":</b> " + l.text;
            float y = H * (Letterbox ? 0.8f : 0.78f);
            Box(new Rect(W * 0.15f, y - 6 * s, W * 0.7f, 80 * s), new Color(0, 0, 0, 0.45f));
            Shadow(new Rect(W * 0.17f, y, W * 0.66f, 68 * s), txt, st, l.col);
            if (Game.I.State == GameState.Cutscene) Shadow(new Rect(0, H - 40 * s, W - 20 * s, 30 * s), "[SPACE] skip", sRight, new Color(1, 1, 1, 0.5f));
        }

        // ---------------------------------------------------------------- game HUD
        void DrawGameHUD(Game g, float W, float H, float s)
        {
            var p = g.Player;
            if (p == null) return;
            var st = p.Stats;

            // hiding overlay
            if (p.IsHidden) DrawHideOverlay(p.Hide.kind, W, H, s);

            // hurt / low health
            if (st.HurtFlash > 0) Box(new Rect(0, 0, W, H), new Color(0.7f, 0, 0, st.HurtFlash * 0.35f));

            if (panel != Panel.None && panel != Panel.Death) return;
            if (g.State != GameState.Playing) return;

            // crosshair + prompt
            if (!p.IsHidden && !p.IsGrabbed)
            {
                Disk(new Vector2(W / 2, H / 2), 3 * s, new Color(1, 1, 1, 0.6f));
                if (p.Focus != null)
                {
                    string pr = p.Focus.Prompt;
                    if (pr != "") Shadow(new Rect(0, H / 2 + 30 * s, W, 34 * s), (p.Focus.CanInteract ? "[E] " : "") + pr, sCenter);
                }
            }
            if (p.IsHidden && !skillActive) Shadow(new Rect(0, H * 0.88f, W, 30 * s), "Hiding... stay quiet.  [E] leave", sCenter, new Color(1, 1, 1, 0.6f));

            // objective + area
            Shadow(new Rect(24 * s, 20 * s, W * 0.5f, 30 * s), "<b>Goal:</b> " + g.Objective(), sSmall, new Color(1f, 0.85f, 0.5f));
            Shadow(new Rect(24 * s, 46 * s, W * 0.5f, 30 * s), g.Level.AreaName(p.transform.position), sSmall, new Color(0.7f, 0.7f, 0.7f));

            // top right: day/night, Bo, robot, survivors
            float rx = W - 380 * s;
            Shadow(new Rect(rx, 20 * s, 356 * s, 30 * s), (g.Env.IsDay ? "DAY " : "NIGHT ") + g.Env.Day + "   " + g.Env.ClockText, sRight, g.Env.IsDay ? new Color(1f, 0.95f, 0.7f) : new Color(0.6f, 0.7f, 1f));
            var bo = g.BoRef;
            string boTxt = bo == null || !bo.Alive ? "<color=#ff4444>Bo: DEAD</color>" : "Bo: " + (bo.Called ? "coming!" : bo.Following ? "with you" : "exploring") + "  (" + Mathf.RoundToInt(bo.health) + "%)";
            Shadow(new Rect(rx, 48 * s, 356 * s, 30 * s), boTxt, sRight);
            Shadow(new Rect(rx, 76 * s, 356 * s, 30 * s), "Rescued: " + g.RescuedCount + "/3", sRight);
            if (g.Robot != null && g.Robot.Alive) Shadow(new Rect(rx, 104 * s, 356 * s, 30 * s), "Robot battery: " + Mathf.RoundToInt(g.Robot.Battery) + "%", sRight, g.Robot.Battery < 20 ? Color.red : Color.white);

            // bottom left: lives, health, stamina, hunger, battery
            float bx = 24 * s, by = H - 190 * s;
            for (int i = 0; i < 6; i++)
            {
                var c = i < st.Lives ? new Color(0.85f, 0.08f, 0.08f) : new Color(0.2f, 0.2f, 0.2f, 0.6f);
                RotBox(new Vector2(bx + 14 * s + i * 30 * s, by + 10 * s), new Vector2(16 * s, 16 * s), 45f, c);
            }
            Bar(new Rect(bx, by + 30 * s, 300 * s, 24 * s), st.Health / st.MaxHealth, Color.Lerp(new Color(0.7f, 0.05f, 0.05f), new Color(0.3f, 0.7f, 0.3f), st.Health / st.MaxHealth), "Health");
            Bar(new Rect(bx, by + 60 * s, 300 * s, 16 * s), st.Stamina / 100f, new Color(0.8f, 0.8f, 0.8f, 0.8f), null);
            Bar(new Rect(bx, by + 82 * s, 300 * s, 22 * s), st.Hunger / 100f, st.Hunger < 25 ? new Color(0.9f, 0.4f, 0.1f) : new Color(0.7f, 0.55f, 0.25f), st.Exhausted ? "EXHAUSTED - EAT!" : "Hunger");
            if (p.Inv.Has(ItemType.Flashlight)) Bar(new Rect(bx, by + 110 * s, 300 * s, 22 * s), p.Flash.Battery / 100f, p.Flash.Battery < 15 ? Color.red : new Color(0.9f, 0.9f, 0.5f), "Flashlight " + (p.Flash.On ? "ON" : "off") + " [F]");
            if (st.Stress > 30) Shadow(new Rect(bx, by + 136 * s, 300 * s, 26 * s), st.Stress > 70 ? "<color=#ff5544>PANIC</color>" : "<color=#ffaa44>Stressed</color>", sSmall);

            // bottom right: weapon
            var w = p.Weapons.Current;
            string wName = w == WeaponType.Fists ? "Fists" : Items.Name(Items.FromWeapon(w));
            string ammo = Weapons.IsGun(w) ? p.Weapons.ClipOf(w) + " / " + p.Inv.Count(Weapons.AmmoOf(w)) : "";
            var big = new GUIStyle(sRight) { fontSize = Fs(30), fontStyle = FontStyle.Bold };
            Shadow(new Rect(W - 424 * s, H - 110 * s, 400 * s, 40 * s), ammo, big);
            Shadow(new Rect(W - 424 * s, H - 70 * s, 400 * s, 34 * s), wName + "   [1-5]", sRight);

            // boss bar
            if (g.Boss != null && g.Boss.state != MState.Dead)
            {
                Shadow(new Rect(0, 70 * s, W, 30 * s), "UNIT ZERO", sCenter, new Color(1f, 0.2f, 0.15f));
                Bar(new Rect(W * 0.25f, 100 * s, W * 0.5f, 20 * s), g.Boss.health / g.Boss.maxHealth, new Color(0.7f, 0.05f, 0.05f), null);
            }

            // struggle QTE
            if (struggle != null)
            {
                Box(new Rect(0, 0, W, H), new Color(0.3f, 0f, 0f, 0.25f));
                Shadow(new Rect(0, H * 0.3f, W, 60 * s), "IT GRABBED YOU!", sTitle, new Color(1f, 0.2f, 0.15f));
                Shadow(new Rect(0, H * 0.3f + 60 * s, W, 40 * s), "Smash [SPACE] to wriggle free!", sCenter);
                Bar(new Rect(W * 0.3f, H * 0.42f, W * 0.4f, 30 * s), sProgress, new Color(0.9f, 0.85f, 0.2f), null);
                Bar(new Rect(W * 0.3f, H * 0.42f + 36 * s, W * 0.4f, 8 * s), 1f - sTime / sLimit, new Color(0.8f, 0.1f, 0.1f), null);
                if (kickWindowT > 0)
                {
                    var ks = new GUIStyle(sBig) { fontSize = Fs(64) };
                    Shadow(new Rect(UnityEngine.Random.Range(-4f, 4f), H * 0.5f, W, 80 * s), "KICK IT! [V]", ks, new Color(1f, 0.9f, 0.2f));
                }
            }

            // skill check (Dead by Daylight style)
            if (skillActive)
            {
                Vector2 c = new Vector2(W / 2, H * 0.55f);
                float r = 110 * s;
                Tex(new Rect(c.x - r, c.y - r, r * 2, r * 2), ring, new Color(1, 1, 1, 0.9f));
                for (float a = skillZone; a < skillZone + skillSize; a += 2f)
                {
                    bool great = a < skillZone + 12f;
                    var m = GUI.matrix;
                    GUIUtility.RotateAroundPivot(a, c);
                    Box(new Rect(c.x - 4 * s, c.y - r - 2 * s, 8 * s, 16 * s), great ? new Color(1f, 1f, 1f) : new Color(0.9f, 0.9f, 0.9f, 0.6f));
                    GUI.matrix = m;
                }
                var mm = GUI.matrix;
                GUIUtility.RotateAroundPivot(skillAngle, c);
                Box(new Rect(c.x - 2.5f * s, c.y - r - 6 * s, 5 * s, r + 6 * s), new Color(1f, 0.15f, 0.1f));
                GUI.matrix = mm;
                Shadow(new Rect(0, c.y + r + 10 * s, W, 34 * s), "Stay calm! Press [SPACE] in the white zone", sCenter);
            }
        }

        void DrawHideOverlay(HideKind k, float W, float H, float s)
        {
            switch (k)
            {
                case HideKind.Locker:
                    Box(new Rect(0, 0, W, H * 0.34f), Color.black);
                    Box(new Rect(0, H * 0.66f, W, H * 0.34f), Color.black);
                    for (int i = 0; i < 6; i++) Box(new Rect(0, H * 0.34f + i * H * 0.056f, W, H * 0.032f), Color.black);
                    Box(new Rect(0, 0, W * 0.2f, H), Color.black);
                    Box(new Rect(W * 0.8f, 0, W * 0.2f, H), Color.black);
                    break;
                case HideKind.Barrel:
                case HideKind.Dumpster:
                    Box(new Rect(0, 0, W, H * 0.4f), Color.black);
                    Box(new Rect(0, H * 0.58f, W, H * 0.42f), new Color(0.02f, 0.02f, 0.02f));
                    break;
                case HideKind.Bed:
                    Box(new Rect(0, 0, W, H * 0.45f), new Color(0.02f, 0.02f, 0.02f));
                    Box(new Rect(0, H * 0.45f, W, H * 0.03f), new Color(0.05f, 0.05f, 0.05f));
                    break;
            }
        }

        // ---------------------------------------------------------------- panels
        Rect Center(float w, float h) => new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);

        void Dim() { Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.75f)); }

        void DrawInventory(Game g, float W, float H, float s)
        {
            Dim();
            var inv = g.Player.Inv;
            Shadow(new Rect(0, 40 * s, W, 60 * s), "INVENTORY", sTitle);
            Shadow(new Rect(0, 95 * s, W, 30 * s), inv.Slots.Count + " / " + inv.Capacity + " slots     Keys: " + inv.KeyCount + " / 3" + (inv.Capacity < 20 ? "     (find a backpack for +10)" : ""), sCenter, new Color(0.7f, 0.7f, 0.7f));
            int cols = 5;
            float cell = 130 * s, gap = 10 * s;
            float gx = W / 2 - (cols * (cell + gap)) - 20 * s, gy = 150 * s;
            for (int i = 0; i < inv.Capacity; i++)
            {
                int cx = i % cols, cy = i / cols;
                var r = new Rect(gx + cx * (cell + gap), gy + cy * (cell + gap), cell, cell);
                Box(r, i == invSel ? new Color(0.35f, 0.08f, 0.06f, 0.95f) : new Color(0.12f, 0.12f, 0.13f, 0.9f));
                if (i < inv.Slots.Count)
                {
                    var it = inv.Slots[i];
                    Box(new Rect(r.x + 8 * s, r.y + 8 * s, cell - 16 * s, 8 * s), Items.UIColor(it.type));
                    Shadow(new Rect(r.x + 6 * s, r.y + 22 * s, cell - 12 * s, cell - 30 * s), Items.Name(it.type, it.keyId), new GUIStyle(sSmall) { alignment = TextAnchor.UpperCenter });
                    if (it.count > 1) Shadow(new Rect(r.x, r.yMax - 32 * s, cell - 8 * s, 30 * s), "x" + it.count, sRight);
                    if (Items.IsWeapon(it.type) && g.Player.Weapons.Current == Items.ToWeapon(it.type)) Shadow(new Rect(r.x + 8 * s, r.yMax - 32 * s, cell, 30 * s), "<color=#ffcc44>equipped</color>", sSmall);
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { invSel = i; AudioManager.I.Play2D("ui_click", 0.5f); }
                }
            }
            // details
            var dr = new Rect(W / 2 + 20 * s, 150 * s, W / 2 - 80 * s, 500 * s);
            if (invSel >= 0 && invSel < inv.Slots.Count)
            {
                var it = inv.Slots[invSel];
                Shadow(new Rect(dr.x, dr.y, dr.width, 50 * s), "<b>" + Items.Name(it.type, it.keyId) + "</b>", new GUIStyle(sLabel) { fontSize = Fs(32) });
                Shadow(new Rect(dr.x, dr.y + 55 * s, dr.width, 120 * s), Items.Description(it.type), sLabel);
                float by = dr.y + 190 * s;
                string use = UseLabel(it.type);
                if (use != null && Btn(new Rect(dr.x, by, 260 * s, 54 * s), use)) UseItem(g, invSel);
                if (Btn(new Rect(dr.x + 280 * s, by, 200 * s, 54 * s), "Drop")) DropItem(g, invSel);
            }
            else Shadow(dr, "Click an item to use or drop it.\n\nEverything you carry takes space - think about what you really need.", sLabel, new Color(0.7f, 0.7f, 0.7f));
            if (Btn(new Rect(W / 2 - 120 * s, H - 100 * s, 240 * s, 54 * s), "Close [Tab]")) panel = Panel.None;
        }

        string UseLabel(ItemType t)
        {
            switch (t)
            {
                case ItemType.Food: return "Eat";
                case ItemType.Healthkit: return "Use";
                case ItemType.Battery: return "Put in flashlight";
                case ItemType.Knife:
                case ItemType.Pistol:
                case ItemType.Rifle:
                case ItemType.AK47: return "Equip";
            }
            return null;
        }

        void UseItem(Game g, int i)
        {
            var p = g.Player;
            var it = p.Inv.Slots[i];
            switch (it.type)
            {
                case ItemType.Food:
                    p.Inv.Remove(ItemType.Food, 1);
                    p.Stats.Hunger = Mathf.Min(100, p.Stats.Hunger + 45);
                    p.Stats.Heal(15);
                    Notify("Nick ate. Mmm... cold beans.");
                    AudioManager.I.Play2D("pickup", 0.5f, 0.7f);
                    break;
                case ItemType.Healthkit:
                    if (p.Stats.Health >= p.Stats.MaxHealth) { Notify("You're not hurt."); return; }
                    p.Inv.Remove(ItemType.Healthkit, 1);
                    p.Stats.Heal(60);
                    Notify("Healed!");
                    AudioManager.I.Play2D("pickup", 0.5f, 1.2f);
                    break;
                case ItemType.Battery:
                    if (!p.Inv.Has(ItemType.Flashlight)) { Notify("You have no flashlight."); return; }
                    p.Inv.Remove(ItemType.Battery, 1);
                    p.Flash.Recharge();
                    Notify("Flashlight battery full.");
                    break;
                default:
                    if (Items.IsWeapon(it.type)) { g.Player.Weapons.Equip(Items.ToWeapon(it.type)); panel = Panel.None; }
                    break;
            }
            if (invSel >= p.Inv.Slots.Count) invSel = -1;
        }

        void DropItem(Game g, int i)
        {
            var p = g.Player;
            var it = p.Inv.Slots[i];
            p.Inv.RemoveAt(i);
            Pickup.Spawn(it.type, it.count, it.keyId, p.transform.position + p.transform.forward * 0.8f + Vector3.up * 0.05f, null, true);
            Notify("Dropped " + Items.Name(it.type, it.keyId));
            invSel = -1;
        }

        void DrawJournal(Game g, float W, float H, float s)
        {
            Dim();
            Shadow(new Rect(0, 40 * s, W, 60 * s), "JOURNAL", sTitle);
            float lx = 80 * s, ly = 130 * s;
            if (g.Notes.Count == 0) Shadow(new Rect(lx, ly, 500 * s, 40 * s), "No notes yet.", sLabel);
            for (int i = 0; i < g.Notes.Count; i++)
            {
                if (Btn(new Rect(lx, ly + i * 52 * s, 420 * s, 46 * s), NoteDB.Get(g.Notes[i]).title)) journalSel = i;
            }
            if (journalSel >= 0 && journalSel < g.Notes.Count) DrawPaper(new Rect(560 * s, 130 * s, W - 640 * s, H - 260 * s), g.Notes[journalSel]);
            if (Btn(new Rect(W / 2 - 120 * s, H - 100 * s, 240 * s, 54 * s), "Close [J]")) panel = Panel.None;
        }

        void DrawPaper(Rect r, string id)
        {
            var n = NoteDB.Get(id);
            Box(r, new Color(0.82f, 0.78f, 0.66f));
            Box(new Rect(r.x, r.y, r.width, 6), new Color(0.5f, 0.35f, 0.2f, 0.5f));
            GUI.Label(r, "<b><size=" + Fs(30) + ">" + n.title + "</size></b>\n\n" + n.text, sPaper);
        }

        void DrawNote(float W, float H, float s)
        {
            Dim();
            DrawPaper(Center(900 * s, 760 * s), noteId);
            Shadow(new Rect(0, H - 70 * s, W, 30 * s), "[E] close  -  saved in your journal [J]", sCenter, new Color(1, 1, 1, 0.6f));
        }

        void DrawMap(Game g, float W, float H, float s)
        {
            Dim();
            var lvl = g.Level;
            if (mapTex[mapFloor] == null) mapTex[mapFloor] = BuildMap(lvl, mapFloor);
            Shadow(new Rect(0, 30 * s, W, 60 * s), mapFloor == 0 ? "MAP - GROUND FLOOR" : "MAP - UPPER FLOOR", sTitle);
            float cell = Mathf.Min((W - 200 * s) / lvl.W, (H - 240 * s) / lvl.H);
            float mw = cell * lvl.W, mh = cell * lvl.H;
            var mr = new Rect((W - mw) / 2, 110 * s, mw, mh);
            GUI.DrawTexture(mr, mapTex[mapFloor]);
            Vector2 ToMap(Vector3 wp) => new Vector2(mr.x + (wp.x / Level.C + 0.5f) * cell, mr.y + ((lvl.H - 1) - wp.z / Level.C + 0.5f) * cell);
            // dynamic markers: locked doors, save points
            foreach (var d in lvl.Doors)
            {
                bool onFloor = (d.transform.position.y > Level.FH - 1) == (mapFloor == 1);
                if (!onFloor) continue;
                if (d.Locked) Disk(ToMap(d.transform.position), cell * 0.45f, new Color(1f, 0.2f, 0.15f));
            }
            foreach (var sp in lvl.SavePoints)
            {
                bool onFloor = (sp.transform.position.y > Level.FH - 1) == (mapFloor == 1);
                if (onFloor) Disk(ToMap(sp.transform.position), cell * 0.55f, new Color(0.2f, 1f, 0.3f));
            }
            foreach (var reg in lvl.Regions)
            {
                if (reg.floor != mapFloor || reg.vent || reg.cells.Count < 4) continue;
                var c = ToMap(reg.center);
                Shadow(new Rect(c.x - 120 * s, c.y - 14 * s, 240 * s, 28 * s), reg.name, new GUIStyle(sCenter) { fontSize = Fs(16) });
            }
            var p = g.Player;
            bool playerHere = (p.transform.position.y > Level.FH - 1) == (mapFloor == 1);
            if (playerHere)
            {
                var pc = ToMap(p.transform.position);
                RotBox(pc, new Vector2(cell * 0.9f, cell * 0.9f), 45f, new Color(1f, 0.85f, 0.1f));
                RotBox(pc + (Vector2)(Quaternion.Euler(0, 0, p.Yaw) * Vector2.up * -cell), new Vector2(cell * 0.3f, cell), p.Yaw, new Color(1f, 0.85f, 0.1f));
            }
            Shadow(new Rect(0, H - 120 * s, W, 30 * s), "<color=#33ff55>Green</color> = save room    <color=#ff4433>Red</color> = locked door    <color=#ffdd22>Yellow</color> = you", sCenter);
            if (Btn(new Rect(W / 2 - 330 * s, H - 80 * s, 200 * s, 50 * s), "Ground [1]")) mapFloor = 0;
            if (Btn(new Rect(W / 2 - 110 * s, H - 80 * s, 200 * s, 50 * s), "Upper [2]")) mapFloor = 1;
            if (Btn(new Rect(W / 2 + 110 * s, H - 80 * s, 220 * s, 50 * s), "Close [M]")) panel = Panel.None;
        }

        static Texture2D BuildMap(Level lvl, int f)
        {
            var t = new Texture2D(lvl.W, lvl.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int r = 0; r < lvl.H; r++)
                for (int x = 0; x < lvl.W; x++)
                {
                    char c = lvl.At(f, x, r);
                    Color col = new Color(0, 0, 0, 0);
                    int id = lvl.Region[f][x, r];
                    if (Level.IsWall(c)) col = new Color(0.15f, 0.15f, 0.16f, 1);
                    else if (Level.IsFence(c)) col = new Color(0.35f, 0.35f, 0.35f, 1);
                    else if (Level.IsVent(c)) col = new Color(0.25f, 0.25f, 0.4f, 1);
                    else if (Level.IsDoor(c)) col = new Color(0.75f, 0.65f, 0.35f, 1);
                    else if (c == 'o') col = new Color(0.05f, 0.05f, 0.05f, 0.9f);
                    else if (id >= 0)
                    {
                        var reg = lvl.Regions[id];
                        float h = (reg.id * 0.137f) % 1f;
                        col = reg.outdoor ? new Color(0.22f, 0.27f, 0.22f, 1) : Color.Lerp(new Color(0.42f, 0.42f, 0.4f, 1), Color.HSVToRGB(h, 0.4f, 0.55f), 0.35f);
                        if (reg.dark) col *= 0.6f;
                        col.a = 1;
                    }
                    t.SetPixel(x, lvl.H - 1 - r, col);
                }
            t.Apply();
            return t;
        }

        void DrawPause(Game g, float W, float H, float s)
        {
            Dim();
            Shadow(new Rect(0, H * 0.2f, W, 70 * s), "PAUSED", sBig);
            float bw = 360 * s, bh = 58 * s, x = W / 2 - bw / 2, y = H * 0.38f;
            if (Btn(new Rect(x, y, bw, bh), "Resume")) panel = Panel.None;
            if (Btn(new Rect(x, y + 70 * s, bw, bh), "Settings")) panel = Panel.Settings;
            if (Btn(new Rect(x, y + 140 * s, bw, bh), "Controls")) panel = Panel.Controls;
            if (Btn(new Rect(x, y + 210 * s, bw, bh), "Quit to menu")) Confirm("Quit to the main menu? Progress since your last save is lost.", () => g.QuitToMenu());
            Shadow(new Rect(0, H - 80 * s, W, 30 * s), "Scariness: " + Diff.Name(Diff.Level) + "     Time played: " + Mathf.FloorToInt(g.PlayTime / 60f) + " min", sCenter, new Color(0.7f, 0.7f, 0.7f));
        }

        void DrawSettings(float W, float H, float s, Action back)
        {
            Dim();
            Shadow(new Rect(0, H * 0.15f, W, 60 * s), "SETTINGS", sTitle);
            float x = W / 2 - 300 * s, y = H * 0.28f, w = 600 * s;
            Settings.Master = Slider(x, ref y, w, "Volume", Settings.Master, 0f, 1f);
            Settings.Music = Slider(x, ref y, w, "Music", Settings.Music, 0f, 1f);
            Settings.Sensitivity = Slider(x, ref y, w, "Mouse sensitivity", Settings.Sensitivity, 0.2f, 3f);
            Settings.Fov = Slider(x, ref y, w, "Field of view", Settings.Fov, 55f, 95f);
            if (Btn(new Rect(x, y, w, 50 * s), "Invert mouse Y: " + (Settings.InvertY ? "ON" : "OFF"))) Settings.InvertY = !Settings.InvertY;
            y += 70 * s;
            Shadow(new Rect(x, y, w, 60 * s), "Tip: play with HEADPHONES - you can hear which direction the monsters are coming from.", sSmall, new Color(1f, 0.85f, 0.5f));
            if (Btn(new Rect(W / 2 - 120 * s, H - 110 * s, 240 * s, 54 * s), "Back")) { Settings.Save(); back(); }
        }

        float Slider(float x, ref float y, float w, string label, float v, float min, float max)
        {
            Shadow(new Rect(x, y, w, 30 * S), label + ": " + (max > 10 ? Mathf.RoundToInt(v).ToString() : Mathf.RoundToInt(v / max * 100f) + "%"), sLabel);
            v = GUI.HorizontalSlider(new Rect(x, y + 36 * S, w, 24 * S), v, min, max);
            y += 80 * S;
            return v;
        }

        void DrawControls(float W, float H, float s, Action back)
        {
            Dim();
            Shadow(new Rect(0, H * 0.08f, W, 60 * s), "CONTROLS", sTitle);
            string txt =
                "WASD - move        SHIFT - run        CTRL / C - sneak (crouch)        SPACE - jump\n" +
                "MOUSE - look        E - interact / hide / pick up        F - flashlight\n" +
                "LEFT CLICK - attack / shoot        RIGHT CLICK - aim        R - reload        V - kick\n" +
                "1 fists   2 knife   3 pistol   4 rifle   5 AK-47   (mouse wheel switches)\n" +
                "X - STOMP (scares the little monster away)\n" +
                "TAB - inventory        J - journal        M - map        ESC - pause\n" +
                "T - call Bo on the walkie-talkie        G - Bo: stick together / explore\n\n" +
                "When hiding and the monster is near: press SPACE when the needle is in the white zone.\n" +
                "When grabbed: smash SPACE, or press V when it says KICK!\n" +
                "Save rooms (green light) are safe - monsters won't attack you there.";
            Shadow(new Rect(W * 0.1f, H * 0.2f, W * 0.8f, H * 0.6f), txt, new GUIStyle(sLabel) { fontSize = Fs(24), alignment = TextAnchor.UpperCenter });
            if (Btn(new Rect(W / 2 - 120 * s, H - 110 * s, 240 * s, 54 * s), "Back")) back();
        }

        void DrawKeypad(float W, float H, float s)
        {
            Dim();
            var r = Center(420 * s, 600 * s);
            Box(r, new Color(0.12f, 0.12f, 0.12f, 0.98f));
            Box(new Rect(r.x + 30 * s, r.y + 30 * s, r.width - 60 * s, 90 * s), new Color(0.02f, 0.08f, 0.03f));
            GUI.Label(new Rect(r.x + 30 * s, r.y + 30 * s, r.width - 60 * s, 90 * s), keypadCode.PadRight(4, '_'), sMono);
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "OK" };
            for (int i = 0; i < 12; i++)
            {
                float bx = r.x + 30 * s + (i % 3) * 125 * s, by = r.y + 140 * s + (i / 3) * 105 * s;
                if (GUI.Button(new Rect(bx, by, 110 * s, 90 * s), keys[i], sButton)) KeypadPress(keys[i]);
            }
            Shadow(new Rect(0, r.yMax + 10 * s, W, 30 * s), "Type the 4-digit code (keyboard works too). ESC to close.", sCenter);
        }

        void DrawConfirm(float W, float H, float s)
        {
            Dim();
            var r = Center(700 * s, 260 * s);
            Box(r, new Color(0.1f, 0.1f, 0.1f, 0.97f));
            Shadow(new Rect(r.x + 30 * s, r.y + 30 * s, r.width - 60 * s, 110 * s), confirmText, new GUIStyle(sCenter) { fontSize = Fs(26) });
            if (Btn(new Rect(r.x + 60 * s, r.yMax - 90 * s, 260 * s, 60 * s), "Yes [Y]")) { panel = Panel.None; confirmYes?.Invoke(); }
            if (Btn(new Rect(r.xMax - 320 * s, r.yMax - 90 * s, 260 * s, 60 * s), "No [N]")) panel = Panel.None;
        }

        void DrawDeath(Game g, float W, float H, float s)
        {
            Box(new Rect(0, 0, W, H), new Color(0.08f, 0, 0, 0.9f));
            Shadow(new Rect(0, 60 * s, W, 90 * s), "YOU DIED", sBig, new Color(0.85f, 0.05f, 0.05f));
            Shadow(new Rect(0, 150 * s, W, 40 * s), "Lives left: " + deathLives + " / 6", sCenter);
            var inv = g.Player.Inv;
            Shadow(new Rect(0, 200 * s, W, 40 * s), inv.Slots.Count > 0 ? "The monsters will take your things. Choose <b>2 items</b> to keep:" : "You had nothing for them to take.", sCenter);
            float x = W / 2 - 420 * s, y = 260 * s;
            for (int i = 0; i < inv.Slots.Count; i++)
            {
                var it = inv.Slots[i];
                bool sel = keepSel.Contains(i);
                var r = new Rect(x + (i % 4) * 215 * s, y + (i / 4) * 70 * s, 200 * s, 60 * s);
                string label = (sel ? "[KEEP] " : "") + Items.Name(it.type, it.keyId) + (it.count > 1 ? " x" + it.count : "");
                if (GUI.Button(r, label, sButton))
                {
                    if (sel) keepSel.Remove(i);
                    else if (keepSel.Count < 2) keepSel.Add(i);
                    AudioManager.I.Play2D("ui_click", 0.6f);
                }
                if (sel) Box(new Rect(r.x, r.yMax - 5 * s, r.width, 5 * s), new Color(0.2f, 1f, 0.3f));
            }
            if (Btn(new Rect(W / 2 - 180 * s, H - 130 * s, 360 * s, 64 * s), "Wake up in the save room"))
            {
                panel = Panel.None;
                var cb = deathCb;
                deathCb = null;
                cb?.Invoke(new List<int>(keepSel));
            }
        }

        void DrawEndCard(float W, float H, float s)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.92f));
            Shadow(new Rect(0, H * 0.1f, W, 100 * s), endTitle, sBig, endColor);
            Shadow(new Rect(W * 0.15f, H * 0.25f, W * 0.7f, H * 0.55f), endBody, new GUIStyle(sCenter) { fontSize = Fs(26), alignment = TextAnchor.UpperCenter });
            if (Btn(new Rect(W / 2 - 180 * s, H - 120 * s, 360 * s, 64 * s), "Back to the main menu"))
            {
                panel = Panel.None;
                Game.I.QuitToMenu();
            }
        }

        // ---------------------------------------------------------------- main menu
        void DrawMenu(Game g, float W, float H, float s)
        {
            if (menuSub == Panel.Settings) { DrawSettings(W, H, s, () => menuSub = Panel.None); return; }
            if (menuSub == Panel.Controls) { DrawControls(W, H, s, () => menuSub = Panel.None); return; }
            var bg = AssetLib.UI("MainMenuBackground");
            if (bg != null) GUI.DrawTexture(new Rect(0, 0, W, H), bg, ScaleMode.ScaleAndCrop);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = panel == Panel.None;
            DrawMenuButtons(W, H, s);
            GUI.enabled = wasEnabled;
        }

        void DrawMenuButtons(float W, float H, float s)
        {
            Box(new Rect(0, 0, W * 0.42f, H), new Color(0, 0, 0, 0.55f));
            var t1 = new GUIStyle(sTitle) { alignment = TextAnchor.UpperLeft, fontSize = Fs(36) };
            var t2 = new GUIStyle(sBig) { alignment = TextAnchor.UpperLeft, fontSize = Fs(78) };
            float jit = Mathf.PerlinNoise(Time.time * 5f, 0) > 0.85f ? UnityEngine.Random.Range(-4f, 4f) : 0f;
            Shadow(new Rect(70 * s + jit, 90 * s, W, 50 * s), "SURVIVE", t1, new Color(0.8f, 0.8f, 0.8f));
            Shadow(new Rect(66 * s - jit, 130 * s, W, 100 * s), "6 DAYS", t2, new Color(0.8f, 0.07f, 0.05f));
            Shadow(new Rect(70 * s, 220 * s, W, 50 * s), "IN ABANDONED FACTORY", t1, new Color(0.8f, 0.8f, 0.8f));

            float x = 70 * s, y = 340 * s, bw = 420 * s, bh = 60 * s, gap = 74 * s;
            if (Btn(new Rect(x, y, bw, bh), "PLAY (new game)"))
            {
                if (SaveSystem.HasSave) Confirm("Start a new game? Your old save will be replaced when you save.", () => StartNew());
                else StartNew();
            }
            y += gap;
            if (Btn(new Rect(x, y, bw, bh), "Continue", SaveSystem.HasSave)) { FadeOut(0.5f); Game.Restart(StartMode.Continue); }
            y += gap;
            if (Btn(new Rect(x, y, bw, bh), "Invite friends (coming soon)")) { menuMsg = "Multiplayer is coming later! For now the game is offline only."; menuMsgT = 4f; }
            y += gap;
            if (Btn(new Rect(x, y, bw, bh), "Scariness: " + Diff.Name(Diff.Level)))
            {
                Diff.Level = (Difficulty)(((int)Diff.Level + 1) % 3);
                Settings.Save();
                AudioManager.I.Play2D("screech", 0.15f + (int)Diff.Level * 0.15f, 0.7f + (int)Diff.Level * 0.15f);
            }
            y += gap;
            if (Btn(new Rect(x, y, bw, bh), "Settings")) menuSub = Panel.Settings;
            y += gap;
            if (Btn(new Rect(x, y, bw, bh), "Controls")) menuSub = Panel.Controls;
            y += gap;
            if (Btn(new Rect(x, y, bw, bh), "Quit"))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            menuMsgT -= Time.unscaledDeltaTime;
            if (menuMsgT > 0) Shadow(new Rect(x, y + gap, bw + 200 * s, 60 * s), menuMsg, sSmall, new Color(1f, 0.85f, 0.5f));
            Shadow(new Rect(0, H - 40 * s, W - 20 * s, 30 * s), "Idea & design: Isak and Filip", sRight, new Color(1, 1, 1, 0.4f));
            if (panel == Panel.Confirm) return;
        }

        void StartNew()
        {
            FadeOut(0.5f);
            Game.Restart(StartMode.NewGame);
        }

        // ---------------------------------------------------------------- loading screen
        void DrawLoading(Game g)
        {
            float W = Screen.width, H = Screen.height, s = S, t = Time.realtimeSinceStartup;
            var custom = AssetLib.UI("LoadingScreen");
            if (custom != null) GUI.DrawTexture(new Rect(0, 0, W, H), custom, ScaleMode.ScaleAndCrop);
            else
            {
                for (int i = 0; i < 24; i++)
                {
                    float k = i / 24f;
                    Box(new Rect(0, H * k, W, H / 24f + 1), Color.Lerp(new Color(0.06f, 0.07f, 0.1f), new Color(0.01f, 0.01f, 0.015f), k));
                }
                Disk(new Vector2(W * 0.78f, H * 0.2f), 60 * s, new Color(0.75f, 0.75f, 0.7f, 0.5f));
                // factory silhouette
                var sil = new Color(0.005f, 0.005f, 0.008f);
                Box(new Rect(0, H * 0.72f, W, H * 0.28f), sil);
                Box(new Rect(W * 0.05f, H * 0.5f, W * 0.5f, H * 0.25f), sil);
                Box(new Rect(W * 0.12f, H * 0.3f, W * 0.035f, H * 0.25f), sil);
                Box(new Rect(W * 0.3f, H * 0.36f, W * 0.03f, H * 0.2f), sil);
                Box(new Rect(W * 0.55f, H * 0.6f, W * 0.3f, H * 0.15f), sil);
                // crows
                for (int i = 0; i < 6; i++)
                {
                    float cx = W - ((t * (60f + i * 17f) * s + i * 260f * s) % (W + 200 * s)) + 100 * s;
                    float cy = H * (0.15f + i * 0.06f) + Mathf.Sin(t * 1.3f + i) * 20 * s;
                    float flap = Mathf.Sin(t * 9f + i * 2f) * 25f;
                    RotBox(new Vector2(cx - 9 * s, cy), new Vector2(20 * s, 3 * s), -20f - flap, sil);
                    RotBox(new Vector2(cx + 9 * s, cy), new Vector2(20 * s, 3 * s), 20f + flap, sil);
                    Disk(new Vector2(cx, cy), 3.5f * s, sil);
                }
                // Nick running
                float run = t * 10f;
                var nick = new Vector2(W * 0.3f, H * 0.78f);
                var body = new Color(0.02f, 0.02f, 0.03f);
                RotBox(nick + new Vector2(8, -70) * s, new Vector2(22, 60) * s, 15f, body);
                Disk(nick + new Vector2(18, -112) * s, 14 * s, body);
                RotBox(nick + new Vector2(0, -20) * s, new Vector2(12, 50) * s, Mathf.Sin(run) * 40f, body);
                RotBox(nick + new Vector2(10, -20) * s, new Vector2(12, 50) * s, -Mathf.Sin(run) * 40f, body);
                RotBox(nick + new Vector2(10, -80) * s, new Vector2(9, 42) * s, -Mathf.Sin(run) * 50f + 10f, body);
                // the monster watching
                var mon = new Vector2(W * 0.72f, H * 0.78f);
                float sway = Mathf.Sin(t * 0.8f) * 2f;
                RotBox(mon + new Vector2(0, -120) * s, new Vector2(30, 110) * s, -8f + sway, body);
                Disk(mon + new Vector2(-10, -190) * s, 18 * s, body);
                RotBox(mon + new Vector2(-12, -30) * s, new Vector2(12, 70) * s, 4f, body);
                RotBox(mon + new Vector2(12, -30) * s, new Vector2(12, 70) * s, -4f, body);
                RotBox(mon + new Vector2(-28, -100) * s, new Vector2(8, 110) * s, 12f + sway, body);
                RotBox(mon + new Vector2(22, -100) * s, new Vector2(8, 110) * s, -14f + sway, body);
                float blink = Mathf.Repeat(t, 4f) < 0.12f ? 0.1f : 1f;
                Disk(mon + new Vector2(-17, -192) * s, 4 * s, new Color(1f, 0.05f, 0.02f, blink));
                Disk(mon + new Vector2(-4, -192) * s, 4 * s, new Color(1f, 0.05f, 0.02f, blink));
                Disk(mon + new Vector2(-11, -192) * s, 14 * s, new Color(1f, 0f, 0f, 0.15f * blink));
            }
            Shadow(new Rect(0, H * 0.06f, W, 60 * s), "SURVIVE 6 DAYS IN ABANDONED FACTORY", sTitle, new Color(0.75f, 0.1f, 0.08f));
            Bar(new Rect(W * 0.25f, H * 0.9f, W * 0.5f, 18 * s), g.LoadProgress, new Color(0.6f, 0.08f, 0.06f), null);
            Shadow(new Rect(0, H * 0.9f + 24 * s, W, 30 * s), g.LoadText, sCenter, new Color(0.7f, 0.7f, 0.7f));
            string[] tips =
            {
                "Tip: The big one hears EVERYTHING. Sneak with CTRL.",
                "Tip: Blinding a calm monster works. Blinding an angry one does not.",
                "Tip: Stomp [X] to scare the little one away.",
                "Tip: The chainsaw robot must rest after running. That's your chance to hide.",
                "Tip: Save rooms have a green light. Monsters won't follow you in.",
                "Tip: Use headphones. Listen for footsteps.",
            };
            Shadow(new Rect(0, H * 0.95f, W, 30 * s), tips[Mathf.FloorToInt(t / 4f) % tips.Length], sCenter, new Color(1f, 0.85f, 0.5f, 0.8f));
        }
    }
}
