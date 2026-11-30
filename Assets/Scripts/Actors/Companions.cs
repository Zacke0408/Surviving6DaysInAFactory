using UnityEngine;
using UnityEngine.AI;

namespace S6D
{
    /// <summary>Base for Bo and the rescued survivors: follow Nick, fight monsters, can die.</summary>
    public abstract class Companion : Interactable, IDamageable
    {
        public string DisplayName;
        public NavMeshAgent agent;
        public Rig rig;
        public float health = 100f, maxHealth = 100f;
        public bool Alive = true;
        public bool Following = true;
        protected float damage = 20f, range = 2f, rate = 1f;
        protected bool ranged;
        protected string shotSound = "gun_pistol";
        protected float attackCd, thinkT, hurtT, calledT;
        protected Monster fightTarget;
        protected float sideOffset;

        public virtual bool Targetable => Alive && gameObject.activeInHierarchy;
        public bool WantsToMove => agent != null && agent.enabled && agent.hasPath && agent.velocity.sqrMagnitude > 0.05f;
        public bool Called => calledT > 0;

        protected void SetupAgent(Vector3 pos)
        {
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f;
            agent.height = 1.8f;
            agent.speed = 3f;
            agent.angularSpeed = 500f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 1.2f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            if (NavMesh.SamplePosition(pos, out var hit, 4f, NavMesh.AllAreas)) agent.Warp(hit.position);
            var col = gameObject.AddComponent<CapsuleCollider>();
            col.height = 1.8f; col.radius = 0.3f; col.center = new Vector3(0, 0.9f, 0);
            sideOffset = Random.Range(-1.5f, 1.5f);
            Game.I.Companions.Add(this);
        }

        protected virtual void OnDestroy() { if (Game.I != null) Game.I.Companions.Remove(this); }

        protected virtual void Update()
        {
            var g = Game.I;
            if (g == null || !Alive) return;
            if (g.State != GameState.Playing)
            {
                if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
                if (rig != null) rig.speed = 0;
                return;
            }
            if (agent == null || !agent.enabled) return;
            if (agent.isOnNavMesh) agent.isStopped = false;
            float dt = Time.deltaTime;
            rig.speed = agent.velocity.magnitude;
            attackCd -= dt; hurtT -= dt; calledT -= dt;
            if (hurtT < -6f) health = Mathf.Min(maxHealth, health + dt * 2f);
            thinkT -= dt;
            if (thinkT <= 0) { thinkT = 0.25f; Think(); }
            if (fightTarget != null) Fight();
        }

        protected virtual void Think()
        {
            fightTarget = ChooseTarget();
            if (fightTarget != null) return;
            if (Following || Called) FollowPlayer();
            else Idle();
        }

        protected virtual void Idle() { }

        protected virtual bool BraveAgainst(Monster m)
        {
            var g = Game.I;
            if (m.kind == MonsterKind.Robot || m.kind == MonsterKind.Crawler) return true;
            return Called || m.isBoss || g.Player.GrabbedBy == m;
        }

        Monster ChooseTarget()
        {
            var g = Game.I;
            Monster best = null;
            float bestD = 14f;
            foreach (var m in g.Monsters)
            {
                if (m == null || !m.Active) continue;
                float d = (m.transform.position - transform.position).magnitude;
                if (g.Player.GrabbedBy == m && d < 25f) return m;
                if (d < bestD && BraveAgainst(m)) { best = m; bestD = d; }
            }
            return best;
        }

        protected void FollowPlayer()
        {
            var p = Game.I.Player;
            Vector3 behind = p.transform.position - p.transform.forward * 2.2f + p.transform.right * sideOffset;
            float d = (p.transform.position - transform.position).magnitude;
            agent.speed = d > 7f || Called ? 5f : 2.8f;
            if (d > 2.6f) Go(behind);
            else if (agent.hasPath) agent.ResetPath();
            if (d > 45f) CatchUp();
        }

        protected void CatchUp()
        {
            var p = Game.I.Player;
            Vector3 spot = p.transform.position - p.transform.forward * 3f;
            if (NavMesh.SamplePosition(spot, out var hit, 3f, NavMesh.AllAreas)) agent.Warp(hit.position);
        }

        protected bool Go(Vector3 pos)
        {
            if (!agent.isOnNavMesh) return false;
            return NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas) && agent.SetDestination(hit.position);
        }

        void Fight()
        {
            if (!fightTarget.Active) { fightTarget = null; return; }
            Vector3 to = fightTarget.transform.position - transform.position;
            float d = to.magnitude;
            agent.speed = 4.5f;
            if (ranged)
            {
                if (d > 9f) Go(fightTarget.transform.position);
                else if (agent.hasPath) agent.ResetPath();
                FaceTo(to);
                if (attackCd <= 0 && d < 20f)
                {
                    attackCd = rate;
                    rig.Attack();
                    AudioManager.I.PlayAt(shotSound, transform.position + Vector3.up * 1.4f, 0.9f, 60f, Random.Range(0.95f, 1.05f));
                    NoiseSystem.Emit(transform.position, 25f, 0.9f, false);
                    if (Random.value < 0.8f) fightTarget.TakeDamage(damage, fightTarget.HeadPos, this);
                }
            }
            else
            {
                if (d > range * 0.8f) Go(fightTarget.transform.position);
                FaceTo(to);
                if (attackCd <= 0 && d < range)
                {
                    attackCd = rate;
                    rig.Attack();
                    AudioManager.I.PlayAt("hit_metal", fightTarget.HeadPos, 0.9f, 20f);
                    fightTarget.TakeDamage(damage, fightTarget.HeadPos, this);
                    if (Game.I.Player.GrabbedBy == fightTarget) Game.I.Hud.HelpStruggle(0.35f);
                }
            }
        }

        void FaceTo(Vector3 to)
        {
            to.y = 0;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
        }

        public virtual void TakeDamage(float amount, Vector3 point, object source)
        {
            if (!Alive || source is Player) return;
            health -= amount;
            hurtT = 0;
            AudioManager.I.PlayAt("hurt", transform.position + Vector3.up * 1.5f, 0.9f, 25f, 1.1f);
            if (health <= 0) Die();
            else OnHurt(source as Monster);
        }

        protected virtual void OnHurt(Monster m) { }

        public void Die()
        {
            if (!Alive) return;
            Alive = false;
            rig.pose = RigPose.Dead;
            rig.speed = 0;
            if (agent.enabled) agent.enabled = false;
            OnDied();
        }

        protected abstract void OnDied();

        public void Call()
        {
            calledT = 25f;
            Following = true;
        }
    }

    // ======================================================================= BO
    public class Bo : Companion
    {
        float exploreT, findT = 90f, radioT;
        ItemStack carried;
        bool warnedDanger;

        public static Bo Spawn(Vector3 pos)
        {
            var go = new GameObject("Bo");
            go.transform.position = pos;
            var b = go.AddComponent<Bo>();
            b.DisplayName = "Bo";
            b.rig = Characters.Bo(go.transform);
            b.SetupAgent(pos);
            b.damage = 25f; b.range = 2.1f; b.rate = 0.9f;
            return b;
        }

        public override string Prompt
        {
            get
            {
                if (!Alive) return "Bo...";
                var g = Game.I;
                if (!g.HasFlag("robot_built") && g.Player.Inv.Count(ItemType.RobotPart) >= 3) return "Give Bo the 3 robot parts";
                if (carried.count > 0) return "Talk to Bo (he found something)";
                return "Talk to Bo";
            }
        }

        public override void Interact()
        {
            if (!Alive) return;
            var g = Game.I;
            if (!g.HasFlag("robot_built") && g.Player.Inv.Count(ItemType.RobotPart) >= 3)
            {
                g.Player.Inv.Remove(ItemType.RobotPart, 3);
                g.BuildRobotFriend(this);
                return;
            }
            if (carried.count > 0)
            {
                int left = g.Player.Inv.Add(carried);
                if (left < carried.count)
                {
                    g.Hud.Subtitle("Bo", "Here, I found " + Items.Name(carried.type) + (carried.count > 1 ? " x" + carried.count : "") + " while I was looking around.", 4f);
                    carried.count = left;
                    if (left == 0) carried = ItemStack.Empty;
                    AudioManager.I.Play2D("pickup", 0.6f);
                }
                else g.Hud.Subtitle("Bo", "I've got something for you, but your pockets are full!", 3f);
                return;
            }
            g.Hud.Subtitle("Bo", g.BoHint(), 5f);
        }

        public void ToggleMode()
        {
            if (!Alive) return;
            Following = !Following;
            AudioManager.I.Play2D("radio", 0.5f);
            if (Following) Game.I.Hud.Subtitle("Nick", "Bo, we do this together. Stay with me.", 3f);
            if (Following) Game.I.Hud.Subtitle("Bo", "Okay, okay. We stick together.", 3f);
            else
            {
                Game.I.Hud.Subtitle("Nick", "Bo, look around on your own. Be careful.", 3f);
                Game.I.Hud.Subtitle("Bo", "I'll check the other rooms. Call me on the walkie [T] if you need me!", 4f);
            }
        }

        public void Walkie()
        {
            if (!Alive) { AudioManager.I.Play2D("radio", 0.6f, 0.6f); Game.I.Hud.Subtitle("Radio", "*static*", 2f); return; }
            Call();
            AudioManager.I.Play2D("radio", 0.6f);
            float d = (Game.I.Player.transform.position - transform.position).magnitude;
            Game.I.Hud.Subtitle("Nick", "Bo! I need you!", 2f);
            Game.I.Hud.Subtitle("Bo", d > 15f ? "Hang on Nick, I'm coming!" : "I'm right here! I'll smash it!", 3f);
        }

        protected override void Idle()
        {
            // exploring on his own
            exploreT -= 0.25f;
            if (exploreT <= 0 || (!agent.hasPath && !agent.pathPending))
            {
                exploreT = Random.Range(15f, 30f);
                string[] areas = { "Assembly Hall", "Storage", "Workshop", "Lobby", "Guard Room", "Front Yard", "Medical Bay", "Offices" };
                var p = Game.I.Level.RandomPointIn(areas[Random.Range(0, areas.Length)]);
                agent.speed = 2.6f;
                Go(p);
            }
            findT -= 0.25f;
            if (findT <= 0 && carried.count == 0)
            {
                findT = Random.Range(80f, 140f);
                var types = new[] { ItemType.Battery, ItemType.PistolAmmo, ItemType.Food, ItemType.Healthkit };
                var t = types[Random.Range(0, types.Length)];
                carried = new ItemStack(t, t == ItemType.PistolAmmo ? 6 : 1);
                AudioManager.I.Play2D("radio", 0.5f);
                Game.I.Hud.Subtitle("Bo (radio)", "Nick, I found " + Items.Name(t) + " in the " + Game.I.Level.AreaName(transform.position) + "! Come get it, or call me.", 5f);
            }
        }

        protected override void Update()
        {
            base.Update();
            radioT -= Time.deltaTime;
        }

        protected override void OnHurt(Monster m)
        {
            if (radioT > 0) return;
            radioT = 12f;
            float d = (Game.I.Player.transform.position - transform.position).magnitude;
            if (d > 12f)
            {
                AudioManager.I.Play2D("radio", 0.7f);
                Game.I.Hud.Subtitle("Bo (radio)", "NICK! HELP! Something's got me in the " + Game.I.Level.AreaName(transform.position) + "!", 4f);
            }
            else Game.I.Hud.Subtitle("Bo", "ARGH! Get off me!", 2f);
            if (!warnedDanger && !Following) { warnedDanger = true; Game.I.Hud.Notify("Bo is in danger! [T] calls him to you."); }
        }

        protected override void OnDied()
        {
            var g = Game.I;
            g.SetFlag("bo_dead");
            AudioManager.I.Play2D("radio", 0.8f, 0.7f);
            g.Hud.Subtitle("Bo", "Nick... I'm sorry... run...", 4f);
            g.Hud.BigTitle("BO IS DEAD", "You have to do this alone now.");
            g.Player.Stats.AddStress(40f);
        }
    }

    // ======================================================================= SURVIVORS
    public enum SurvivorState { Trapped = 0, Rescued = 1, Dead = 2 }

    public class Survivor : Companion
    {
        public string Id;
        public SurvivorState sState;
        Transform debris;
        float holdT;

        public static Survivor Spawn(string id, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("Survivor_" + id);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var s = go.AddComponent<Survivor>();
            s.Id = id;
            switch (id)
            {
                case "greta":
                    s.DisplayName = "Greta"; s.rig = Characters.Greta(go.transform);
                    s.damage = 22f; s.range = 2.1f; s.rate = 1.1f;
                    s.debris = AssetLib.Block(go.transform, new Vector3(0, 0.4f, 0.6f), new Vector3(2.6f, 0.3f, 0.8f), AssetLib.Surface("Metal", new Color(0.4f, 0.4f, 0.38f), 0.3f, 0.6f), false, "FallenShelf").transform;
                    s.debris.localRotation = Quaternion.Euler(0, 20f, 12f);
                    break;
                case "omar":
                    s.DisplayName = "Omar"; s.rig = Characters.Omar(go.transform);
                    s.ranged = true; s.damage = 30f; s.rate = 1.0f; s.shotSound = "gun_pistol";
                    break;
                default:
                    s.DisplayName = "Elsa"; s.rig = Characters.Elsa(go.transform);
                    s.ranged = true; s.damage = 70f; s.rate = 2.0f; s.shotSound = "gun_rifle";
                    break;
            }
            s.SetupAgent(pos);
            s.rig.pose = RigPose.Sit;
            return s;
        }

        public override bool Targetable => base.Targetable && sState == SurvivorState.Rescued;

        public void ApplyState(SurvivorState st, float hp)
        {
            sState = st;
            health = hp;
            if (st == SurvivorState.Dead) { Alive = false; rig.pose = RigPose.Dead; agent.enabled = false; }
            if (st == SurvivorState.Rescued)
            {
                rig.pose = RigPose.Normal;
                if (debris != null) Destroy(debris.gameObject);
                Following = true;
            }
        }

        protected override void Update()
        {
            if (sState == SurvivorState.Trapped)
            {
                if (rig != null) rig.speed = 0;
                if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
                if (Id == "greta" && Game.I != null && Game.I.Player.Focus == this && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.eKey.isPressed && !GretaHasBo())
                {
                    holdT += Time.deltaTime;
                    if (Random.value < Time.deltaTime * 3f) { AudioManager.I.PlayAt("hit_metal", transform.position, 0.8f, 30f, 0.6f); NoiseSystem.Emit(transform.position, 15f, 0.5f, true); }
                    if (holdT > 4f) Rescue();
                }
                else holdT = Mathf.Max(0, holdT - Time.deltaTime);
                return;
            }
            base.Update();
        }

        bool GretaHasBo()
        {
            var bo = Game.I.BoRef;
            return bo != null && bo.Alive && (bo.transform.position - transform.position).magnitude < 9f;
        }

        public override string Prompt
        {
            get
            {
                if (sState == SurvivorState.Dead || !Alive) return DisplayName + " is dead";
                if (sState == SurvivorState.Rescued) return Following ? "Tell " + DisplayName + " to wait here" : "Ask " + DisplayName + " to follow you";
                switch (Id)
                {
                    case "greta": return GretaHasBo() ? "Lift the shelf off Greta (with Bo)" : "Lift the shelf (HOLD E - loud!)  " + (holdT > 0 ? Mathf.RoundToInt(holdT / 4f * 100f) + "%" : "");
                    case "omar": return Game.I.Player.Inv.Has(ItemType.Healthkit) ? "Use a Healthkit on Omar" : "Omar is badly hurt - he needs a Healthkit";
                    default: return Game.I.HasFlag("valves_done") ? "Help Elsa out of the cage" : "Elsa is locked in the cage";
                }
            }
        }

        public override void Interact()
        {
            var g = Game.I;
            if (!Alive) return;
            if (sState == SurvivorState.Rescued)
            {
                Following = !Following;
                g.Hud.Subtitle(DisplayName, Following ? "Right behind you." : "I'll wait here. Don't forget me!", 3f);
                return;
            }
            switch (Id)
            {
                case "greta":
                    if (GretaHasBo()) { g.Hud.Subtitle("Bo", "On three... ONE, TWO, THREE!", 2f); Rescue(); }
                    else if (holdT <= 0) g.Hud.Subtitle("Greta", "It's too heavy for one person! Get your friend - or keep pulling, but it's loud!", 4f);
                    break;
                case "omar":
                    if (g.Player.Inv.Remove(ItemType.Healthkit, 1)) Rescue();
                    else g.Hud.Subtitle("Omar", "I'm bleeding... I need a healthkit... please...", 3f);
                    break;
                default:
                    if (g.HasFlag("valves_done")) Rescue();
                    else g.Hud.Subtitle("Elsa", "The cage only opens when the furnace valves are turned in the right order! Read Lars' checklist!", 4f);
                    break;
            }
        }

        void Rescue()
        {
            if (sState != SurvivorState.Trapped) return;
            sState = SurvivorState.Rescued;
            rig.pose = RigPose.Normal;
            if (debris != null) Destroy(debris.gameObject);
            Following = true;
            Game.I.OnSurvivorRescued(this);
        }

        protected override void OnDied()
        {
            sState = SurvivorState.Dead;
            Game.I.Hud.BigTitle(DisplayName.ToUpper() + " DIED", "You couldn't save " + DisplayName + ".");
            Game.I.Player.Stats.AddStress(30f);
        }
    }

    // ======================================================================= ROBOT FRIEND (built by Bo)
    public class RobotFriend : Interactable
    {
        public float Battery = 100f;
        public bool Alive = true;
        NavMeshAgent agent;
        Light lamp, antenna;
        float zapCd, beepT, blinkT;
        Transform body;

        public static RobotFriend Spawn(Vector3 pos, float battery)
        {
            var go = new GameObject("RobotFriend");
            go.transform.position = pos;
            var r = go.AddComponent<RobotFriend>();
            r.Battery = battery;
            r.body = new GameObject("Body").transform;
            r.body.SetParent(go.transform, false);
            var model = AssetLib.TryModel("RobotFriend", r.body, 0.7f);
            if (model == null)
            {
                var rust = AssetLib.Surface("Rust", new Color(0.9f, 0.85f, 0.8f), 0.3f, 0.5f);
                AssetLib.Block(r.body, new Vector3(0, 0.3f, 0), new Vector3(0.4f, 0.3f, 0.35f), rust, false, "Chassis");
                AssetLib.Block(r.body, new Vector3(0, 0.55f, 0.02f), new Vector3(0.3f, 0.22f, 0.25f), AssetLib.Surface("Metal", new Color(0.7f, 0.7f, 0.72f), 0.4f, 0.6f), false, "Head");
                AssetLib.Ball(r.body, new Vector3(0, 0.56f, 0.15f), 0.12f, AssetLib.Emissive(new Color(0.2f, 0.9f, 1f), 4f), "Eye");
                AssetLib.Block(r.body, new Vector3(0.08f, 0.75f, 0), new Vector3(0.015f, 0.2f, 0.015f), rust, false, "Antenna");
                foreach (var x in new[] { -0.23f, 0.23f }) foreach (var z in new[] { -0.12f, 0.12f })
                    AssetLib.Cyl(r.body, new Vector3(x, 0.1f, z), 0.18f, 0.06f, AssetLib.Solid(new Color(0.1f, 0.1f, 0.1f))).transform.localRotation = Quaternion.Euler(0, 0, 90);
            }
            var lg = new GameObject("Lamp");
            lg.transform.SetParent(r.body, false);
            lg.transform.localPosition = new Vector3(0, 0.6f, 0.25f);
            r.lamp = lg.AddComponent<Light>();
            r.lamp.type = LightType.Spot; r.lamp.range = 10f; r.lamp.spotAngle = 80f; r.lamp.intensity = 3f; r.lamp.color = new Color(0.7f, 0.95f, 1f);
            r.lamp.shadows = LightShadows.None;
            var ag = new GameObject("Blink");
            ag.transform.SetParent(r.body, false);
            ag.transform.localPosition = new Vector3(0.08f, 0.88f, 0);
            r.antenna = ag.AddComponent<Light>();
            r.antenna.type = LightType.Point; r.antenna.range = 1.5f; r.antenna.color = Color.red; r.antenna.intensity = 1f;
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.4f, 0); col.size = new Vector3(0.5f, 0.8f, 0.5f);
            go.layer = 2;
            r.agent = go.AddComponent<NavMeshAgent>();
            r.agent.radius = 0.25f; r.agent.height = 0.8f; r.agent.speed = 4f; r.agent.stoppingDistance = 1.3f;
            if (NavMesh.SamplePosition(pos, out var hit, 3f, NavMesh.AllAreas)) r.agent.Warp(hit.position);
            return r;
        }

        void Update()
        {
            var g = Game.I;
            if (g == null || !Alive) return;
            if (g.State != GameState.Playing) { if (agent.isOnNavMesh) agent.isStopped = true; return; }
            if (agent.isOnNavMesh) agent.isStopped = false;
            float dt = Time.deltaTime;
            Battery -= dt * 100f / 300f;
            blinkT += dt;
            antenna.enabled = Mathf.Repeat(blinkT, Battery < 20f ? 0.4f : 1.2f) < 0.15f;
            lamp.intensity = Battery < 10f ? (Random.value > 0.3f ? 2f : 0f) : 3f;
            if (Battery < 20f)
            {
                beepT -= dt;
                if (beepT <= 0) { beepT = 8f; AudioManager.I.PlayAt("robot_beep", transform.position, 0.8f, 20f, 1.4f); g.Hud.Notify("The robot's battery is low! Give it a battery [E]."); }
            }
            if (Battery <= 0) { Die(); return; }

            var p = g.Player.transform;
            float d = (p.position - transform.position).magnitude;
            if (d > 2f && agent.isOnNavMesh && NavMesh.SamplePosition(p.position - p.forward * 1.5f + p.right * 0.8f, out var hit, 2f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
            agent.speed = d > 6f ? 5f : 3f;
            if (d > 40f && NavMesh.SamplePosition(p.position - p.forward * 2f, out var h2, 3f, NavMesh.AllAreas)) agent.Warp(h2.position);
            body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(Time.time * 12f)) * 0.02f * Mathf.Clamp01(agent.velocity.magnitude), 0);

            zapCd -= dt;
            if (zapCd <= 0)
            {
                foreach (var m in g.Monsters)
                {
                    if (m == null || !m.Active || (m.kind != MonsterKind.Robot && m.kind != MonsterKind.Crawler)) continue;
                    if ((m.transform.position - transform.position).magnitude > 6f) continue;
                    zapCd = 1f;
                    Battery -= 2f;
                    m.TakeDamage(15f, m.HeadPos, this);
                    AudioManager.I.PlayAt("zap", transform.position + Vector3.up * 0.6f, 1f, 20f);
                    break;
                }
            }
        }

        public override string Prompt => !Alive ? "" : Game.I.Player.Inv.Has(ItemType.Battery) ? "Give the robot a battery (" + Mathf.RoundToInt(Battery) + "%)" : "Robot friend - battery " + Mathf.RoundToInt(Battery) + "%";

        public override void Interact()
        {
            if (!Alive) return;
            if (Game.I.Player.Inv.Remove(ItemType.Battery, 1))
            {
                Battery = 100f;
                AudioManager.I.PlayAt("robot_beep", transform.position, 1f, 15f);
                Game.I.Hud.Notify("Robot recharged!");
            }
            else AudioManager.I.PlayAt("robot_beep", transform.position, 0.6f, 15f, 0.8f);
        }

        void Die()
        {
            Alive = false;
            Battery = 0;
            lamp.enabled = antenna.enabled = false;
            agent.enabled = false;
            body.localRotation = Quaternion.Euler(0, 0, 25f);
            AudioManager.I.PlayAt("zap", transform.position, 1f, 20f, 0.5f);
            Game.I.SetFlag("robot_dead");
            Game.I.Hud.BigTitle("YOUR ROBOT FRIEND DIED", "Its battery ran out.");
        }
    }
}
