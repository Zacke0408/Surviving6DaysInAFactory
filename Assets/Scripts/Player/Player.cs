using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace S6D
{
    /// <summary>Nick - first person movement, sneaking, hiding, being grabbed and interacting.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class Player : MonoBehaviour
    {
        public CharacterController cc;
        public Transform head;
        public Camera cam;
        public PlayerStats Stats;
        public Inventory Inv = new Inventory();
        public Weapons Weapons;
        public Flashlight Flash;

        public bool Running, Crouching;
        public HidingSpot Hide;
        public bool IsHidden => Hide != null;
        public Monster GrabbedBy;
        public bool IsGrabbed => GrabbedBy != null;
        public Interactable Focus { get; private set; }
        public float Visibility { get; private set; } = 1f;
        public float LastNoiseRadius;

        float yaw, pitch, hideYaw;
        Vector3 vel;
        bool crouchToggle, wasGrounded = true;
        float stepDist, bobT, shakeT, shakeAmt, recoil, stompCd, breathNoiseT, height = 1.75f, fallSpeed;
        int interactMask;

        public static Player Create(Vector3 pos, float yawDeg, Camera cam)
        {
            var go = new GameObject("Nick (Player)");
            go.transform.position = pos;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.75f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0, 0.875f, 0);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 50f;
            var p = go.AddComponent<Player>();
            p.cc = cc;
            p.head = new GameObject("Head").transform;
            p.head.SetParent(go.transform, false);
            p.head.localPosition = new Vector3(0, 1.6f, 0);
            p.cam = cam;
            p.AttachCamera();
            p.yaw = yawDeg;
            p.Stats = go.AddComponent<PlayerStats>();
            p.Flash = go.AddComponent<Flashlight>();
            p.Weapons = go.AddComponent<Weapons>();
            p.Flash.Init(p);
            p.Weapons.Init(p);
            return p;
        }

        public void AttachCamera()
        {
            cam.transform.SetParent(head, false);
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
        }

        void Awake() { interactMask = ~0; }

        public void Teleport(Vector3 pos, float yawDeg)
        {
            cc.enabled = false;
            transform.position = pos;
            yaw = yawDeg;
            pitch = 0;
            vel = Vector3.zero;
            cc.enabled = true;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
        }

        public float Yaw => yaw;

        public void Shake(float dur, float amount) { shakeT = Mathf.Max(shakeT, dur); shakeAmt = Mathf.Max(shakeAmt, amount); }
        public void AddRecoil(float r) { recoil += r; }

        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            float dt = Time.deltaTime;
            shakeT -= dt;
            if (shakeT <= 0) shakeAmt = 0;
            recoil = Mathf.MoveTowards(recoil, 0, dt * 12f);
            stompCd -= dt;

            if (g.State != GameState.Playing || g.Hud.BlockingUI)
            {
                ApplyCamera(0f);
                return;
            }

            Look();
            if (IsGrabbed) { GrabUpdate(); ApplyCamera(0f); return; }
            if (IsHidden) { HiddenUpdate(); ApplyCamera(0f); return; }
            Move(dt);
            InteractUpdate();
            ApplyCamera(cc.velocity.magnitude);
            UpdateVisibility();

            // panicked breathing can give you away
            if (Stats.Stress > 75f)
            {
                breathNoiseT -= dt;
                if (breathNoiseT <= 0) { breathNoiseT = 2f; NoiseSystem.Emit(transform.position, 4f, 0.1f, true); }
            }
        }

        void Look()
        {
            Vector2 d = InputX.MouseDelta * 0.08f * Settings.Sensitivity;
            yaw += d.x;
            pitch += Settings.InvertY ? d.y : -d.y;
            pitch = Mathf.Clamp(pitch, -85f, 85f);
            if (IsHidden)
            {
                yaw = hideYaw + Mathf.Clamp(Mathf.DeltaAngle(hideYaw, yaw), -70f, 70f);
                pitch = Mathf.Clamp(pitch, -35f, 35f);
            }
        }

        void Move(float dt)
        {
            float x = (InputX.Held(Key.D) ? 1 : 0) - (InputX.Held(Key.A) ? 1 : 0);
            float z = (InputX.Held(Key.W) ? 1 : 0) - (InputX.Held(Key.S) ? 1 : 0);
            var input = new Vector2(x, z);
            if (input.sqrMagnitude > 1) input.Normalize();

            if (InputX.Down(Key.C)) crouchToggle = !crouchToggle;
            bool wantCrouch = crouchToggle || InputX.Held(Key.LeftCtrl);
            if (!wantCrouch && Crouching && Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.3f, Vector3.up, out _, 1.0f, ~0, QueryTriggerInteraction.Ignore))
                wantCrouch = true; // no room to stand up (vents)
            Crouching = wantCrouch;

            Running = !Crouching && InputX.Held(Key.LeftShift) && input.y > 0.1f && Stats.CanRun;
            float speed = Crouching ? 1.4f : Running ? 5.2f : 2.7f;
            if (Stats.Exhausted) speed = Crouching ? 1.2f : 2.0f;

            transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

            bool grounded = cc.isGrounded;
            if (grounded && vel.y < 0) vel.y = -2f;
            if (grounded && InputX.Down(Key.Space) && !Crouching)
            {
                vel.y = 4.6f;
                Stats.UseStamina(8f);
            }
            vel.y -= 18f * dt;
            fallSpeed = vel.y;
            cc.Move((move + Vector3.up * vel.y) * dt);

            // landing
            if (cc.isGrounded && !wasGrounded && fallSpeed < -5f)
            {
                PlayStep(1.2f);
                MakeNoise(10f, 0.45f);
                Shake(0.12f, 0.04f);
            }
            wasGrounded = cc.isGrounded;

            // crouch height
            float targetH = Crouching ? 1.0f : 1.75f;
            height = Mathf.MoveTowards(height, targetH, dt * 4f);
            cc.height = height;
            cc.center = new Vector3(0, height * 0.5f, 0);
            head.localPosition = new Vector3(0, height - 0.15f, 0);

            if (Running) Stats.UseStamina(18f * dt);

            // footsteps
            Vector3 hv = cc.velocity; hv.y = 0;
            float spd = hv.magnitude;
            if (cc.isGrounded && spd > 0.3f)
            {
                stepDist += spd * dt;
                bobT += spd * dt;
                float stride = Crouching ? 1.1f : Running ? 2.3f : 1.8f;
                if (stepDist > stride)
                {
                    stepDist = 0;
                    float vol = Crouching ? 0.12f : Running ? 0.75f : 0.4f;
                    PlayStep(vol);
                    float radius = Crouching ? 1.8f : Running ? 15f : 6.5f;
                    if (Game.I.Level.IsOutdoor(transform.position)) radius *= 0.7f;
                    MakeNoise(radius, Running ? 0.4f : 0.15f);
                }
            }

            // stomp: scares the little monster away
            if (InputX.Down(Key.X) && cc.isGrounded && stompCd <= 0)
            {
                stompCd = 1.2f;
                AudioManager.I.PlayAt("stomp", transform.position, 1f, 25f);
                MakeNoise(12f, 0.7f);
                Shake(0.15f, 0.06f);
                Game.I.Hud.Notify("STOMP!");
            }
        }

        public void MakeNoise(float radius, float loudness)
        {
            LastNoiseRadius = radius;
            NoiseSystem.Emit(transform.position, radius, loudness, true);
        }

        void PlayStep(float vol)
        {
            var reg = Game.I.Level.RegionAt(transform.position);
            bool metal = reg != null && (reg.vent || reg.name == "Catwalk");
            bool gravel = !metal && Game.I.Level.IsOutdoor(transform.position);
            AudioManager.I.PlayAt(metal ? "step_metal" : gravel ? "step_gravel" : "step_concrete", transform.position, vol, 20f, Random.Range(0.93f, 1.07f));
        }

        void UpdateVisibility()
        {
            var lvl = Game.I.Level;
            float v;
            if (Flash.On) v = 1f;
            else if (lvl.IsOutdoor(transform.position)) v = Game.I.Env.IsDay ? 1f : 0.55f;
            else v = lvl.IsDark(transform.position) ? 0.3f : 0.65f;
            if (Crouching) v *= 0.6f;
            Visibility = v;
        }

        void InteractUpdate()
        {
            Focus = null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (Physics.Raycast(ray, out var hit, 2.7f, interactMask, QueryTriggerInteraction.Ignore))
            {
                var it = hit.collider.GetComponentInParent<Interactable>();
                if (it != null && it.enabled && it.Prompt != "") Focus = it;
            }
            if (Focus == null)
            {
                // forgiving sphere check (small items on the floor)
                var hits = Physics.SphereCastAll(ray, 0.25f, 2.4f, interactMask, QueryTriggerInteraction.Ignore);
                float best = 99f;
                foreach (var h in hits)
                {
                    var it = h.collider.GetComponentInParent<Interactable>();
                    if (it != null && it.enabled && it.Prompt != "" && h.distance < best) { best = h.distance; Focus = it; }
                }
            }
            if (Focus != null && InputX.Down(Key.E) && Focus.CanInteract) Focus.Interact();
        }

        void ApplyCamera(float speed)
        {
            if (cam.transform.parent != head) return;
            float bob = Mathf.Clamp01(speed / 5f);
            Vector3 off = new Vector3(Mathf.Sin(bobT * 1.7f) * 0.03f * bob, Mathf.Abs(Mathf.Cos(bobT * 1.7f)) * 0.045f * bob, 0);
            if (shakeT > 0) off += Random.insideUnitSphere * shakeAmt;
            float stressSway = Stats.Stress / 100f;
            off += new Vector3(Mathf.PerlinNoise(Time.time * 0.7f, 1f) - 0.5f, Mathf.PerlinNoise(Time.time * 0.7f, 5f) - 0.5f, 0) * 0.03f * stressSway;
            cam.transform.localPosition = off;
            if (IsGrabbed && GrabbedBy != null)
            {
                var look = Quaternion.LookRotation((GrabbedBy.HeadPos - cam.transform.position).normalized);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, look, Time.deltaTime * 10f);
                head.localRotation = Quaternion.identity;
                return;
            }
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            head.localRotation = Quaternion.Euler(pitch - recoil, 0, 0);
            cam.transform.localRotation = Quaternion.Euler(0, 0, shakeT > 0 ? Random.Range(-1f, 1f) * shakeAmt * 20f : 0f);
        }

        // ------------------------------------------------------------------ hiding
        public void EnterHide(HidingSpot s)
        {
            if (IsHidden) return;
            Hide = s;
            cc.enabled = false;
            hideYaw = s.transform.eulerAngles.y;
            yaw = hideYaw;
            pitch = 0;
            transform.position = s.view.position - Vector3.up * (head.localPosition.y);
            AudioManager.I.PlayAt("door_open", s.transform.position + Vector3.up, 0.5f, 10f, 1.4f);
            MakeNoise(4f, 0.2f);
            Game.I.OnPlayerHid(s);
            Flash.SetOn(false);
        }

        public void ExitHide()
        {
            if (!IsHidden) return;
            var s = Hide;
            Hide = null;
            transform.position = s.exit.position;
            yaw = s.transform.eulerAngles.y;
            cc.enabled = true;
            AudioManager.I.PlayAt("door_open", s.transform.position + Vector3.up, 0.5f, 10f, 1.4f);
            MakeNoise(4f, 0.2f);
            Game.I.Hud.CancelSkillCheck();
        }

        void HiddenUpdate()
        {
            Visibility = 0f;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            if (InputX.Down(Key.E)) ExitHide();
        }

        // ------------------------------------------------------------------ grabbed by a monster
        public void BeginGrab(Monster m)
        {
            if (IsGrabbed) return;
            if (IsHidden) ExitHide();
            GrabbedBy = m;
            Flash.SetOn(false);
            Stats.AddStress(40f);
            Game.I.Hud.StartStruggle(m);
            Shake(0.4f, 0.08f);
        }

        public void EndGrab()
        {
            GrabbedBy = null;
            AttachCamera();
        }

        void GrabUpdate()
        {
            if (GrabbedBy == null || !GrabbedBy.Active) { GrabbedBy = null; Game.I.Hud.EndStruggle(); }
        }
    }

    // ======================================================================= STATS
    public class PlayerStats : MonoBehaviour
    {
        public float Health = 100f, MaxHealth = 100f;
        public int Lives = 6;
        public float Hunger = 100f, Stamina = 100f, Stress;
        public float HurtFlash;
        float staminaUseT, hungerWarnT;

        public bool Exhausted => Hunger <= 0f;
        public bool CanRun => Stamina > 5f && !Exhausted;

        public void UseStamina(float a) { Stamina = Mathf.Max(0, Stamina - a); staminaUseT = 1f; }
        public void AddStress(float s) { Stress = Mathf.Clamp(Stress + s, 0, 100); }

        void Update()
        {
            var g = Game.I;
            if (g == null || g.State != GameState.Playing) return;
            float dt = Time.deltaTime;
            Hunger = Mathf.Max(0, Hunger - dt * (100f / 900f) * Diff.Hunger);
            staminaUseT -= dt;
            if (staminaUseT <= 0) Stamina = Mathf.Min(100, Stamina + dt * (Hunger < 25f ? 6f : 13f));
            HurtFlash = Mathf.MoveTowards(HurtFlash, 0, dt * 1.5f);

            float threat = g.Threat;
            var p = g.Player;
            if (threat > 0.05f) Stress = Mathf.Min(100, Stress + threat * 32f * dt);
            else if (!p.IsHidden) Stress = Mathf.Max(0, Stress - 7f * dt);
            else Stress = Mathf.Max(0, Stress - 3f * dt);
            AudioManager.I.Stress01 = Stress / 100f;

            hungerWarnT -= dt;
            if (Hunger < 25f && hungerWarnT <= 0)
            {
                hungerWarnT = 60f;
                g.Hud.Subtitle("Nick", Hunger <= 0 ? "I'm so tired... I need to eat something." : "My stomach is growling. I should eat soon.", 4f);
            }
        }

        public void Damage(float amount, object source)
        {
            var g = Game.I;
            if (g.State != GameState.Playing) return;
            Health -= amount * Diff.Damage;
            HurtFlash = 1f;
            AudioManager.I.Play2D("hurt", 0.9f, Random.Range(0.9f, 1.1f));
            g.Player.Shake(0.3f, 0.07f);
            AddStress(20f);
            if (Health <= 0f) { Health = 0; g.PlayerDied(source as Monster); }
        }

        public void Heal(float a) { Health = Mathf.Min(MaxHealth, Health + a); }
    }

    // ======================================================================= INVENTORY ("10 + 10" slots)
    public class Inventory
    {
        public int Capacity = 10;
        public List<ItemStack> Slots = new List<ItemStack>();
        public Dictionary<WeaponType, int> Clip = new Dictionary<WeaponType, int>();

        public int KeyCount { get { int n = 0; foreach (var s in Slots) if (s.type == ItemType.Key) n++; return n; } }
        public bool HasKey(int id) { foreach (var s in Slots) if (s.type == ItemType.Key && s.keyId == id) return true; return false; }
        public bool Has(ItemType t) => Count(t) > 0;

        public int Count(ItemType t)
        {
            int n = 0;
            foreach (var s in Slots) if (s.type == t) n += s.count;
            return n;
        }

        /// <summary>Adds what fits, returns how many did NOT fit.</summary>
        public int Add(ItemStack st)
        {
            if (st.IsEmpty) return 0;
            int left = st.count;
            int max = Items.MaxStack(st.type);
            if (st.type == ItemType.Key && KeyCount >= 3) return left;
            for (int i = 0; i < Slots.Count && left > 0; i++)
            {
                var s = Slots[i];
                if (s.type != st.type || s.keyId != st.keyId || s.count >= max) continue;
                int add = Mathf.Min(max - s.count, left);
                s.count += add;
                left -= add;
                Slots[i] = s;
            }
            while (left > 0 && Slots.Count < Capacity)
            {
                int add = Mathf.Min(max, left);
                Slots.Add(new ItemStack(st.type, add, st.keyId));
                left -= add;
            }
            return left;
        }

        public bool Remove(ItemType t, int n)
        {
            if (Count(t) < n) return false;
            for (int i = Slots.Count - 1; i >= 0 && n > 0; i--)
            {
                var s = Slots[i];
                if (s.type != t) continue;
                int take = Mathf.Min(n, s.count);
                s.count -= take;
                n -= take;
                if (s.count <= 0) Slots.RemoveAt(i); else Slots[i] = s;
            }
            return true;
        }

        public void RemoveKey(int id)
        {
            for (int i = 0; i < Slots.Count; i++) if (Slots[i].type == ItemType.Key && Slots[i].keyId == id) { Slots.RemoveAt(i); return; }
        }

        public void RemoveAt(int i) { if (i >= 0 && i < Slots.Count) Slots.RemoveAt(i); }
    }
}
