using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace S6D
{
    public enum StartMode { None, NewGame, Continue }

    /// <summary>
    /// Survive 6 Days in Abandoned Factory - the game. Created automatically when any scene starts,
    /// so you only need to press Play in Unity.
    /// </summary>
    public class Game : MonoBehaviour
    {
        public static Game I;
        public static StartMode Pending = StartMode.None;

        public GameState State = GameState.Loading;
        public Camera Cam;
        public Level Level;
        public WorldEnv Env;
        public Player Player;
        public Bo BoRef;
        public RobotFriend Robot;
        public HUD Hud;
        public CutscenePlayer Cutscenes;
        public PostFX Fx;
        public Gate GateRef;
        public Monster Boss;

        public readonly List<Monster> Monsters = new List<Monster>();
        public readonly List<Companion> Companions = new List<Companion>();
        public readonly List<Survivor> Survivors = new List<Survivor>();
        public readonly List<Pickup> Dropped = new List<Pickup>();
        public readonly List<LootSack> Sacks = new List<LootSack>();
        public readonly HashSet<string> Flags = new HashSet<string>();
        public readonly List<string> Notes = new List<string>();

        public float Threat { get; private set; }
        public float PlayTime;
        public int Deaths, SavesMade, MonstersKilled;
        public string LastSave;
        public float LoadProgress;
        public string LoadText = "";
        SaveData loaded;
        float nextJumpscare, hideCheckT = 3f, musicT = 90f, screamT = 10f, bossCheckT;
        bool creepyMusic;

        // ------------------------------------------------------------------ boot
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            // remove the template scene's camera/light/volume - the game makes its own
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Destroy(c.gameObject);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) Destroy(l.gameObject);
            foreach (var v in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None)) Destroy(v.gameObject);
            new GameObject("S6D_Game").AddComponent<Game>();
        }

        /// <summary>Throw everything away and start again (used by the menu).</summary>
        public static void Restart(StartMode mode)
        {
            Pending = mode;
            Time.timeScale = 1f;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            foreach (var go in scene.GetRootGameObjects()) Destroy(go);
            I = null;
            new GameObject("S6D_Game").AddComponent<Game>();
        }

        void Awake()
        {
            I = this;
            NoiseSystem.Clear();
            Valve.Sequence.Clear();
            Settings.Load();
            Time.timeScale = 1f;

            var cg = new GameObject("MainCamera");
            Cam = cg.AddComponent<Camera>();
            cg.tag = "MainCamera";
            cg.AddComponent<AudioListener>();
            Cam.nearClipPlane = 0.05f;
            Cam.farClipPlane = 160f;
            Cam.fieldOfView = Settings.Fov;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = Color.black;
            var data = Cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            new GameObject("Audio").AddComponent<AudioManager>().transform.SetParent(transform);
            Hud = gameObject.AddComponent<HUD>();
            Cutscenes = gameObject.AddComponent<CutscenePlayer>();
            Fx = gameObject.AddComponent<PostFX>();
            var eg = new GameObject("Environment");
            Env = eg.AddComponent<WorldEnv>();
            Env.Init();
        }

        void OnDestroy() { if (I == this) I = null; }

        IEnumerator Start()
        {
            State = GameState.Loading;
            LoadText = "Generating sounds...";
            yield return AudioManager.Prepare(p => LoadProgress = p * 0.3f);

            if (Pending == StartMode.Continue)
            {
                loaded = SaveSystem.Read();
                if (loaded != null)
                {
                    foreach (var f in loaded.flags) Flags.Add(f);
                    Notes.AddRange(loaded.notes);
                    Diff.Level = (Difficulty)loaded.difficulty;
                }
            }

            Level = new GameObject("Factory").AddComponent<Level>();
            yield return LevelBuilder.Build(Level, (p, t) => { LoadProgress = 0.3f + p * 0.65f; LoadText = t; });
            LoadProgress = 1f;
            LoadText = "Ready.";
            AudioManager.I.StartAmbience();
            yield return new WaitForSeconds(0.4f);

            var mode = Pending;
            Pending = StartMode.None;
            if (mode == StartMode.None) EnterMenu();
            else StartGame(loaded);
        }

        // ------------------------------------------------------------------ menu
        void EnterMenu()
        {
            State = GameState.Menu;
            Env.T = 200f;
            AudioManager.I.SetMusic(MusicMode.Menu);
            Hud.FadeIn(2f);
        }

        void MenuCamera()
        {
            var car = Level.Marker("car").position;
            float t = Time.time * 0.05f;
            Vector3 pos = car + new Vector3(Mathf.Sin(t) * 6f - 4f, 5f + Mathf.Sin(t * 0.7f), -14f);
            Vector3 look = new Vector3(Level.W * Level.C * 0.5f, 6f, Level.H * Level.C * 0.45f);
            Cam.transform.SetParent(null);
            Cam.transform.position = pos;
            Cam.transform.rotation = Quaternion.LookRotation(look - pos);
            screamT -= Time.deltaTime;
            if (screamT <= 0)
            {
                screamT = Random.Range(12f, 30f);
                AudioManager.I.PlayAt("scream_far", look + Random.insideUnitSphere * 30f, 0.6f, 200f, Random.Range(0.85f, 1.1f), 40f);
            }
        }

        // ------------------------------------------------------------------ starting a game
        void StartGame(SaveData d)
        {
            Diff.Level = d != null ? (Difficulty)d.difficulty : Diff.Level;
            Vector3 start = Level.Marker("start").position + Vector3.up * 0.1f;
            float yaw = 0f;
            SavePoint sp = d != null ? Level.FindSave(d.savePoint) : null;
            if (sp != null) { start = sp.SpawnPos; yaw = sp.transform.eulerAngles.y; LastSave = sp.Id; }

            Player = Player.Create(start, yaw, Cam);
            if (d != null)
            {
                Player.Stats.Health = d.health;
                Player.Stats.Lives = d.lives;
                Player.Stats.Hunger = d.hunger;
                Player.Flash.Battery = d.battery;
                Player.Inv.Capacity = d.capacity;
                Player.Inv.Slots = new List<ItemStack>(d.slots);
                for (int i = 0; i < d.clips.Count && i < 5; i++) Player.Inv.Clip[(WeaponType)i] = d.clips[i];
                Env.T = d.cycleTime;
                Env.Day = d.day;
                PlayTime = d.playTime;
                Deaths = d.deaths;
                SavesMade = d.saves;
            }
            else
            {
                Player.Inv.Add(new ItemStack(ItemType.Walkie, 1));
                Env.T = 150f;
                Env.Day = 1;
            }

            // Bo
            bool boAlive = d == null || d.boAlive;
            BoRef = Bo.Spawn(start + Player.transform.right * 1.6f + Player.transform.forward * 1.5f);
            if (d != null)
            {
                BoRef.Following = d.boFollow;
                BoRef.health = d.boHealth;
                if (!boAlive) { BoRef.Alive = false; BoRef.rig.pose = RigPose.Dead; BoRef.agent.enabled = false; BoRef.gameObject.SetActive(false); }
            }

            // survivors
            foreach (var id in new[] { "greta", "omar", "elsa" })
            {
                var m = Level.Marker(id);
                var s = Survivor.Spawn(id, m.position, m.rotation);
                Survivors.Add(s);
                if (d != null)
                {
                    var sv = d.survivors.Find(x => x.id == id);
                    if (sv != null)
                    {
                        s.ApplyState((SurvivorState)sv.state, sv.health);
                        if (sv.state == (int)SurvivorState.Rescued) s.agent.Warp(start + Random.insideUnitSphere.normalized * 2f);
                    }
                }
            }

            // monsters
            var robots = Level.MarkerList("robot");
            for (int i = 0; i < robots.Count; i++)
            {
                string id = "robot" + i;
                if (HasFlag("dead:" + id)) continue;
                Monsters.Add(Monster.Spawn(MonsterKind.Robot, robots[i].position, id, i % 2 == 0, i % 2));
            }
            if (!HasFlag("dead:stalker")) Monsters.Add(Monster.Spawn(MonsterKind.Stalker, Level.Marker("stalker").position, "stalker", false));
            if (!HasFlag("dead:chainsaw")) Monsters.Add(Monster.Spawn(MonsterKind.Chainsaw, Level.Marker("chainsaw").position, "chainsaw", false));
            if (!HasFlag("dead:crawler")) Monsters.Add(Monster.Spawn(MonsterKind.Crawler, Level.Marker("crawler").position, "crawler", true));

            // robot friend, dropped items, loot sacks
            if (d != null)
            {
                if (d.robotBuilt && d.robotAlive) Robot = RobotFriend.Spawn(start + Player.transform.right * -1.2f, d.robotBattery);
                foreach (var dr in d.dropped)
                {
                    if (dr.sack) LootSack.Spawn(dr.pos, dr.contents);
                    else Pickup.Spawn(dr.type, dr.count, dr.keyId, dr.pos, null, true);
                }
            }
            Env.SyncDay();
            if (Env.IsDay) OnDayNightChanged(true);

            AudioManager.I.SetMusic(MusicMode.Explore);
            if (d == null) Cutscenes.Intro();
            else
            {
                State = GameState.Playing;
                Hud.FadeIn(1.5f);
                Hud.Notify("Game loaded.");
            }
        }

        // ------------------------------------------------------------------ flags
        public bool HasFlag(string f) => Flags.Contains(f);
        public void SetFlag(string f) => Flags.Add(f);
        public void ClearFlag(string f) => Flags.Remove(f);

        // ------------------------------------------------------------------ update
        void Update()
        {
            float dt = Time.deltaTime;
            switch (State)
            {
                case GameState.Menu:
                    MenuCamera();
                    break;
                case GameState.Playing:
                    PlayTime += dt;
                    PlayingUpdate(dt);
                    break;
            }
            Cursor.lockState = State == GameState.Playing && !Hud.BlockingUI ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
        }

        void PlayingUpdate(float dt)
        {
            // threat & music
            float threat = 0f;
            bool chase = false;
            var pp = Player.transform.position;
            foreach (var m in Monsters)
            {
                if (m == null) continue;
                threat = Mathf.Max(threat, m.ThreatTo(pp));
                if (m.ChasingPlayer && (m.transform.position - pp).magnitude < 40f) chase = true;
            }
            Threat = threat;
            musicT -= dt;
            if (musicT <= 0) { musicT = Random.Range(90f, 180f); creepyMusic = !creepyMusic; }
            if (Boss != null && Boss.state != MState.Dead) AudioManager.I.SetMusic(MusicMode.Boss);
            else if (chase) AudioManager.I.SetMusic(MusicMode.Chase);
            else if (AudioManager.I.Music == MusicMode.Chase && Threat > 0.3f) { }
            else AudioManager.I.SetMusic(creepyMusic ? MusicMode.Creepy : MusicMode.Explore);
            AudioManager.I.PlayerSoundsOn = true;

            // distant screams
            screamT -= dt;
            if (screamT <= 0)
            {
                screamT = Random.Range(40f, 100f);
                AudioManager.I.PlayAt("scream_far", pp + Random.insideUnitSphere.normalized * 40f, 0.35f, 120f, Random.Range(0.85f, 1.1f), 30f);
            }

            // hiding: calm down with the skill check
            if (Player.IsHidden)
            {
                hideCheckT -= dt;
                if (hideCheckT <= 0 && Threat >= 0.25f && Player.Stats.Stress > 25f && !Hud.SkillActive)
                {
                    hideCheckT = Random.Range(2.5f, 4.5f);
                    Hud.StartSkillCheck(OnSkillResult);
                }
            }

            // boss arena
            bossCheckT -= dt;
            if (bossCheckT <= 0)
            {
                bossCheckT = 0.3f;
                if (!HasFlag("boss_started") && Level.AreaName(pp) == "Loading Dock") StartBossFight();
            }

            if (Hud.BlockingUI) return;
            if (InputX.Down(Key.Escape)) Hud.OpenPause();
            else if (InputX.Down(Key.Tab) || InputX.Down(Key.I)) Hud.OpenInventory();
            else if (InputX.Down(Key.J)) Hud.OpenJournal();
            else if (InputX.Down(Key.M)) Hud.OpenMap();
            if (InputX.Down(Key.T))
            {
                if (!Player.Inv.Has(ItemType.Walkie)) Hud.Notify("You need the walkie-talkie to call Bo.");
                else if (BoRef != null) BoRef.Walkie();
            }
            if (InputX.Down(Key.G) && BoRef != null && BoRef.Alive)
            {
                if (Player.Inv.Has(ItemType.Walkie) || (BoRef.transform.position - pp).magnitude < 8f) BoRef.ToggleMode();
            }
        }

        void OnSkillResult(bool ok, bool great)
        {
            var p = Player;
            if (ok)
            {
                p.Stats.Stress = Mathf.Max(0, p.Stats.Stress - (great ? 35f : 22f));
                return;
            }
            AudioManager.I.PlayAt("gasp", p.cam.transform.position, 1f, 25f);
            p.Stats.AddStress(10f);
            NoiseSystem.Emit(p.transform.position, 14f, 0.5f, true);
            foreach (var m in Monsters)
            {
                if (m == null || !m.Active) continue;
                if ((m.transform.position - p.transform.position).magnitude < 18f) m.SuspectHidingSpot(p.Hide, false);
            }
            Hud.Notify("Nick panicked! The monster heard you!");
        }

        public void OnPlayerHid(HidingSpot s)
        {
            foreach (var m in Monsters)
            {
                if (m == null || !m.Active) continue;
                if (m.JustSawPlayer) m.SuspectHidingSpot(s, true);
            }
        }

        public bool InSafeZone(Vector3 p)
        {
            foreach (var s in Level.SavePoints) if ((s.transform.position - p).sqrMagnitude < 4.5f * 4.5f) return true;
            return false;
        }

        public void TryJumpscare(MonsterKind kind)
        {
            if (Time.time < nextJumpscare) return;
            nextJumpscare = Time.time + Diff.JumpscareCooldown;
            Hud.Jumpscare(kind);
        }

        public void MonsterSays(Monster m, string clip, string text)
        {
            AudioManager.I.PlayAt(clip, m.HeadPos, 1f, 50f, 1f, 4f);
            Hud.MonsterLine(text);
        }

        public void OnDayNightChanged(bool isDay)
        {
            foreach (var m in Monsters) if (m != null && m.nightOnly) m.SetDormant(isDay);
        }

        // ------------------------------------------------------------------ progress events
        public void ReadNote(string id)
        {
            if (!Notes.Contains(id)) { Notes.Add(id); Hud.Notify("Note added to journal [J]"); }
            Hud.ShowNote(id);
        }

        public void PowerOn()
        {
            if (HasFlag("power")) return;
            SetFlag("power");
            AudioManager.I.Play2D("power_on", 1f);
            AudioManager.I.PlayAt("door_slam", Player.transform.position + Vector3.up * 5f, 0.6f, 50f, 0.6f);
            foreach (var d in Level.Doors) if (d.kind == DoorKind.Power && d.Locked) d.Unlock();
            Hud.BigTitle("POWER RESTORED", "The lights in the assembly hall are back... and the furnace shutter is open.");
            Player.Shake(0.4f, 0.05f);
            foreach (var m in Monsters)
            {
                if (m == null || m.kind != MonsterKind.Stalker || !m.Active) continue;
                NoiseSystem.Emit(Player.transform.position, 60f, 0.3f, true);
                AudioManager.I.PlayAt("roar", m.HeadPos, 1f, 80f);
            }
            Hud.Subtitle("Nick", "That roar... the lights made it angry.", 4f);
        }

        public void BuildRobotFriend(Bo bo)
        {
            SetFlag("robot_built");
            AudioManager.I.PlayAt("build", bo.transform.position, 1f, 25f);
            Hud.Subtitle("Bo", "Give me a minute... a wire here, a battery there...", 3f);
            Hud.Subtitle("Bo", "TA-DA! Meet our new little friend. Keep its battery charged!", 4f);
            Robot = RobotFriend.Spawn(bo.transform.position + bo.transform.forward, 100f);
        }

        public string BoHint()
        {
            var inv = Player.Inv;
            if (!HasFlag("robot_built") && inv.Count(ItemType.RobotPart) > 0) return "If you find 3 robot parts, I can build us a little helper robot!";
            if (!inv.Has(ItemType.Flashlight)) return "We need a flashlight. That guard booth by the gate might have one.";
            if (!HasFlag("rescued:greta")) return "Greta was a technician. Maybe she's in the storage room off the big hall? It's pitch black in there...";
            if (!HasFlag("unlocked:0_27_23")) return "Greta gave you the office key. The offices are next to the lobby.";
            if (!HasFlag("unlocked:0_31_17")) return "The power room needs a code. The director's memo said it's the year the factory opened... the plaque in the lobby!";
            if (!HasFlag("rescued:omar")) return "Did you check the medical bay upstairs? Take the stairs in my workshop.";
            if (!HasFlag("power")) return "The fuse box needs two fuses: one in the medical bay, one in the locker room.";
            if (!HasFlag("rescued:elsa")) return "The furnace room is open now. Lars' checklist in the control room said something about the valve order.";
            return "The loading dock is behind the furnace room. I bet the big one is waiting there. We finish this together.";
        }

        public string Objective()
        {
            var inv = Player.Inv;
            if (!inv.Has(ItemType.Flashlight)) return "Find a flashlight (guard booth)";
            if (!HasFlag("rescued:greta")) return "Find the missing people. Search the factory.";
            if (!HasFlag("unlocked:0_27_23")) return "Open the offices next to the lobby";
            if (!HasFlag("unlocked:0_31_17")) return "Find the power room code";
            if (!HasFlag("power")) return "Find 2 fuses and restore the power";
            if (!HasFlag("valves_done")) return "Search the furnace room";
            if (!HasFlag("rescued:elsa")) return "Free Elsa from the cage";
            if (!HasFlag("boss_started")) return "Go to the loading dock (" + RescuedCount + "/3 rescued)";
            return "SURVIVE. Use the floodlights!";
        }

        public int RescuedCount { get { int n = 0; foreach (var s in Survivors) if (s.sState == SurvivorState.Rescued && s.Alive) n++; return n; } }

        public void OnSurvivorRescued(Survivor s)
        {
            SetFlag("rescued:" + s.Id);
            var lines = new List<(string, string)>();
            switch (s.Id)
            {
                case "greta":
                    lines.Add(("Greta", "Oh thank god... I've been stuck under this shelf for two days!"));
                    lines.Add(("Nick", "You're Greta? The technician from the news?"));
                    lines.Add(("Greta", "Yes. Here - take this map of the factory, and the office key. The guard gave it to me before he... disappeared."));
                    lines.Add(("Greta", "There's a safe room in the offices. Omar went upstairs to the medical bay, and Elsa ran towards the furnace."));
                    lines.Add(("Bo", "Greta, stay close to us. We're getting everyone out."));
                    Reward(new ItemStack(ItemType.Key, 1, 1));
                    SetFlag("map");
                    Hud.Notify("Got the MAP! Press [M]");
                    break;
                case "omar":
                    lines.Add(("Omar", "Aah... thanks. I thought I was going to bleed out up here."));
                    lines.Add(("Omar", "I'm the night guard. I've still got my pistol - I'll cover you."));
                    lines.Add(("Omar", "Tip: there's a hunting rifle in the locker room, and the director hid an AK-47 in her office."));
                    Reward(new ItemStack(ItemType.PistolAmmo, 12));
                    break;
                case "elsa":
                    lines.Add(("Elsa", "You figured out the valves! I've been in this cage for days..."));
                    lines.Add(("Elsa", "Listen. Unit Zero - the big black one - is waiting in the loading dock. It HATES bright light."));
                    lines.Add(("Elsa", "The floodlights out there can burn it. Turn them on when it's standing in front of them!"));
                    lines.Add(("Elsa", "Here's the loading dock key. And I'm bringing my rifle."));
                    Reward(new ItemStack(ItemType.Key, 1, 3));
                    break;
            }
            Cutscenes.Dialog(lines, s.transform);
        }

        void Reward(ItemStack st)
        {
            if (Player.Inv.Add(st) > 0)
            {
                Pickup.Spawn(st.type, st.count, st.keyId, Player.transform.position + Player.transform.forward, null, true);
                Hud.Notify("Your inventory is full - the item was dropped at your feet.");
            }
        }

        public void OnMonsterKilled(Monster m)
        {
            SetFlag("dead:" + m.Id);
            MonstersKilled++;
            if (m.kind == MonsterKind.Robot && Random.value < 0.45f)
            {
                var t = Random.value < 0.5f ? ItemType.PistolAmmo : ItemType.Battery;
                Pickup.Spawn(t, t == ItemType.PistolAmmo ? 4 : 1, 0, m.transform.position + Vector3.up * 0.1f, null, true);
            }
            if (m.kind == MonsterKind.Chainsaw) Hud.BigTitle("THE CHAINSAW ROBOT IS DEAD", "One less nightmare.");
            if (m == Boss) BossDefeated();
        }

        // ------------------------------------------------------------------ boss
        void StartBossFight()
        {
            SetFlag("boss_started");
            Monster stalker = Monsters.Find(x => x != null && x.kind == MonsterKind.Stalker);
            if (stalker == null) return;
            var bm = Level.Marker("boss");
            stalker.agent.Warp(bm.position);
            stalker.transform.rotation = bm.rotation;
            stalker.SetDormant(false);
            Boss = stalker;
            // everybody who is alive shows up to help
            int i = 0;
            foreach (var c in Companions)
            {
                if (c == null || !c.Alive) continue;
                if (c is Survivor s && s.sState != SurvivorState.Rescued) continue;
                c.Following = true;
                c.agent.Warp(Player.transform.position - Player.transform.forward * (2f + i) + Player.transform.right * (i % 2 == 0 ? 1.5f : -1.5f));
                c.Call();
                i++;
            }
            Cutscenes.BossIntro(stalker);
        }

        void BossDefeated()
        {
            SetFlag("boss_dead");
            int rescued = RescuedCount;
            bool bo = BoRef != null && BoRef.Alive;
            EndingType e;
            if (rescued == 3 && bo && HasFlag("dead:chainsaw")) e = EndingType.Good;
            else if (rescued == 0 && !bo) e = EndingType.Bad;
            else e = EndingType.PrettyGood;
            Cutscenes.Ending(e);
        }

        // ------------------------------------------------------------------ death
        public void PlayerDied(Monster killer)
        {
            if (State != GameState.Playing) return;
            State = GameState.Dead;
            Deaths++;
            var p = Player;
            if (p.IsGrabbed && p.GrabbedBy != null) { p.EndGrab(); }
            Hud.EndStruggle();
            Hud.CancelSkillCheck();
            if (p.IsHidden) p.ExitHide();
            p.Stats.Lives--;
            if (killer != null && killer.kind != MonsterKind.Robot && killer.kind != MonsterKind.Crawler) MonsterSays(killer, "voice_lifeover", "FINALLY YOUR LIFE IS OVER NOW");
            AudioManager.I.SetMusic(MusicMode.None);
            if (p.Stats.Lives <= 0)
            {
                Cutscenes.LostAllLives(killer);
                return;
            }
            StartCoroutine(DeathSequence());
        }

        IEnumerator DeathSequence()
        {
            Hud.FadeOut(1.2f, new Color(0.25f, 0f, 0f));
            yield return new WaitForSecondsRealtime(2f);
            Hud.ShowDeathScreen(Player.Stats.Lives, Respawn);
        }

        void Respawn(List<int> keep)
        {
            var p = Player;
            var kept = new List<ItemStack>();
            var taken = new List<ItemStack>();
            for (int i = 0; i < p.Inv.Slots.Count; i++) (keep.Contains(i) ? kept : taken).Add(p.Inv.Slots[i]);
            p.Inv.Slots = kept;
            if (taken.Count > 0)
            {
                var spots = Level.MarkerList("loot");
                var spot = spots.Count > 0 ? spots[Random.Range(0, spots.Count)].position : Level.Marker("start").position;
                LootSack.Spawn(spot, taken);
                Hud.Notify("The monsters dragged your things to the " + Level.AreaName(spot) + "!", 8f);
            }
            var sp = LastSave != null ? Level.FindSave(LastSave) : null;
            Vector3 pos = sp != null ? sp.SpawnPos : Level.Marker("start").position + Vector3.up * 0.1f;
            p.Teleport(pos, sp != null ? sp.transform.eulerAngles.y : 0f);
            p.Stats.Health = p.Stats.MaxHealth;
            p.Stats.Stress = 0;
            p.Stats.Hunger = Mathf.Max(p.Stats.Hunger, 50f);
            p.Stats.Stamina = 100f;
            foreach (var m in Monsters) if (m != null) m.ResetAfterPlayerDeath(pos);
            foreach (var c in Companions)
            {
                if (c == null || !c.Alive || !c.Following) continue;
                if (c is Survivor s && s.sState != SurvivorState.Rescued) continue;
                c.agent.Warp(pos + Random.insideUnitSphere.normalized * 1.5f);
            }
            if (Robot != null && Robot.Alive) Robot.transform.position = pos;
            State = GameState.Playing;
            Hud.FadeIn(1.5f);
            Hud.BigTitle(p.Stats.Lives + " LIVES LEFT", "You woke up in the " + (sp != null ? sp.AreaName : "yard") + ".");
        }

        // ------------------------------------------------------------------ saving
        public void SaveAt(SavePoint sp)
        {
            LastSave = sp.Id;
            SavesMade++;
            var p = Player;
            var d = new SaveData
            {
                difficulty = (int)Diff.Level,
                savePoint = sp.Id,
                health = p.Stats.Health,
                hunger = p.Stats.Hunger,
                battery = p.Flash.Battery,
                lives = p.Stats.Lives,
                capacity = p.Inv.Capacity,
                slots = new List<ItemStack>(p.Inv.Slots),
                flags = new List<string>(Flags),
                notes = new List<string>(Notes),
                cycleTime = Env.T,
                day = Env.Day,
                boAlive = BoRef != null && BoRef.Alive,
                boFollow = BoRef == null || BoRef.Following,
                boHealth = BoRef != null ? BoRef.health : 100f,
                robotBuilt = HasFlag("robot_built"),
                robotAlive = Robot != null && Robot.Alive,
                robotBattery = Robot != null ? Robot.Battery : 0f,
                playTime = PlayTime,
                deaths = Deaths,
                saves = SavesMade,
            };
            for (int i = 0; i < 5; i++) d.clips.Add(p.Inv.Clip.TryGetValue((WeaponType)i, out var c) ? c : 0);
            foreach (var s in Survivors) d.survivors.Add(new SurvivorSave { id = s.Id, state = (int)(s.Alive ? s.sState : SurvivorState.Dead), health = s.health });
            foreach (var pk in Dropped) if (pk != null) d.dropped.Add(new DroppedSave { type = pk.type, count = pk.count, keyId = pk.keyId, pos = pk.transform.position });
            foreach (var sk in Sacks) if (sk != null) d.dropped.Add(new DroppedSave { sack = true, pos = sk.transform.position, contents = new List<ItemStack>(sk.contents) });
            SaveSystem.Write(d);
            AudioManager.I.PlayAt("save", sp.transform.position + Vector3.up, 1f, 15f);
            Hud.Notify("Game saved. You will wake up here if you die.");
        }

        public void QuitToMenu() => Restart(StartMode.None);
    }
}
