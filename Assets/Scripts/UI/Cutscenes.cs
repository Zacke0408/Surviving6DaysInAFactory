using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace S6D
{
    /// <summary>Skippable cutscenes (SPACE / ESC / ENTER).</summary>
    public class CutscenePlayer : MonoBehaviour
    {
        Coroutine co;
        Action endAction;
        bool skippable;
        float startT;
        readonly List<GameObject> temp = new List<GameObject>();
        Game G => Game.I;

        public bool Running => co != null;

        void Run(IEnumerator seq, Action onEnd, bool canSkip = true, GameState state = GameState.Cutscene)
        {
            if (co != null) { StopCoroutine(co); Finish(); }
            G.State = state;
            G.Hud.Letterbox = true;
            endAction = onEnd;
            skippable = canSkip;
            startT = Time.unscaledTime;
            co = StartCoroutine(Wrap(seq));
        }

        IEnumerator Wrap(IEnumerator seq)
        {
            yield return seq;
            co = null;
            Finish();
        }

        void Update()
        {
            if (co != null && skippable && Time.unscaledTime > startT + 0.4f && InputX.AnySkip)
            {
                StopCoroutine(co);
                co = null;
                Finish();
            }
        }

        void Finish()
        {
            G.Hud.Letterbox = false;
            G.Hud.ClearSubtitles();
            foreach (var t in temp) if (t != null) Destroy(t);
            temp.Clear();
            var a = endAction;
            endAction = null;
            a?.Invoke();
        }

        // ------------------------------------------------------------------ helpers
        Transform Cam => G.Cam.transform;

        void Detach()
        {
            Cam.SetParent(null);
        }

        IEnumerator CamPath(Vector3 a, Vector3 b, Vector3 lookA, Vector3 lookB, float dur)
        {
            float t = 0;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, t / dur);
                Cam.position = Vector3.Lerp(a, b, k);
                Cam.rotation = Quaternion.LookRotation(Vector3.Lerp(lookA, lookB, k) - Cam.position);
                yield return null;
            }
        }

        IEnumerator Wait(float t) { yield return new WaitForSeconds(t); }

        static float Dur(string text) => 1.6f + text.Length * 0.045f;

        float Say(string who, string text)
        {
            float d = Dur(text);
            G.Hud.Subtitle(who, text, d);
            return d;
        }

        T Temp<T>(T c) where T : Component { temp.Add(c.gameObject); return c; }
        GameObject Temp(GameObject g) { temp.Add(g); return g; }

        void BackToPlayer()
        {
            G.Player.AttachCamera();
            G.State = GameState.Playing;
        }

        // ------------------------------------------------------------------ INTRO
        public void Intro()
        {
            Run(IntroSeq(), () =>
            {
                var start = G.Level.Marker("start").position;
                G.Player.Teleport(start + Vector3.up * 0.1f, 0f);
                BackToPlayer();
                G.Hud.FadeIn(1f);
                G.Hud.BigTitle("NIGHT 1", "Find the three missing workers. Survive.");
                G.Hud.Notify("[TAB] inventory   [F] flashlight   [T] call Bo   [ESC] controls & settings", 8f);
            });
        }

        IEnumerator IntroSeq()
        {
            Detach();
            G.Hud.SetFade(1f, Color.black);
            G.Hud.FadeIn(2.5f);
            var lvl = G.Level;
            Vector3 car = lvl.Marker("car").position;
            Vector3 factory = new Vector3(lvl.W * Level.C * 0.5f, 6f, lvl.H * Level.C * 0.5f);
            AudioManager.I.Play2D("radio", 0.6f);
            Say("News", "...three workers are still missing at the old Lindqvist robot factory on the hill...");
            Say("News", "...police found no trace. People report screaming at night. Stay away from the area...");
            yield return CamPath(car + new Vector3(-14f, 22f, -30f), car + new Vector3(-3f, 4f, -9f), factory, factory + Vector3.down * 3f, 10f);

            Vector3 start = lvl.Marker("start").position;
            var bo = G.BoRef;
            Vector3 boPos = start + new Vector3(1.4f, 0, 2.2f);
            bo.agent.Warp(boPos);
            bo.transform.rotation = Quaternion.LookRotation(start - boPos);
            Vector3 eye = start + Vector3.up * 1.6f;
            Vector3 boHead = boPos + Vector3.up * 1.55f;
            G.Hud.ClearSubtitles();
            float t = 0;
            t += Say("Bo", "This is the place, Nick. The factory from the news.");
            t += Say("Nick", "Three people went in there... and never came out.");
            t += Say("Bo", "Then we find them. Together. Like always.");
            yield return CamPath(eye + Vector3.back * 0.5f, eye, boHead + Vector3.left * 0.5f, boHead, t);

            AudioManager.I.Play2D("gate", 1f);
            Vector3 gate = lvl.Marker("gate").position + Vector3.up * 1.6f;
            float shake = 0.6f;
            while (shake > 0)
            {
                shake -= Time.deltaTime;
                Cam.position = eye + UnityEngine.Random.insideUnitSphere * 0.05f * shake;
                Cam.rotation = Quaternion.Slerp(Cam.rotation, Quaternion.LookRotation(gate - eye), Time.deltaTime * 6f);
                yield return null;
            }
            bo.transform.rotation = Quaternion.LookRotation(gate - boPos);
            t = 0;
            t += Say("Bo", "WHAT?! The gate... it just locked itself behind us!");
            t += Say("Nick", "No way back now. We find them, and we get out.");
            t += Say("Bo", "It's so dark... There's a guard booth over there. Maybe it has a flashlight?");
            yield return CamPath(eye, eye, gate, boHead, t);
            G.Hud.FadeOut(0.6f);
            yield return Wait(0.7f);
        }

        // ------------------------------------------------------------------ dialog (rescues etc.)
        public void Dialog(List<(string who, string text)> lines, Transform lookAt)
        {
            Run(DialogSeq(lines, lookAt), BackToPlayer);
        }

        IEnumerator DialogSeq(List<(string who, string text)> lines, Transform lookAt)
        {
            Detach();
            Vector3 eye = G.Player.head.position;
            Vector3 target = lookAt.position + Vector3.up * 1.3f;
            float total = 0;
            foreach (var l in lines) total += Say(l.who, l.text);
            Quaternion from = Cam.rotation;
            float t = 0;
            while (t < total)
            {
                t += Time.deltaTime;
                Cam.position = eye;
                Cam.rotation = Quaternion.Slerp(from, Quaternion.LookRotation(target - eye), Mathf.Clamp01(t * 2f));
                yield return null;
            }
        }

        // ------------------------------------------------------------------ BOSS INTRO
        public void BossIntro(Monster boss)
        {
            Run(BossSeq(boss), () =>
            {
                boss.MakeBoss();
                BackToPlayer();
                G.Hud.BigTitle("UNIT ZERO", "Lure it in front of the FLOODLIGHTS and turn them on!");
            });
        }

        IEnumerator BossSeq(Monster boss)
        {
            Detach();
            Vector3 eye = G.Player.head.position;
            Vector3 head = boss.transform.position + Vector3.up * 2.2f;
            AudioManager.I.SetMusic(MusicMode.None);
            float t = 0;
            Quaternion from = Cam.rotation;
            while (t < 1.2f)
            {
                t += Time.deltaTime;
                Cam.position = eye;
                Cam.rotation = Quaternion.Slerp(from, Quaternion.LookRotation(head - eye), t / 1.2f);
                yield return null;
            }
            AudioManager.I.PlayAt("roar", head, 1f, 80f, 0.8f);
            t = 0;
            while (t < 2.2f)
            {
                t += Time.deltaTime;
                boss.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.3f, t / 2.2f);
                Cam.position = eye + UnityEngine.Random.insideUnitSphere * 0.03f;
                Cam.rotation = Quaternion.LookRotation(boss.transform.position + Vector3.up * 2.6f - eye);
                yield return null;
            }
            AudioManager.I.PlayAt("voice_bossintro", head, 1f, 80f, 1f, 6f);
            G.Hud.MonsterLine("YOU CAME TO ME. NOW NOTHING CAN STOP ME!", 3.5f);
            yield return Wait(3.5f);
            float d = 0;
            if (G.BoRef != null && G.BoRef.Alive) d += Say("Bo", "Nick! The floodlights! Turn them on when it's standing in front of them!");
            foreach (var s in G.Survivors)
            {
                if (s.sState != SurvivorState.Rescued || !s.Alive) continue;
                d += Say(s.DisplayName, s.Id == "greta" ? "I'm not hiding anymore. Let's get it!" : s.Id == "omar" ? "I've got your back, Nick!" : "Light and noise! It can't stand them!");
            }
            if (d == 0) d += Say("Nick", "Just me and you now... Floodlights. I need the floodlights.");
            yield return Wait(d);
        }

        // ------------------------------------------------------------------ ENDINGS
        public void Ending(EndingType type)
        {
            Run(EndingSeq(type), () => ShowEndCard(type), true, GameState.Ending);
        }

        void ShowEndCard(EndingType type)
        {
            G.Hud.Letterbox = false;
            G.Hud.SetFade(1f, Color.black);
            string title; Color c;
            var sb = new System.Text.StringBuilder();
            int rescued = G.RescuedCount;
            bool bo = G.BoRef != null && G.BoRef.Alive;
            switch (type)
            {
                case EndingType.Good:
                    title = "GOOD ENDING"; c = new Color(0.4f, 1f, 0.5f);
                    sb.AppendLine("Greta, Omar and Elsa all made it home. Bo made it. Every monster is gone.\n");
                    sb.AppendLine("A month later the factory was torn down.");
                    sb.AppendLine("But sometimes, late at night, Bo's old walkie-talkie crackles...");
                    sb.AppendLine("...and something on the other end is laughing.\n");
                    break;
                case EndingType.PrettyGood:
                    title = "PRETTY GOOD ENDING"; c = new Color(1f, 0.85f, 0.4f);
                    sb.AppendLine("Unit Zero is dead. You made it out. But not everything went right:\n");
                    if (!bo) sb.AppendLine("- Bo didn't make it. His walkie-talkie still sits on your shelf.");
                    if (rescued < 3) sb.AppendLine("- Only " + rescued + " of the 3 missing workers came home.");
                    if (!G.HasFlag("dead:chainsaw")) sb.AppendLine("- The chainsaw robot was never found...");
                    if (!G.HasFlag("dead:crawler")) sb.AppendLine("- Something small still laughs in the vents.");
                    sb.AppendLine();
                    break;
                default:
                    title = "BAD ENDING"; c = new Color(1f, 0.2f, 0.15f);
                    sb.AppendLine("You survived. But nobody else did.\n");
                    sb.AppendLine("The police found only you, standing alone in the rain.\nNobody believes your story.\n");
                    break;
            }
            sb.AppendLine("Days survived: " + G.Env.Day + (G.Env.Day <= 6 ? "  (faster than 6 days!)" : ""));
            sb.AppendLine("Time played: " + Mathf.FloorToInt(G.PlayTime / 60f) + " min     Deaths: " + G.Deaths + "     Monsters destroyed: " + G.MonstersKilled);
            sb.AppendLine("\nThanks for playing!  -  Idea & design: Isak and Filip");
            G.Hud.ShowEndCard(title, sb.ToString(), c);
            AudioManager.I.SetMusic(MusicMode.Menu);
        }

        IEnumerator EndingSeq(EndingType type)
        {
            var lvl = G.Level;
            G.Hud.FadeOut(1.5f);
            yield return Wait(2f);
            Detach();
            G.Hud.ClearSubtitles();
            foreach (var m in G.Monsters) if (m != null && m.state != MState.Dead) m.gameObject.SetActive(false);
            if (type != EndingType.Bad) { G.Env.T = 615f; G.Env.SyncDay(); } // the sun comes up
            AudioManager.I.SetMusic(MusicMode.Explore);

            Vector3 gate = lvl.Marker("gate").position;
            if (G.GateRef != null) G.GateRef.opening = true;
            AudioManager.I.PlayAt("gate", gate, 1f, 60f);

            // vehicles drive in
            var cars = new List<(Transform t, Vector3 from, Vector3 to)>();
            cars.Add(Vehicle(VehicleKind.Police, gate + new Vector3(-2f, 0, -30f), gate + new Vector3(-9f, 0, 8f)));
            cars.Add(Vehicle(VehicleKind.Police, gate + new Vector3(2f, 0, -40f), gate + new Vector3(8f, 0, 7f)));
            cars.Add(Vehicle(VehicleKind.Ambulance, gate + new Vector3(0, 0, -52f), gate + new Vector3(-1f, 0, 13f)));
            cars.Add(Vehicle(VehicleKind.Truck, gate + new Vector3(0, 0, -66f), gate + new Vector3(12f, 0, 16f)));
            var siren = Temp(new GameObject("Siren"));
            siren.transform.position = gate;
            AudioManager.Loop3D(siren, "siren", 0.8f, 120f, 10f);

            Vector3 camPos = gate + new Vector3(14f, 3.2f, 5f);
            G.Hud.FadeIn(2f);
            float t = 0;
            while (t < 8f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, t / 8f);
                foreach (var c in cars)
                {
                    c.t.position = Vector3.Lerp(c.from, c.to, k);
                    Vector3 dir = c.to - c.from; dir.y = 0;
                    c.t.rotation = Quaternion.LookRotation(dir);
                }
                siren.transform.position = cars[0].t.position;
                Cam.position = camPos;
                Cam.rotation = Quaternion.LookRotation(Vector3.Lerp(gate + Vector3.up * 1.5f, gate + new Vector3(0, 1.5f, 10f), k) - camPos);
                yield return null;
            }

            // monsters on the ground, dragged to the truck by police
            Vector3 truck = cars[3].to;
            var drags = new List<(Transform t, Vector3 from)>();
            Vector3 entrance = new Vector3(21 * Level.C, 0, (lvl.H - 1 - 27) * Level.C);
            var bossCorpse = Corpse(MonsterKind.Stalker, entrance + new Vector3(-6f, 0, -2f), 1.3f);
            drags.Add((bossCorpse, bossCorpse.position));
            if (G.HasFlag("dead:chainsaw")) { var cc = Corpse(MonsterKind.Chainsaw, entrance + new Vector3(-9f, 0, -5f), 1f); drags.Add((cc, cc.position)); }
            var draggers = new List<Transform>();
            foreach (var d in drags)
            {
                var cop = PersonRig(true, d.from + new Vector3(0.6f, 0, -1.2f));
                draggers.Add(cop);
            }
            // survivors carried on stretchers to the ambulance
            Vector3 amb = cars[2].to;
            var stretchers = new List<(Transform t, Vector3 from)>();
            int i = 0;
            foreach (var s in G.Survivors)
            {
                if (s.sState != SurvivorState.Rescued || !s.Alive) continue;
                var st = Stretcher(s.Id, entrance + new Vector3(2f + i * 2.5f, 0, -1f));
                stretchers.Add((st, st.position));
                i++;
            }
            if (G.BoRef != null && G.BoRef.Alive)
            {
                var bo = Characters.Bo(Temp(new GameObject("BoEnd")).transform);
                bo.transform.parent.position = camPos + new Vector3(-2.5f, -3.2f, 2.5f);
                bo.transform.parent.rotation = Quaternion.LookRotation(gate - bo.transform.parent.position);
            }

            float lineT = 0;
            switch (type)
            {
                case EndingType.Good:
                    lineT += Say("Police", "We got a call about screams up here... Good lord. What happened here?");
                    lineT += Say("Bo", "We did it, Nick... we actually did it. All of them.");
                    lineT += Say("Nick", "Six days... it felt like six years.");
                    break;
                case EndingType.PrettyGood:
                    lineT += Say("Police", "Get the medics over here! Now!");
                    lineT += Say("Nick", "It's over. It's finally over. ...Isn't it?");
                    break;
                default:
                    lineT += Say("Police", "Sir? Sir, are you alone? Where are the others?");
                    lineT += Say("Nick", "...They're gone. All of them.");
                    break;
            }
            t = 0;
            float dur = Mathf.Max(10f, lineT + 1f);
            Vector3 cam2 = entrance + new Vector3(8f, 2.5f, -10f);
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                for (int j = 0; j < drags.Count; j++)
                {
                    var p = Vector3.Lerp(drags[j].from, truck + Vector3.left * 2f, k);
                    drags[j].t.position = p;
                    draggers[j].position = p + new Vector3(0.6f, 0, 1.2f);
                    draggers[j].rotation = Quaternion.LookRotation((truck - p).normalized + Vector3.up * 0.0001f);
                    draggers[j].GetComponentInChildren<Rig>().speed = 1.2f;
                }
                foreach (var st in stretchers) st.t.position = Vector3.Lerp(st.from, amb + Vector3.back * 3f, k);
                Cam.position = Vector3.Lerp(camPos, cam2, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 4f)));
                Vector3 look = stretchers.Count > 0 ? stretchers[0].t.position : drags[0].t.position;
                Cam.rotation = Quaternion.Slerp(Cam.rotation, Quaternion.LookRotation(look + Vector3.up - Cam.position), Time.deltaTime * 2f);
                yield return null;
            }
            // final shot: the factory at dawn
            G.Hud.FadeOut(1f);
            yield return Wait(1.2f);
            Vector3 fac = new Vector3(lvl.W * Level.C * 0.5f, 8f, lvl.H * Level.C * 0.5f);
            G.Hud.FadeIn(1.5f);
            if (type == EndingType.Good) Say("Bo", "Hey Nick... did you hear that? ...Nah. Never mind.");
            AudioManager.I.PlayAt("laugh", fac, 0.4f, 300f, 0.9f, 60f);
            yield return CamPath(gate + new Vector3(0, 2f, -20f), gate + new Vector3(0, 12f, -45f), fac, fac + Vector3.up * 6f, 6f);
            G.Hud.FadeOut(1.5f);
            yield return Wait(1.6f);
        }

        enum VehicleKind { Police, Ambulance, Truck }

        (Transform, Vector3, Vector3) Vehicle(VehicleKind kind, Vector3 from, Vector3 to)
        {
            var go = Temp(new GameObject(kind.ToString()));
            var t = go.transform;
            t.position = from;
            Color body = kind == VehicleKind.Police ? new Color(0.9f, 0.9f, 0.92f) : kind == VehicleKind.Ambulance ? new Color(0.95f, 0.9f, 0.2f) : new Color(0.15f, 0.17f, 0.2f);
            var model = AssetLib.TryModel(kind == VehicleKind.Police ? "PoliceCar" : kind == VehicleKind.Ambulance ? "Ambulance" : "Truck", t, kind == VehicleKind.Truck ? 3.5f : kind == VehicleKind.Ambulance ? 2.8f : 1.6f);
            if (model == null)
            {
                float len = kind == VehicleKind.Police ? 4.6f : kind == VehicleKind.Ambulance ? 5.8f : 8f;
                float h = kind == VehicleKind.Police ? 0.8f : 2.2f;
                AssetLib.Block(t, new Vector3(0, 0.4f + h * 0.5f, 0), new Vector3(2f, h, len), AssetLib.Solid(body, 0.6f, 0.3f), false, "Body");
                if (kind == VehicleKind.Police)
                {
                    AssetLib.Block(t, new Vector3(0, 1.5f, -0.3f), new Vector3(1.8f, 0.6f, 2.2f), AssetLib.Solid(new Color(0.05f, 0.06f, 0.08f), 0.9f), false, "Cabin");
                    AssetLib.Block(t, new Vector3(0, 0.75f, 0), new Vector3(2.02f, 0.25f, len * 0.9f), AssetLib.Solid(new Color(0.1f, 0.2f, 0.6f), 0.5f), false, "Stripe");
                }
                foreach (var wx in new[] { -1f, 1f }) foreach (var wz in new[] { -len * 0.3f, len * 0.3f })
                    AssetLib.Cyl(t, new Vector3(wx, 0.4f, wz), 0.8f, 0.3f, AssetLib.Solid(new Color(0.05f, 0.05f, 0.05f))).transform.localRotation = Quaternion.Euler(0, 0, 90);
                for (int s = -1; s <= 1; s += 2)
                    AssetLib.Block(t, new Vector3(s * 0.6f, 0.9f, len * 0.5f), new Vector3(0.3f, 0.15f, 0.02f), AssetLib.Emissive(Color.white, 4f), false, "Headlight");
            }
            if (kind != VehicleKind.Truck)
            {
                float top = kind == VehicleKind.Police ? 1.85f : 2.7f;
                var f = go.AddComponent<Flasher>();
                f.Build(t, top, kind == VehicleKind.Police);
            }
            var hl = new GameObject("Beam");
            hl.transform.SetParent(t, false);
            hl.transform.localPosition = new Vector3(0, 1f, 3f);
            var l = hl.AddComponent<Light>();
            l.type = LightType.Spot; l.range = 25f; l.spotAngle = 60f; l.intensity = 5f; l.shadows = LightShadows.None;
            return (t, from, to);
        }

        Transform Corpse(MonsterKind kind, Vector3 pos, float scale)
        {
            var go = Temp(new GameObject("Corpse_" + kind));
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * scale;
            var rig = kind == MonsterKind.Stalker ? Characters.Stalker(go.transform) : Characters.Chainsaw(go.transform);
            rig.pose = RigPose.Dead;
            rig.SetEyes(false);
            return go.transform;
        }

        Transform PersonRig(bool police, Vector3 pos)
        {
            var go = Temp(new GameObject(police ? "Cop" : "Medic"));
            go.transform.position = pos;
            Characters.Uniform(go.transform, police);
            return go.transform;
        }

        Transform Stretcher(string survivorId, Vector3 pos)
        {
            var go = Temp(new GameObject("Stretcher_" + survivorId));
            go.transform.position = pos;
            var t = go.transform;
            AssetLib.Block(t, new Vector3(0, 0.85f, 0), new Vector3(0.7f, 0.1f, 2.1f), AssetLib.Solid(new Color(0.9f, 0.9f, 0.9f), 0.4f), false, "Bed");
            var body = new GameObject("Body").transform;
            body.SetParent(t, false);
            body.localPosition = new Vector3(0, 0.9f, 0.9f);
            body.localRotation = Quaternion.Euler(0, 180, 0);
            Rig r = survivorId == "greta" ? Characters.Greta(body) : survivorId == "omar" ? Characters.Omar(body) : Characters.Elsa(body);
            r.pose = RigPose.Lying;
            foreach (var z in new[] { -1.3f, 1.3f })
            {
                var medic = new GameObject("Medic").transform;
                medic.SetParent(t, false);
                medic.localPosition = new Vector3(0, 0, z);
                var mr = Characters.Uniform(medic, false);
                mr.speed = 1.2f;
            }
            return t;
        }

        // ------------------------------------------------------------------ LOST ALL LIVES
        public void LostAllLives(Monster killer)
        {
            Run(LostSeq(killer), () =>
            {
                G.Hud.Letterbox = false;
                G.Hud.SetFade(1f, Color.black);
                G.Hud.ShowEndCard("BAD ENDING - YOU LOST THE GAME",
                    "Nick lost all 6 lives.\n\nThe monsters are still out there... and the missing workers were never found.\n\n" +
                    "Days survived: " + G.Env.Day + "     Time played: " + Mathf.FloorToInt(G.PlayTime / 60f) + " min\n\nTry again - maybe on a less scary level?",
                    new Color(0.9f, 0.1f, 0.08f));
            }, true, GameState.Ending);
        }

        IEnumerator LostSeq(Monster killer)
        {
            G.Hud.FadeOut(0.4f, new Color(0.3f, 0, 0));
            yield return Wait(1.5f);
            Detach();
            var p = G.Player;
            Vector3 eye = p.transform.position + Vector3.up * 0.25f;
            Vector3 fwd = p.transform.forward;
            var go = Temp(new GameObject("StandingOver"));
            go.transform.position = p.transform.position + fwd * 1.2f;
            go.transform.rotation = Quaternion.LookRotation(-fwd);
            go.transform.localScale = Vector3.one * 1.15f;
            var rig = Characters.Stalker(go.transform);
            Vector3 head = go.transform.position + Vector3.up * 2.3f;
            if (killer != null) killer.gameObject.SetActive(false);
            G.Hud.FadeIn(1.5f);
            float t = 0;
            AudioManager.I.PlayAt("voice_killedhim", head, 1f, 40f, 1f, 5f);
            G.Hud.MonsterLine("I FINALLY KILLED HIM! NOW NOTHING CAN STOP ME FROM KILLING THE OTHERS!", 6f);
            while (t < 6f)
            {
                t += Time.deltaTime;
                Cam.position = eye;
                Cam.rotation = Quaternion.LookRotation(head - eye) * Quaternion.Euler(0, 0, 12f);
                yield return null;
            }
            AudioManager.I.PlayAt("roar", head, 1f, 40f, 0.8f);
            G.Hud.FadeOut(1.5f);
            yield return Wait(1.8f);
        }
    }

    /// <summary>Red/blue flashing lights on police cars and ambulances.</summary>
    public class Flasher : MonoBehaviour
    {
        Light a, b;
        Material ma, mb;

        public void Build(Transform t, float top, bool police)
        {
            Color ca = police ? new Color(0.1f, 0.2f, 1f) : new Color(1f, 0.1f, 0.05f);
            Color cb = new Color(1f, 0.08f, 0.05f);
            ma = AssetLib.EmissiveInstance(ca, 6f);
            mb = AssetLib.EmissiveInstance(cb, 6f);
            AssetLib.Block(t, new Vector3(-0.35f, top, 0), new Vector3(0.6f, 0.15f, 0.3f), ma, false, "LightA");
            AssetLib.Block(t, new Vector3(0.35f, top, 0), new Vector3(0.6f, 0.15f, 0.3f), mb, false, "LightB");
            a = MakeLight(t, new Vector3(-0.4f, top + 0.3f, 0), ca);
            b = MakeLight(t, new Vector3(0.4f, top + 0.3f, 0), cb);
        }

        Light MakeLight(Transform t, Vector3 p, Color c)
        {
            var g = new GameObject("FlashLight");
            g.transform.SetParent(t, false);
            g.transform.localPosition = p;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point; l.range = 14f; l.intensity = 4f; l.color = c; l.shadows = LightShadows.None;
            return l;
        }

        void Update()
        {
            if (a == null) return;
            bool on = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
            a.enabled = on; b.enabled = !on;
            ma.SetColor("_EmissionColor", a.color * (on ? 6f : 0.2f));
            mb.SetColor("_EmissionColor", b.color * (on ? 0.2f : 6f));
        }
    }

    /// <summary>Grey, dark, grainy look. Reacts to stress, health and jumpscares.</summary>
    public class PostFX : MonoBehaviour
    {
        Vignette vig;
        ColorAdjustments col;
        FilmGrain grain;
        ChromaticAberration ca;
        LensDistortion lens;
        float kick;

        void Awake()
        {
            var go = new GameObject("PostFX");
            go.transform.SetParent(transform);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = prof;
            var tm = prof.Add<Tonemapping>(true);
            tm.mode.value = TonemappingMode.ACES;
            var bloom = prof.Add<Bloom>(true);
            bloom.intensity.value = 0.8f;
            bloom.threshold.value = 1f;
            bloom.scatter.value = 0.6f;
            vig = prof.Add<Vignette>(true);
            vig.intensity.value = 0.35f;
            vig.smoothness.value = 0.45f;
            col = prof.Add<ColorAdjustments>(true);
            col.saturation.value = -35f;
            col.contrast.value = 12f;
            col.postExposure.value = 0.3f;
            grain = prof.Add<FilmGrain>(true);
            grain.type.value = FilmGrainLookup.Medium3;
            grain.intensity.value = 0.35f;
            ca = prof.Add<ChromaticAberration>(true);
            ca.intensity.value = 0.05f;
            lens = prof.Add<LensDistortion>(true);
            lens.intensity.value = 0f;
        }

        public void Kick(float k) { kick = Mathf.Max(kick, k); }

        void Update()
        {
            var g = Game.I;
            kick = Mathf.MoveTowards(kick, 0, Time.unscaledDeltaTime * 2f);
            float stress = 0f, hurt = 0f, tired = 0f;
            if (g != null && g.Player != null && (g.State == GameState.Playing || g.State == GameState.Dead))
            {
                stress = g.Player.Stats.Stress / 100f;
                hurt = 1f - g.Player.Stats.Health / g.Player.Stats.MaxHealth;
                tired = g.Player.Stats.Exhausted ? 1f : 0f;
            }
            vig.intensity.value = 0.33f + stress * 0.22f + hurt * 0.2f + kick * 0.2f;
            vig.color.value = Color.Lerp(Color.black, new Color(0.45f, 0f, 0f), Mathf.Clamp01(hurt * 0.9f + kick * 0.6f));
            ca.intensity.value = Mathf.Clamp01(0.05f + stress * 0.45f + kick);
            col.saturation.value = -35f - tired * 40f - hurt * 25f;
            grain.intensity.value = Mathf.Clamp01(0.3f + stress * 0.35f);
            lens.intensity.value = -kick * 0.45f;
        }
    }
}
