using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace S6D
{
    public enum MState { Patrol, Investigate, Chase, Search, Flee, Stunned, Rest, Grab, CheckHide, Dormant, Dead, Leap }

    /// <summary>
    /// All monsters share this AI: patrol, hear noises, see the player, chase, search, grab, flee.
    /// Kind-specific rules (from the design):
    ///  Robot    - weak, dies after ~2 pistol shots, sometimes gets scared and runs.
    ///  Stalker  - black, red eyes, hears VERY well, hates light and loud sounds, runs fast but not for long. Becomes the boss.
    ///  Chainsaw - very dangerous, slow walker, runs fairly fast but must rest after running; the saw doesn't always work.
    ///  Crawler  - small, super fast, uses the vents, laughs, flees from stomping/loud sounds.
    /// </summary>
    public class Monster : MonoBehaviour, IDamageable
    {
        public MonsterKind kind;
        public string Id;
        public bool nightOnly, isBoss;
        public NavMeshAgent agent;
        public Rig rig;
        public float health, maxHealth;
        public MState state = MState.Patrol;
        public List<string> territory = new List<string>();
        public Vector3 home;

        float walk, run, sight, fov, hearing, staminaMax, grabDmg, hitDmg;
        bool canGrab, restsAfterRun;
        float holdT;
        /// <summary>Stand still for a moment (e.g. while banging on a door).</summary>
        public void HoldFor(float t) { holdT = Mathf.Max(holdT, t); if (agent.enabled && agent.isOnNavMesh) agent.velocity = Vector3.zero; }

        float stamina, stateT, perceiveT, anger, litT, lostT, attackCd, stepAcc, idleT, boostT, leapCd, sawT, searchT, repathT;
        bool sawWorking = true, sawHide, exhaustedWalk;
        Vector3 lastKnown, leapFrom, leapTo, fleeFrom;
        float leapT;
        Transform target;
        Companion targetComp;
        HidingSpot suspect;
        AudioSource loopSrc;
        MState afterStun = MState.Flee;
        CapsuleCollider col;

        public bool Active => state != MState.Dead && state != MState.Dormant && gameObject.activeInHierarchy;
        public bool WantsToMove => state == MState.Patrol || state == MState.Investigate || state == MState.Chase || state == MState.Search || state == MState.CheckHide || state == MState.Flee;
        public Vector3 HeadPos => transform.position + Vector3.up * (rig != null ? rig.height * 0.9f : 1.6f);
        public bool ChasingPlayer => state == MState.Chase && targetComp == null;
        public bool JustSawPlayer => state == MState.Chase && targetComp == null && lostT < 0.6f;
        public float Anger => anger;

        // ------------------------------------------------------------------ creation
        public static Monster Spawn(MonsterKind kind, Vector3 pos, string id, bool nightOnly, int variant = 0)
        {
            var go = new GameObject(kind + "_" + id);
            go.transform.position = pos;
            var m = go.AddComponent<Monster>();
            m.kind = kind; m.Id = id; m.nightOnly = nightOnly; m.home = pos;
            m.Configure();
            switch (kind)
            {
                case MonsterKind.Robot: m.rig = Characters.Robot(go.transform, variant); break;
                case MonsterKind.Stalker: m.rig = Characters.Stalker(go.transform); break;
                case MonsterKind.Chainsaw: m.rig = Characters.Chainsaw(go.transform); break;
                case MonsterKind.Crawler: m.rig = Characters.Crawler(go.transform); break;
            }
            m.col = go.AddComponent<CapsuleCollider>();
            m.col.height = m.rig.height;
            m.col.center = new Vector3(0, m.rig.height * 0.5f, 0);
            m.col.radius = kind == MonsterKind.Chainsaw ? 0.5f : kind == MonsterKind.Crawler ? 0.35f : 0.4f;

            m.agent = go.AddComponent<NavMeshAgent>();
            if (kind == MonsterKind.Crawler && Game.I.Level.CrawlerAgentType != 0) m.agent.agentTypeID = Game.I.Level.CrawlerAgentType;
            m.agent.radius = kind == MonsterKind.Crawler ? 0.3f : 0.45f;
            m.agent.height = kind == MonsterKind.Crawler ? 0.8f : m.rig.height;
            m.agent.angularSpeed = 420f;
            m.agent.acceleration = 18f;
            m.agent.stoppingDistance = 0.4f;
            m.agent.autoBraking = false;
            m.agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            if (NavMesh.SamplePosition(pos, out var hit, 4f, new NavMeshQueryFilter { agentTypeID = m.agent.agentTypeID, areaMask = NavMesh.AllAreas }))
                m.agent.Warp(hit.position);

            if (kind == MonsterKind.Chainsaw) m.loopSrc = AudioManager.Loop3D(go, "chainsaw", 0.55f, 35f, 3f);
            if (kind == MonsterKind.Stalker) m.loopSrc = AudioManager.Loop3D(go, "monster_breath", 0.4f, 14f, 1.5f);
            NoiseSystem.OnNoise += m.OnNoise;
            return m;
        }

        void OnDestroy() { NoiseSystem.OnNoise -= OnNoise; }

        void Configure()
        {
            float sp = Diff.MonsterSpeed;
            switch (kind)
            {
                case MonsterKind.Robot:
                    walk = 1.3f; run = 3.1f; sight = 14f; fov = 120f; hearing = 0.8f; staminaMax = 99f; maxHealth = 100f; hitDmg = 10f; canGrab = false;
                    territory.AddRange(new[] { "Assembly Hall" });
                    break;
                case MonsterKind.Stalker:
                    walk = 1.5f; run = 6.0f; sight = 22f; fov = 110f; hearing = 2.0f; staminaMax = 6f; maxHealth = 400f; grabDmg = 45f; canGrab = true;
                    territory.AddRange(new[] { "Assembly Hall", "Lobby", "Storage", "Workshop", "Offices", "Guard Room", "Power Room", "Front Yard" });
                    break;
                case MonsterKind.Chainsaw:
                    walk = 1.2f; run = 5.0f; sight = 16f; fov = 100f; hearing = 1.0f; staminaMax = 5f; maxHealth = 700f; grabDmg = 65f; canGrab = true; restsAfterRun = true;
                    territory.AddRange(new[] { "Control Room", "Catwalk", "Director's Office", "Furnace Room", "Locker Room" });
                    break;
                case MonsterKind.Crawler:
                    walk = 2.0f; run = 7.5f; sight = 12f; fov = 140f; hearing = 1.3f; staminaMax = 99f; maxHealth = 80f; grabDmg = 15f; canGrab = true;
                    territory.AddRange(new[] { "Storage", "Ventilation", "Workshop", "Assembly Hall", "Medical Bay" });
                    break;
            }
            walk *= sp; run *= sp;
            health = maxHealth;
            stamina = staminaMax;
        }

        public void MakeBoss()
        {
            isBoss = true;
            maxHealth = health = Diff.BossHealth;
            walk = 2.0f * Diff.MonsterSpeed;
            run = 6.5f * Diff.MonsterSpeed;
            staminaMax = stamina = 8f;
            grabDmg = 50f;
            sight = 60f;
            fov = 360f;
            anger = 2f;
            transform.localScale = Vector3.one * 1.3f;
            territory.Clear();
            territory.Add("Loading Dock");
            leapCd = 6f;
            if (rig.eyeLight != null) { rig.eyeLight.range = 4f; rig.eyeLight.intensity = 3f; }
        }

        // ------------------------------------------------------------------ main loop
        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            if (g.State != GameState.Playing)
            {
                if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
                rig.speed = 0;
                if (loopSrc != null) loopSrc.volume = Mathf.MoveTowards(loopSrc.volume, 0, Time.unscaledDeltaTime);
                return;
            }
            float dt = Time.deltaTime;
            holdT -= dt;
            if (agent.enabled && agent.isOnNavMesh) agent.isStopped = holdT > 0;
            if (state == MState.Dead) return;

            attackCd -= dt; boostT -= dt; leapCd -= dt; repathT -= dt;
            litT = Mathf.MoveTowards(litT, 0, dt);
            anger = Mathf.Clamp(anger + (state == MState.Chase ? 0.12f : -0.05f) * dt, isBoss ? 1.5f : 0f, 2f);

            float speed = agent.enabled ? agent.velocity.magnitude : 0f;
            rig.speed = state == MState.Leap ? 0 : speed;
            if (kind == MonsterKind.Crawler)
            {
                // the little one goes flat on all fours inside the ventilation shafts
                var reg = g.Level.RegionAt(transform.position);
                rig.inVent = reg != null && reg.vent;
            }
            Sounds(dt, speed);

            perceiveT -= dt;
            if (perceiveT <= 0) { perceiveT = 0.15f; Perceive(); }

            stateT -= dt;
            switch (state)
            {
                case MState.Dormant: break;
                case MState.Patrol: Patrol(); break;
                case MState.Investigate: Investigate(); break;
                case MState.Chase: Chase(dt); break;
                case MState.Search: Search(); break;
                case MState.Flee: if (stateT <= 0) ToPatrol(); break;
                case MState.Stunned:
                    rig.stunned = true;
                    if (stateT <= 0)
                    {
                        rig.stunned = false;
                        if (afterStun == MState.Flee) StartFlee(fleeFrom, isBoss ? 2f : 4f);
                        else if (afterStun == MState.Chase && target != null) SetState(MState.Chase);
                        else SetState(MState.Search, 10f);
                    }
                    break;
                case MState.Rest:
                    if (stateT <= 0) { stamina = staminaMax; SetState(target != null ? MState.Chase : MState.Search, 10f); }
                    break;
                case MState.Grab:
                    FacePlayer();
                    break;
                case MState.CheckHide: CheckHide(); break;
                case MState.Leap: Leap(dt); break;
            }
        }

        void SetState(MState s, float t = 0f)
        {
            state = s;
            stateT = t;
            rig.grabbing = s == MState.Grab;
            rig.chasing = s == MState.Chase || s == MState.Leap;
            if (s != MState.Stunned) rig.stunned = false;
            if (!agent.enabled || !agent.isOnNavMesh) return;
            agent.speed = s == MState.Chase || s == MState.Flee ? run : s == MState.Investigate || s == MState.CheckHide ? walk * 1.5f : walk;
            if (s == MState.Stunned || s == MState.Rest || s == MState.Grab || s == MState.Dormant) agent.ResetPath();
        }

        void ToPatrol() { target = null; targetComp = null; SetState(MState.Patrol); }

        bool Go(Vector3 p)
        {
            if (!agent.enabled || !agent.isOnNavMesh) return false;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas };
            if (NavMesh.SamplePosition(p, out var hit, 3f, filter)) return agent.SetDestination(hit.position);
            return false;
        }

        bool Arrived => agent.enabled && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance < 1.0f;

        // ------------------------------------------------------------------ perception
        void Perceive()
        {
            if (state == MState.Dormant || state == MState.Stunned || state == MState.Grab || state == MState.Leap || state == MState.Flee) return;
            var g = Game.I;
            var p = g.Player;
            Transform best = null;
            Companion bestComp = null;
            float bestD = 999f;
            if (!p.IsHidden && !g.InSafeZone(p.transform.position) && CanSee(p.transform.position + Vector3.up * (p.Crouching ? 0.9f : 1.5f), p.Visibility))
            {
                best = p.transform;
                bestD = (p.transform.position - transform.position).magnitude;
            }
            foreach (var c in g.Companions)
            {
                if (c == null || !c.Alive || !c.Targetable) continue;
                float d = (c.transform.position - transform.position).magnitude;
                if (d < bestD - 3f && d < sight * 0.7f && CanSee(c.transform.position + Vector3.up * 1.4f, 0.8f)) { best = c.transform; bestComp = c; bestD = d; }
            }
            if (best != null)
            {
                lastKnown = best.position;
                lostT = 0;
                if (state != MState.Chase || target != best)
                {
                    target = best;
                    targetComp = bestComp;
                    StartChase(bestComp == null);
                }
            }
            else if (state == MState.Chase && targetComp == null && p.IsHidden && sawHide && suspect != null)
            {
                SetState(MState.CheckHide);
            }
        }

        bool CanSee(Vector3 point, float vis)
        {
            Vector3 eye = HeadPos;
            Vector3 to = point - eye;
            float d = to.magnitude;
            float range = sight * Mathf.Clamp(vis, 0.15f, 1.2f);
            if (Game.I.Env.IsDay && Game.I.Level.IsOutdoor(point)) range *= 1.3f;
            if (d > range) return false;
            if (d > 2.2f && Vector3.Angle(transform.forward, to) > fov * 0.5f) return false;
            var hits = Physics.RaycastAll(eye, to / d, d, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.gameObject.layer == 2) continue;
                if (h.collider.GetComponentInParent<Monster>() != null) continue;
                if (h.collider.GetComponentInParent<Player>() != null || h.collider.GetComponentInParent<Companion>() != null) continue;
                if (h.distance < d - 0.3f) return false;
            }
            return true;
        }

        void OnNoise(NoiseSystem.NoiseEvent e)
        {
            if (this == null || !Active || state == MState.Grab || state == MState.Leap) return;
            float d = (e.pos - transform.position).magnitude;
            if (d > e.radius * hearing * Diff.Hearing) return;

            if (kind == MonsterKind.Crawler && e.loudness >= 0.6f && d < 11f)
            {
                AudioManager.I.PlayAt("laugh", HeadPos, 1f, 30f, 1.3f);
                StartFlee(e.pos, 8f);
                return;
            }
            if (kind == MonsterKind.Stalker && e.loudness >= 0.9f && d < 9f && state != MState.Stunned)
            {
                AudioManager.I.PlayAt("roar", HeadPos, 1f, 50f, 1.2f);
                fleeFrom = e.pos;
                if (isBoss) { afterStun = MState.Chase; SetState(MState.Stunned, 0.7f); }
                else { afterStun = MState.Flee; SetState(MState.Stunned, 1.4f); }
                return;
            }
            if (state == MState.Stunned || state == MState.Rest || state == MState.Flee) return;
            if (state == MState.Chase)
            {
                if (e.fromPlayer && targetComp == null) { lastKnown = e.pos; lostT = 0; }
                return;
            }
            if (state == MState.Dormant) return;
            lastKnown = e.pos;
            SetState(MState.Investigate, 15f);
            Go(e.pos);
            if (kind == MonsterKind.Stalker && Random.value < 0.4f) AudioManager.I.PlayAt("growl", HeadPos, 0.8f, 30f);
        }

        // ------------------------------------------------------------------ states
        void Patrol()
        {
            if (agent.enabled && agent.isOnNavMesh && (Arrived || !agent.hasPath || agent.pathStatus == NavMeshPathStatus.PathInvalid) && stateT <= 0)
            {
                if (Random.value < 0.3f) { agent.ResetPath(); stateT = Random.Range(2f, 5f); return; }
                string area = territory.Count > 0 ? territory[Random.Range(0, territory.Count)] : null;
                if (area == "Front Yard" && Game.I.Env.IsDay) area = "Assembly Hall";
                Vector3 p = area != null ? Game.I.Level.RandomPointIn(area) : home;
                if (p == Vector3.zero) p = home;
                Go(p);
                stateT = 1f;
            }
        }

        void Investigate()
        {
            if (Arrived && stateT > 4f) stateT = 4f;
            if (stateT <= 0) { searchT = 8f; SetState(MState.Search, 8f); }
        }

        void Search()
        {
            if (Arrived || !agent.hasPath)
            {
                var p = Game.I.Player;
                // check a hiding spot nearby every now and then
                if (p.IsHidden && Random.value < 0.18f)
                {
                    var spot = p.Hide;
                    if ((spot.transform.position - transform.position).magnitude < 7f) { suspect = spot; SetState(MState.CheckHide); return; }
                }
                Vector3 r = lastKnown + new Vector3(Random.Range(-8f, 8f), 0, Random.Range(-8f, 8f));
                Go(r);
            }
            if (stateT <= 0) ToPatrol();
        }

        void StartChase(bool player)
        {
            bool wasChasing = state == MState.Chase;
            SetState(MState.Chase);
            sawHide = false;
            if (!player || wasChasing) return;
            var g = Game.I;
            switch (kind)
            {
                case MonsterKind.Robot:
                    AudioManager.I.PlayAt("robot_beep", HeadPos, 1f, 25f, 0.7f);
                    break;
                case MonsterKind.Crawler:
                    AudioManager.I.PlayAt("laugh", HeadPos, 1f, 35f);
                    g.TryJumpscare(kind);
                    break;
                default:
                    g.MonsterSays(this, "voice_iseeyou", "I SEE YOU");
                    g.TryJumpscare(kind);
                    break;
            }
        }

        void Chase(float dt)
        {
            var g = Game.I;
            var p = g.Player;
            if (targetComp != null && (!targetComp.Alive || !targetComp.Targetable)) { ToPatrol(); return; }
            if (targetComp == null && g.InSafeZone(p.transform.position))
            {
                AudioManager.I.PlayAt("growl", HeadPos, 0.8f, 30f);
                lastKnown = transform.position;
                SetState(MState.Search, 6f);
                return;
            }
            bool targetVisible = lostT < 0.3f;
            lostT += dt;
            float giveUp = kind == MonsterKind.Stalker ? 7f : 4.5f;
            if (isBoss) giveUp = 999f;
            if (lostT > giveUp && !(targetComp == null && p.IsHidden && sawHide))
            {
                searchT = 14f;
                SetState(MState.Search, 14f);
                return;
            }
            if (isBoss) lastKnown = p.transform.position;

            // running costs stamina
            bool canRun = stamina > 0f && !exhaustedWalk;
            if (canRun) stamina -= dt;
            else stamina = Mathf.Min(staminaMax, stamina + dt * 1.5f);
            if (stamina <= 0f && !exhaustedWalk)
            {
                if (restsAfterRun)
                {
                    SetState(MState.Rest, 5f);
                    AudioManager.I.PlayAt("monster_breath", HeadPos, 1f, 25f, 0.8f);
                    AudioManager.I.PlayAt("chainsaw_sputter", HeadPos, 1f, 30f);
                    if ((p.transform.position - transform.position).magnitude < 25f) g.Hud.Notify("It has to rest! HIDE NOW!");
                    return;
                }
                exhaustedWalk = true;
            }
            if (exhaustedWalk && stamina > staminaMax * 0.6f) exhaustedWalk = false;
            float spd = exhaustedWalk ? walk * 1.2f : run;
            if (boostT > 0) spd *= 1.3f;
            agent.speed = spd;

            Vector3 tp = targetComp != null ? targetComp.transform.position : lastKnown;
            if (repathT <= 0) { repathT = 0.2f; if (!Go(tp)) { SetState(MState.Search, 8f); return; } }

            float dist = (tp - transform.position).magnitude;
            // boss leap
            if (isBoss && leapCd <= 0 && dist > 5f && dist < 17f && targetComp == null)
            {
                leapCd = Random.Range(7f, 11f);
                StartLeap(p.transform.position);
                return;
            }
            if (dist < (canGrab ? 1.8f : 1.7f) && attackCd <= 0 && (targetVisible || targetComp != null))
            {
                if (targetComp != null)
                {
                    attackCd = 1.3f;
                    rig.Attack();
                    targetComp.TakeDamage(kind == MonsterKind.Chainsaw ? 40f : kind == MonsterKind.Stalker ? 30f : 12f, targetComp.transform.position + Vector3.up, this);
                    AudioManager.I.PlayAt(kind == MonsterKind.Chainsaw ? "chainsaw_sputter" : "punch", transform.position + Vector3.up, 1f, 25f);
                    return;
                }
                if (p.IsGrabbed) return;
                if (canGrab)
                {
                    attackCd = 3f;
                    SetState(MState.Grab);
                    if (kind != MonsterKind.Crawler) g.MonsterSays(this, "voice_gotyou", "FINALLY I GOT YOU");
                    else AudioManager.I.PlayAt("laugh", HeadPos, 1f, 30f, 1.2f);
                    p.BeginGrab(this);
                }
                else
                {
                    attackCd = 1.3f;
                    rig.Attack();
                    AudioManager.I.PlayAt("punch", p.transform.position + Vector3.up, 1f, 15f);
                    p.Stats.Damage(hitDmg, this);
                }
            }
        }

        void CheckHide()
        {
            var p = Game.I.Player;
            if (suspect == null) { SetState(MState.Search, 10f); return; }
            Go(suspect.exit.position);
            if ((transform.position - suspect.exit.position).magnitude < 1.4f)
            {
                if (p.Hide == suspect)
                {
                    AudioManager.I.PlayAt("door_slam", suspect.transform.position + Vector3.up, 1f, 30f);
                    if (canGrab)
                    {
                        SetState(MState.Grab);
                        if (kind != MonsterKind.Crawler) Game.I.MonsterSays(this, "voice_gotyou", "FINALLY I GOT YOU");
                        p.BeginGrab(this);
                    }
                    else
                    {
                        p.ExitHide();
                        target = p.transform; targetComp = null;
                        SetState(MState.Chase);
                    }
                }
                else
                {
                    AudioManager.I.PlayAt("growl", HeadPos, 0.7f, 25f);
                    suspect = null;
                    SetState(MState.Search, 8f);
                }
            }
        }

        public void SuspectHidingSpot(HidingSpot s, bool sawIt)
        {
            if (!Active || state == MState.Grab) return;
            suspect = s;
            if (sawIt) sawHide = true;
            if (!sawIt || state != MState.Chase) SetState(MState.CheckHide);
        }

        void StartFlee(Vector3 from, float t)
        {
            fleeFrom = from;
            SetState(MState.Flee, t);
            Vector3 dir = (transform.position - from);
            dir.y = 0;
            if (dir.sqrMagnitude < 0.01f) dir = -transform.forward;
            Vector3 dest = transform.position + dir.normalized * 18f;
            if (!Go(dest)) Go(home);
        }

        void FacePlayer()
        {
            Vector3 to = Game.I.Player.transform.position - transform.position;
            to.y = 0;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), Time.deltaTime * 8f);
        }

        // ------------------------------------------------------------------ boss leap ("can jump higher")
        void StartLeap(Vector3 to)
        {
            SetState(MState.Leap);
            leapFrom = transform.position;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas };
            leapTo = NavMesh.SamplePosition(to, out var hit, 3f, filter) ? hit.position : to;
            leapT = 0;
            agent.enabled = false;
            AudioManager.I.PlayAt("roar", HeadPos, 1f, 60f, 0.8f);
            Game.I.Hud.Notify("IT'S JUMPING! MOVE!");
        }

        void Leap(float dt)
        {
            leapT += dt / 1.0f;
            float k = Mathf.Clamp01(leapT);
            transform.position = Vector3.Lerp(leapFrom, leapTo, k) + Vector3.up * (4f * 4f * k * (1f - k));
            Vector3 dir = leapTo - leapFrom; dir.y = 0;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
            if (k >= 1f)
            {
                agent.enabled = true;
                agent.Warp(leapTo);
                AudioManager.I.PlayAt("bang", leapTo, 1f, 60f, 0.6f);
                AudioManager.I.PlayAt("stomp", leapTo, 1f, 60f);
                var p = Game.I.Player;
                float d = (p.transform.position - leapTo).magnitude;
                p.Shake(0.5f, Mathf.Lerp(0.12f, 0.03f, d / 15f));
                if (d < 3.2f) p.Stats.Damage(25f, this);
                SetState(MState.Chase);
            }
        }

        // ------------------------------------------------------------------ reactions
        public void OnLit(float dt)
        {
            if (!Active || state == MState.Stunned || state == MState.Grab || state == MState.Flee || state == MState.Leap) return;
            if (isBoss) return; // only the big floodlights hurt the boss
            litT += dt * 2.5f;
            if (litT < 0.6f) return;
            litT = -3f;
            var pp = Game.I.Player.transform.position;
            if (anger < 1f || kind == MonsterKind.Crawler)
            {
                // blinding a calm monster works
                fleeFrom = pp;
                afterStun = MState.Flee;
                AudioManager.I.PlayAt(kind == MonsterKind.Crawler ? "laugh" : kind == MonsterKind.Robot ? "servo" : "growl", HeadPos, 1f, 30f, 1.3f);
                SetState(MState.Stunned, kind == MonsterKind.Stalker ? 2.2f : kind == MonsterKind.Chainsaw ? 1.2f : 1.5f);
                anger += 0.35f;
            }
            else
            {
                // ...but blinding an angry one only makes it angrier
                anger = Mathf.Min(2f, anger + 0.4f);
                boostT = 6f;
                AudioManager.I.PlayAt("roar", HeadPos, 1f, 50f);
                Game.I.Hud.Notify("The light made it FURIOUS!");
                target = Game.I.Player.transform; targetComp = null;
                lastKnown = pp;
                if (state != MState.Chase) StartChase(true);
            }
        }

        public void OnFloodlight(float dt)
        {
            if (!isBoss || state == MState.Dead) return;
            health -= 75f * dt;
            rig.stunned = true;
            if (state == MState.Chase || state == MState.Search)
            {
                afterStun = MState.Chase;
                SetState(MState.Stunned, 0.5f);
                if (Random.value < dt * 0.6f) AudioManager.I.PlayAt("roar", HeadPos, 1f, 60f, 1.3f);
            }
            if (health <= 0) Die();
        }

        public void Stagger(float t, Vector3 from)
        {
            if (!Active || state == MState.Leap) return;
            if (state == MState.Grab) return;
            fleeFrom = from;
            afterStun = MState.Chase;
            if (target == null) target = Game.I.Player.transform;
            SetState(MState.Stunned, isBoss ? t * 0.3f : t);
        }

        public void TakeDamage(float amount, Vector3 point, object source)
        {
            if (state == MState.Dead) return;
            health -= amount;
            anger = Mathf.Min(2f, anger + 0.3f);
            if (state == MState.Dormant) { SetDormant(false); }
            if (source is Player && (state == MState.Patrol || state == MState.Investigate || state == MState.Search))
            {
                target = Game.I.Player.transform; targetComp = null;
                lastKnown = Game.I.Player.transform.position;
                StartChase(true);
            }
            if (health <= 0)
            {
                if (kind == MonsterKind.Stalker && !isBoss)
                {
                    health = maxHealth;
                    AudioManager.I.PlayAt("roar", HeadPos, 1f, 60f, 0.9f);
                    Game.I.Hud.Notify("It retreated into the dark... it will be back.");
                    StartFlee(point, 14f);
                    return;
                }
                Die();
                return;
            }
            if (kind == MonsterKind.Robot && health < maxHealth * 0.45f && Random.value < 0.5f && state != MState.Flee)
            {
                AudioManager.I.PlayAt("servo", HeadPos, 1f, 20f, 1.5f);
                StartFlee(point, 4f);
            }
        }

        public void Die()
        {
            if (state == MState.Dead) return;
            if (Game.I.Player.GrabbedBy == this) Game.I.Hud.EndStruggle();
            state = MState.Dead;
            rig.pose = RigPose.Dead;
            rig.stunned = rig.grabbing = false;
            rig.speed = 0;
            rig.SetEyes(false);
            if (agent.enabled) agent.enabled = false;
            col.enabled = false;
            if (loopSrc != null) loopSrc.Stop();
            AudioManager.I.PlayAt(kind == MonsterKind.Crawler ? "laugh" : "hit_metal", HeadPos, 1f, 30f, 0.6f);
            AudioManager.I.PlayAt("door_slam", transform.position, 0.7f, 30f, 1.4f);
            Game.I.OnMonsterKilled(this);
        }

        public void SetDormant(bool dormant)
        {
            if (state == MState.Dead) return;
            if (dormant)
            {
                if (state == MState.Chase && ChasingPlayer) return; // don't vanish mid-chase
                SetState(MState.Dormant);
                if (kind == MonsterKind.Crawler) { foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false; col.enabled = false; }
                rig.SetEyes(kind == MonsterKind.Crawler);
                if (kind == MonsterKind.Robot) rig.SetEyes(false);
            }
            else if (state == MState.Dormant)
            {
                foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = true;
                col.enabled = true;
                rig.SetEyes(true);
                ToPatrol();
            }
        }

        public void ResolveGrab(bool escaped, bool kicked)
        {
            var p = Game.I.Player;
            p.EndGrab();
            if (state == MState.Dead) return;
            if (escaped)
            {
                attackCd = 4f;
                fleeFrom = p.transform.position;
                afterStun = kicked ? MState.Flee : MState.Chase;
                if (kind == MonsterKind.Stalker && isBoss) afterStun = MState.Chase;
                SetState(MState.Stunned, kicked ? 2.2f : 1.3f);
                AudioManager.I.PlayAt("kick", HeadPos, 1f, 20f);
                Vector3 push = (p.transform.position - transform.position); push.y = 0;
                p.cc.Move(push.normalized * 1.2f);
            }
            else
            {
                float dmg = grabDmg;
                if (kind == MonsterKind.Chainsaw && !sawWorking) { dmg *= 0.45f; Game.I.Hud.Notify("The rusty saw jammed! Lucky..."); }
                rig.Attack();
                AudioManager.I.PlayAt(kind == MonsterKind.Chainsaw ? "chainsaw" : "hit_flesh", p.transform.position + Vector3.up, 1f, 30f);
                attackCd = 3f;
                if (p.Stats.Health - dmg * Diff.Damage <= 0) { p.Stats.Damage(dmg, this); return; }
                p.Stats.Damage(dmg, this);
                afterStun = MState.Chase;
                SetState(MState.Stunned, 1.0f);
            }
        }

        public void ResetAfterPlayerDeath(Vector3 respawn)
        {
            if (state == MState.Dead) return;
            target = null; targetComp = null; suspect = null; anger = 0; stamina = staminaMax;
            rig.stunned = rig.grabbing = false;
            if ((transform.position - respawn).magnitude < 30f && agent.enabled)
            {
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas };
                if (NavMesh.SamplePosition(home, out var hit, 4f, filter)) agent.Warp(hit.position);
            }
            if (state != MState.Dormant) ToPatrol();
        }

        // ------------------------------------------------------------------ sounds
        void Sounds(float dt, float speed)
        {
            float stride = kind == MonsterKind.Crawler ? 0.5f : kind == MonsterKind.Robot ? 1.0f : 1.5f;
            if (state == MState.Dormant && kind == MonsterKind.Crawler) speed = 0;
            stepAcc += speed * dt;
            if (stepAcc > stride)
            {
                stepAcc = 0;
                string clip = kind == MonsterKind.Crawler ? "step_skitter" : kind == MonsterKind.Robot ? "step_robot" : "step_heavy";
                float vol = kind == MonsterKind.Robot ? 0.6f : kind == MonsterKind.Crawler ? 0.7f : 1f;
                AudioManager.I.PlayAt(clip, transform.position, vol, kind == MonsterKind.Robot ? 22f : 40f, Random.Range(0.85f, 1.1f), kind == MonsterKind.Robot ? 1.5f : 3f);
            }
            idleT -= dt;
            if (idleT <= 0 && state != MState.Dormant)
            {
                idleT = Random.Range(5f, 12f);
                switch (kind)
                {
                    case MonsterKind.Crawler: if (Random.value < 0.6f) AudioManager.I.PlayAt("laugh", HeadPos, 0.8f, 30f, Random.Range(0.9f, 1.25f)); break;
                    case MonsterKind.Stalker: AudioManager.I.PlayAt("growl", HeadPos, 0.7f, 30f, Random.Range(0.8f, 1f)); break;
                    case MonsterKind.Robot: AudioManager.I.PlayAt("servo", HeadPos, 0.6f, 15f, Random.Range(0.6f, 1.2f)); break;
                }
            }
            if (kind == MonsterKind.Chainsaw && loopSrc != null)
            {
                sawT -= dt;
                if (sawT <= 0)
                {
                    sawT = Random.Range(3f, 8f);
                    sawWorking = Random.value > 0.3f;
                    loopSrc.clip = AudioManager.Get(sawWorking ? "chainsaw" : "chainsaw_sputter");
                    loopSrc.Play();
                }
                bool loud = state == MState.Chase || state == MState.Grab;
                loopSrc.volume = Mathf.MoveTowards(loopSrc.volume, state == MState.Dormant ? 0f : loud ? 0.9f : 0.35f, dt);
                loopSrc.pitch = loud ? 1.15f : 0.9f;
            }
            if (kind == MonsterKind.Stalker && loopSrc != null) loopSrc.volume = Mathf.MoveTowards(loopSrc.volume, 0.45f, dt);
        }

        public float ThreatTo(Vector3 p)
        {
            if (!Active) return 0f;
            float d = (p - transform.position).magnitude;
            if (state == MState.Chase && targetComp == null) return Mathf.Clamp01(1.2f - d / 30f);
            if (state == MState.Grab || state == MState.CheckHide) return 1f;
            if ((state == MState.Search || state == MState.Investigate) && d < 18f) return 0.45f;
            if (d < 10f && kind != MonsterKind.Robot) return 0.3f;
            if (d < 6f) return 0.2f;
            return 0f;
        }
    }
}
