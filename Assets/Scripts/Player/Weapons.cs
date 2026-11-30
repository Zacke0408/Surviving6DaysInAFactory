using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace S6D
{
    /// <summary>Fists, knife, pistol, rifle, AK-47 and kicking.</summary>
    public class Weapons : MonoBehaviour
    {
        public WeaponType Current = WeaponType.Fists;
        Player p;
        Transform holder;
        readonly Dictionary<WeaponType, Transform> models = new Dictionary<WeaponType, Transform>();
        Light muzzle;
        float cd, swing, kickCd, aimK, reloadT;
        bool aiming;

        struct W { public float dmg, range, rate, noise; public bool gun, auto; public ItemType ammo; public int clip; public string snd; public float recoil, spread; }

        static W Data(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Knife: return new W { dmg = 30, range = 2.1f, rate = 0.45f, noise = 3f, snd = "swish" };
                case WeaponType.Pistol: return new W { dmg = 50, range = 60, rate = 0.28f, noise = 32f, gun = true, ammo = ItemType.PistolAmmo, clip = 12, snd = "gun_pistol", recoil = 3f, spread = 1.2f };
                case WeaponType.Rifle: return new W { dmg = 140, range = 90, rate = 1.2f, noise = 45f, gun = true, ammo = ItemType.RifleAmmo, clip = 5, snd = "gun_rifle", recoil = 7f, spread = 0.4f };
                case WeaponType.AK47: return new W { dmg = 34, range = 70, rate = 0.1f, noise = 38f, gun = true, auto = true, ammo = ItemType.RifleAmmo, clip = 30, snd = "gun_ak", recoil = 1.6f, spread = 2.2f };
                default: return new W { dmg = 12, range = 1.9f, rate = 0.5f, noise = 2f, snd = "swish" };
            }
        }

        public static int ClipSize(WeaponType w) => Data(w).clip;
        public static ItemType AmmoOf(WeaponType w) => Data(w).ammo;
        public static bool IsGun(WeaponType w) => Data(w).gun;

        public void Init(Player player)
        {
            p = player;
            holder = new GameObject("Viewmodels").transform;
            holder.SetParent(p.cam.transform, false);
            var dark = AssetLib.Solid(new Color(0.08f, 0.08f, 0.09f), 0.5f, 0.6f);
            var skin = AssetLib.Surface("Skin", new Color(0.85f, 0.68f, 0.56f));
            var sleeve = AssetLib.Surface("Cloth", new Color(0.55f, 0.15f, 0.12f)); // red checkered shirt

            var fists = Model(WeaponType.Fists);
            AssetLib.Block(fists, new Vector3(0, 0, 0), new Vector3(0.09f, 0.09f, 0.11f), skin, false);
            AssetLib.Block(fists, new Vector3(0, -0.02f, -0.18f), new Vector3(0.1f, 0.1f, 0.25f), sleeve, false);

            var knife = Model(WeaponType.Knife);
            AssetLib.Block(knife, new Vector3(0, 0, -0.02f), new Vector3(0.035f, 0.04f, 0.12f), dark, false);
            AssetLib.Block(knife, new Vector3(0, 0.005f, 0.12f), new Vector3(0.008f, 0.035f, 0.2f), AssetLib.Solid(new Color(0.8f, 0.8f, 0.82f), 0.85f, 1f), false);
            AssetLib.Block(knife, new Vector3(0, -0.02f, -0.15f), new Vector3(0.1f, 0.1f, 0.2f), sleeve, false);

            var pistol = Model(WeaponType.Pistol);
            AssetLib.Block(pistol, new Vector3(0, 0.03f, 0.05f), new Vector3(0.04f, 0.045f, 0.2f), dark, false);
            AssetLib.Block(pistol, new Vector3(0, -0.04f, -0.02f), new Vector3(0.035f, 0.1f, 0.05f), dark, false);
            AssetLib.Block(pistol, new Vector3(0, -0.05f, -0.15f), new Vector3(0.1f, 0.1f, 0.22f), sleeve, false);

            var rifle = Model(WeaponType.Rifle);
            AssetLib.Block(rifle, new Vector3(0, 0, 0.2f), new Vector3(0.05f, 0.06f, 0.9f), AssetLib.Surface("Wood", new Color(0.7f, 0.55f, 0.4f)), false);
            AssetLib.Block(rifle, new Vector3(0, 0.05f, 0.35f), new Vector3(0.025f, 0.025f, 0.8f), dark, false);
            AssetLib.Block(rifle, new Vector3(0, 0.08f, 0.15f), new Vector3(0.04f, 0.04f, 0.25f), dark, false);

            var ak = Model(WeaponType.AK47);
            AssetLib.Block(ak, new Vector3(0, 0.02f, 0.2f), new Vector3(0.05f, 0.07f, 0.75f), dark, false);
            AssetLib.Block(ak, new Vector3(0, 0.0f, 0.3f), new Vector3(0.055f, 0.05f, 0.3f), AssetLib.Surface("Wood", new Color(0.8f, 0.45f, 0.25f)), false);
            var mag = AssetLib.Block(ak, new Vector3(0, -0.09f, 0.12f), new Vector3(0.035f, 0.16f, 0.06f), dark, false);
            mag.transform.localRotation = Quaternion.Euler(-15f, 0, 0);

            // real weapon models (Resources/Models/Weapon_X) replace the weapon boxes; the hand and sleeve stay
            foreach (var w in new[] { WeaponType.Fists, WeaponType.Knife, WeaponType.Pistol, WeaponType.Rifle, WeaponType.AK47 })
            {
                var parts = new System.Collections.Generic.List<Renderer>();
                foreach (var r in models[w].GetComponentsInChildren<Renderer>())
                    if (r.sharedMaterial != skin && r.sharedMaterial != sleeve) parts.Add(r);
                var ov = AssetLib.TryModel("Weapon_" + w, models[w], 0f);
                if (ov == null) continue;
                if (parts.Count == 0) { foreach (Transform c in models[w]) if (c.gameObject != ov) c.gameObject.SetActive(false); continue; }
                if (AssetLib.LocalBounds(models[w], parts, out var target)) AssetLib.FitInto(ov, models[w], target, false);
                foreach (var r in parts) r.gameObject.SetActive(false);
                foreach (var r in ov.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var mg = new GameObject("Muzzle");
            mg.transform.SetParent(p.cam.transform, false);
            mg.transform.localPosition = new Vector3(0.2f, -0.1f, 0.9f);
            muzzle = mg.AddComponent<Light>();
            muzzle.type = LightType.Point;
            muzzle.color = new Color(1f, 0.75f, 0.4f);
            muzzle.range = 12f;
            muzzle.intensity = 0f;
            muzzle.shadows = LightShadows.None;
            foreach (var r in holder.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Show();
        }

        Transform Model(WeaponType w)
        {
            var t = new GameObject(w.ToString()).transform;
            t.SetParent(holder, false);
            t.localPosition = new Vector3(0.22f, -0.2f, 0.42f);
            models[w] = t;
            return t;
        }

        void Show()
        {
            foreach (var kv in models) kv.Value.gameObject.SetActive(kv.Key == Current);
        }

        bool Owns(WeaponType w) => w == WeaponType.Fists || p.Inv.Has(Items.FromWeapon(w));

        public void Equip(WeaponType w)
        {
            if (!Owns(w) || w == Current) return;
            Current = w;
            reloadT = 0;
            Show();
            AudioManager.I.Play2D("reload", 0.3f, 1.5f);
        }

        public void OnPickedUpWeapon(ItemType t)
        {
            var w = Items.ToWeapon(t);
            if (!p.Inv.Clip.ContainsKey(w)) p.Inv.Clip[w] = w == WeaponType.Pistol ? 8 : w == WeaponType.Rifle ? 3 : w == WeaponType.AK47 ? 15 : 0;
            if (Current == WeaponType.Fists || Current == WeaponType.Knife) Equip(w);
        }

        public int ClipOf(WeaponType w) => p.Inv.Clip.TryGetValue(w, out var c) ? c : 0;

        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            float dt = Time.deltaTime;
            cd -= dt; kickCd -= dt;
            swing = Mathf.MoveTowards(swing, 0, dt * 4f);
            muzzle.intensity = Mathf.MoveTowards(muzzle.intensity, 0, dt * 120f);
            if (!Owns(Current)) { Current = WeaponType.Fists; Show(); }

            bool canAct = g.State == GameState.Playing && !g.Hud.BlockingUI && !p.IsHidden && !p.IsGrabbed;
            holder.gameObject.SetActive(!p.IsHidden && !p.IsGrabbed);
            aiming = canAct && InputX.MouseHeld(1) && IsGun(Current);
            aimK = Mathf.MoveTowards(aimK, aiming ? 1f : 0f, dt * 6f);
            p.cam.fieldOfView = Mathf.Lerp(Settings.Fov, Settings.Fov * 0.72f, aimK);

            // viewmodel animation
            var m = models[Current];
            Vector3 basePos = Vector3.Lerp(new Vector3(0.22f, -0.2f, 0.42f), new Vector3(0f, -0.13f, 0.35f), aimK);
            if (reloadT > 0) basePos += new Vector3(0, -0.15f, 0);
            float sw = Mathf.Sin(swing * Mathf.PI);
            m.localPosition = basePos + new Vector3(-0.1f * sw, 0.05f * sw, 0.15f * sw);
            m.localRotation = Quaternion.Euler(-10f * sw - (IsGun(Current) ? swing * 25f : 0f), -25f * sw * (IsGun(Current) ? 0 : 1), 0);

            if (reloadT > 0)
            {
                reloadT -= dt;
                if (reloadT <= 0) FinishReload();
            }
            if (!canAct) return;

            for (int i = 0; i < 5; i++) if (InputX.Down(Key.Digit1 + i)) Equip((WeaponType)i);
            float sc = InputX.Scroll;
            if (Mathf.Abs(sc) > 0.1f) Cycle(sc > 0 ? -1 : 1);
            if (InputX.Down(Key.R)) StartReload();
            if (InputX.Down(Key.V)) Kick();

            var d = Data(Current);
            bool fire = d.auto ? InputX.MouseHeld(0) : InputX.MouseDown(0);
            if (fire && cd <= 0 && reloadT <= 0)
            {
                cd = d.rate;
                if (d.gun) Shoot(d); else Melee(d);
            }
        }

        void Cycle(int dir)
        {
            int c = (int)Current;
            for (int i = 0; i < 5; i++)
            {
                c = (c + dir + 5) % 5;
                if (Owns((WeaponType)c)) { Equip((WeaponType)c); return; }
            }
        }

        void Shoot(W d)
        {
            int clip = ClipOf(Current);
            if (clip <= 0)
            {
                AudioManager.I.Play2D("gun_empty", 0.8f);
                if (p.Inv.Count(d.ammo) > 0) StartReload();
                else Game.I.Hud.Notify("Out of ammo!");
                return;
            }
            p.Inv.Clip[Current] = clip - 1;
            swing = 0.5f;
            AudioManager.I.PlayAt(d.snd, p.cam.transform.position, 1f, 80f, Random.Range(0.95f, 1.05f), 5f);
            muzzle.intensity = 5f;
            p.AddRecoil(d.recoil);
            p.Shake(0.06f, 0.015f * d.recoil);
            p.MakeNoise(d.noise, 1f);
            float spread = d.spread * (aiming ? 0.3f : 1f) * (p.Running ? 2f : 1f);
            Vector3 dir = Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0) * p.cam.transform.forward;
            HitScan(p.cam.transform.position, dir, d.range, d.dmg, true);
        }

        void Melee(W d)
        {
            swing = 1f;
            AudioManager.I.PlayAt(d.snd, p.cam.transform.position, 0.6f, 8f);
            p.MakeNoise(d.noise, 0.1f);
            var hits = Physics.SphereCastAll(p.cam.transform.position, 0.35f, p.cam.transform.forward, d.range, ~0, QueryTriggerInteraction.Ignore);
            float best = 99f;
            IDamageable target = null;
            Vector3 pt = Vector3.zero;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(p.transform)) continue;
                var dm = h.collider.GetComponentInParent<IDamageable>();
                if (dm == null || dm is Companion) continue;
                if (h.distance < best) { best = h.distance; target = dm; pt = h.point; }
            }
            if (target != null)
            {
                target.TakeDamage(d.dmg, pt, p);
                AudioManager.I.PlayAt(target is Monster mm && mm.kind != MonsterKind.Crawler ? "hit_metal" : "hit_flesh", pt, 0.9f, 15f);
                AudioManager.I.PlayAt("punch", pt, 0.6f, 10f);
            }
        }

        public void Kick()
        {
            if (kickCd > 0) return;
            kickCd = 0.8f;
            AudioManager.I.Play2D("kick", 0.7f);
            p.Shake(0.1f, 0.03f);
            var hits = Physics.SphereCastAll(p.transform.position + Vector3.up * 0.8f, 0.45f, p.transform.forward, 1.9f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                var m = h.collider.GetComponentInParent<Monster>();
                if (m == null) continue;
                m.TakeDamage(15f, h.point, p);
                m.Stagger(m.kind == MonsterKind.Robot || m.kind == MonsterKind.Crawler ? 1.5f : 0.5f, p.transform.position);
                AudioManager.I.PlayAt("hit_metal", h.point, 0.8f, 15f);
                return;
            }
        }

        public static void HitScan(Vector3 from, Vector3 dir, float range, float dmg, bool fromPlayer)
        {
            var hits = Physics.RaycastAll(from, dir, range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (fromPlayer && Game.I.Player != null && h.collider.transform.IsChildOf(Game.I.Player.transform)) continue;
                if (h.collider.gameObject.layer == 2 && h.collider.GetComponentInParent<IDamageable>() == null) continue;
                var dm = h.collider.GetComponentInParent<IDamageable>();
                if (dm is Companion) continue;
                if (dm != null)
                {
                    dm.TakeDamage(dmg, h.point, fromPlayer ? (object)Game.I.Player : null);
                    if (dm is Monster m) AudioManager.I.PlayAt(m.kind == MonsterKind.Crawler ? "hit_flesh" : "hit_metal", h.point, 0.9f, 20f);
                }
                else Impact(h.point, h.normal);
                return;
            }
        }

        static void Impact(Vector3 pt, Vector3 n)
        {
            var go = AssetLib.Ball(null, pt + n * 0.01f, 0.05f, AssetLib.Solid(new Color(0.05f, 0.05f, 0.05f)), "BulletHole");
            Object.Destroy(go, 20f);
        }

        void StartReload()
        {
            var d = Data(Current);
            if (!d.gun || reloadT > 0) return;
            if (ClipOf(Current) >= d.clip) return;
            if (p.Inv.Count(d.ammo) <= 0) { Game.I.Hud.Notify("No ammo for the " + Items.Name(Items.FromWeapon(Current)) + "."); return; }
            reloadT = Current == WeaponType.Rifle ? 2f : 1.3f;
            AudioManager.I.Play2D("reload", 0.8f);
            p.MakeNoise(4f, 0.1f);
        }

        void FinishReload()
        {
            var d = Data(Current);
            int need = d.clip - ClipOf(Current);
            int have = p.Inv.Count(d.ammo);
            int take = Mathf.Min(need, have);
            if (take <= 0) return;
            p.Inv.Remove(d.ammo, take);
            p.Inv.Clip[Current] = ClipOf(Current) + take;
        }
    }

    /// <summary>The flashlight. Very important, uses batteries, blinds monsters.</summary>
    public class Flashlight : MonoBehaviour
    {
        public Light Spot;
        public float Battery = 100f;
        public bool On;
        Player p;
        Transform model;
        float lowFlicker, warnT;

        public void Init(Player player)
        {
            p = player;
            var lg = new GameObject("Flashlight");
            lg.transform.SetParent(p.cam.transform, false);
            lg.transform.localPosition = new Vector3(-0.15f, -0.12f, 0.2f);
            Spot = lg.AddComponent<Light>();
            Spot.type = LightType.Spot;
            Spot.range = 28f;
            Spot.spotAngle = 62f;
            Spot.innerSpotAngle = 22f;
            Spot.intensity = 9f;
            Spot.color = new Color(1f, 0.95f, 0.85f);
            Spot.shadows = LightShadows.Soft;
            Spot.cookie = TexGen.FlashlightCookie();
            Spot.enabled = false;
            model = new GameObject("FlashlightModel").transform;
            model.SetParent(p.cam.transform, false);
            model.localPosition = new Vector3(-0.2f, -0.2f, 0.38f);
            var body = AssetLib.Cyl(model, Vector3.zero, 0.045f, 0.22f, AssetLib.Solid(new Color(0.1f, 0.1f, 0.1f), 0.5f, 0.6f));
            body.transform.localRotation = Quaternion.Euler(90, 0, 0);
            AssetLib.Block(model, new Vector3(0, -0.02f, -0.06f), new Vector3(0.09f, 0.09f, 0.12f), AssetLib.Surface("Skin", new Color(0.85f, 0.68f, 0.56f)), false);
            AssetLib.Block(model, new Vector3(0, -0.04f, -0.2f), new Vector3(0.1f, 0.1f, 0.22f), AssetLib.Surface("Cloth", new Color(0.55f, 0.15f, 0.12f)), false);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fl = AssetLib.TryModel("Flashlight", model, 0f);
            if (fl != null)
            {
                body.SetActive(false); // the real flashlight replaces the black cylinder, the hand stays
                foreach (var r in fl.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        public void SetOn(bool on)
        {
            if (on && (!p.Inv.Has(ItemType.Flashlight) || Battery <= 0)) on = false;
            if (on != On) AudioManager.I.Play2D("ui_click", 0.6f, 0.7f);
            On = on;
        }

        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            float dt = Time.deltaTime;
            bool has = p.Inv.Has(ItemType.Flashlight);
            model.gameObject.SetActive(has && !p.IsHidden && !p.IsGrabbed);
            if (!has) On = false;
            if (g.State == GameState.Playing && !g.Hud.BlockingUI && InputX.Down(Key.F))
            {
                if (!has) g.Hud.Notify("You don't have a flashlight.");
                else if (Battery <= 0) g.Hud.Notify("The battery is dead. Find a battery!");
                else SetOn(!On);
            }
            if (On && g.State == GameState.Playing)
            {
                Battery -= dt * (100f / 240f) * Diff.BatteryDrain;
                if (Battery <= 0) { Battery = 0; SetOn(false); g.Hud.Notify("The flashlight died! Find a battery."); }
                if (Battery < 15f)
                {
                    warnT -= dt;
                    if (warnT <= 0) { warnT = 30f; g.Hud.Notify("Flashlight battery is low."); }
                }
            }
            float k = 1f;
            if (On && Battery < 15f)
            {
                lowFlicker -= dt;
                if (lowFlicker < 0) lowFlicker = Random.Range(0.1f, 1.5f);
                if (lowFlicker < 0.12f) k = Random.Range(0f, 0.4f);
                k *= Mathf.Lerp(0.5f, 1f, Battery / 15f);
            }
            Spot.enabled = On;
            Spot.intensity = 9f * k;

            // blinding monsters
            if (On && g.State == GameState.Playing)
            {
                Vector3 o = Spot.transform.position, f = Spot.transform.forward;
                foreach (var m in g.Monsters)
                {
                    if (m == null || !m.Active) continue;
                    Vector3 to = m.HeadPos - o;
                    float dist = to.magnitude;
                    if (dist > 16f || Vector3.Angle(f, to) > 20f) continue;
                    if (Physics.Raycast(o, to.normalized, out var hit, dist, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<Monster>() != m) continue;
                    m.OnLit(dt);
                }
            }
        }

        public void Recharge()
        {
            Battery = 100f;
            AudioManager.I.Play2D("reload", 0.6f, 1.3f);
        }
    }
}
