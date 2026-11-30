using System;
using UnityEngine;

namespace S6D
{
    public enum RigPose { Normal, Sit, Lying, Dead, Crawl }

    /// <summary>
    /// Procedural humanoid built from boxes, with a simple walk cycle and a few poses.
    /// If Resources/Models/&lt;modelName&gt; exists it is used instead (Animator params: float "Speed",
    /// triggers "Attack", bools "Grab", "IsChasing", "Crawl" (in a vent), "Dead", "Sit"; "Stunned" as bool or trigger -
    /// only those that exist are set. Tools → Create Monster Animator makes a matching controller).
    /// </summary>
    public class Rig : MonoBehaviour
    {
        public Transform body, hips, torso, head, armL, armR, foreL, foreR, legL, legR, shinL, shinR;
        public float height = 1.8f, legLen, torsoLen, armLen;
        public float speed;
        public float hunch;
        public RigPose pose = RigPose.Normal;
        public bool grabbing, stunned, chasing, crawlerGait, inVent;
        bool wasStunned;
        public Light eyeLight;
        public Renderer[] eyeRenderers = new Renderer[0];
        Animator anim;
        GameObject model;
        float phase, attackT, twitchT, twitchAngle;

        public class Spec
        {
            public string modelName;
            public float height = 1.8f, width = 1f, limb = 1f, headScale = 1f, hunch;
            public Material torso, legs, arms, skin, shoes, head;
            public Action<Rig> extras;
        }

        public static Rig Build(Transform parent, Spec s)
        {
            var go = new GameObject("Rig");
            go.transform.SetParent(parent, false);
            var rig = go.AddComponent<Rig>();
            rig.height = s.height;
            rig.hunch = s.hunch;
            var m = s.modelName != null ? AssetLib.TryModel(s.modelName, go.transform, s.height) : null;
            if (m != null)
            {
                rig.model = m;
                rig.anim = m.GetComponentInChildren<Animator>();
                return rig;
            }

            float h = s.height;
            rig.legLen = h * 0.47f;
            rig.torsoLen = h * 0.3f;
            rig.armLen = h * 0.36f;
            float sw = h * 0.25f * s.width, limb = h * 0.07f * s.limb, hs = h * 0.13f * s.headScale;
            var skin = s.skin ?? AssetLib.Solid(new Color(0.8f, 0.65f, 0.55f), 0.3f);
            var headMat = s.head ?? skin;

            rig.body = new GameObject("Body").transform;
            rig.body.SetParent(go.transform, false);
            rig.hips = Pivot("Hips", rig.body, new Vector3(0, rig.legLen, 0));
            rig.torso = Pivot("Torso", rig.hips, Vector3.zero);
            AssetLib.Block(rig.torso, new Vector3(0, rig.torsoLen * 0.5f, 0), new Vector3(sw, rig.torsoLen, sw * 0.55f), s.torso, false, "Chest");
            AssetLib.Block(rig.torso, new Vector3(0, -0.04f, 0), new Vector3(sw * 0.9f, 0.14f, sw * 0.5f), s.legs, false, "Pelvis");
            rig.head = Pivot("Head", rig.torso, new Vector3(0, rig.torsoLen + 0.04f, 0));
            AssetLib.Block(rig.head, new Vector3(0, 0.03f, 0), new Vector3(limb * 0.8f, 0.08f, limb * 0.8f), skin, false, "Neck");
            AssetLib.Block(rig.head, new Vector3(0, hs * 0.5f + 0.06f, 0), new Vector3(hs * 0.85f, hs, hs * 0.95f), headMat, false, "Skull");

            float armY = rig.torsoLen - limb * 0.4f;
            rig.armL = Pivot("ArmL", rig.torso, new Vector3(-sw * 0.5f - limb * 0.5f, armY, 0));
            rig.armR = Pivot("ArmR", rig.torso, new Vector3(sw * 0.5f + limb * 0.5f, armY, 0));
            float upper = rig.armLen * 0.5f;
            foreach (var arm in new[] { rig.armL, rig.armR })
            {
                AssetLib.Block(arm, new Vector3(0, -upper * 0.5f, 0), new Vector3(limb, upper, limb), s.arms ?? s.torso, false, "Upper");
                var fore = Pivot("Fore", arm, new Vector3(0, -upper, 0));
                AssetLib.Block(fore, new Vector3(0, -upper * 0.45f, 0), new Vector3(limb * 0.9f, upper * 0.9f, limb * 0.9f), s.arms ?? s.torso, false, "Lower");
                AssetLib.Block(fore, new Vector3(0, -upper * 0.95f, 0), new Vector3(limb * 0.9f, limb * 1.1f, limb * 0.6f), skin, false, "Hand");
                if (arm == rig.armL) rig.foreL = fore; else rig.foreR = fore;
            }
            float thigh = rig.legLen * 0.5f;
            rig.legL = Pivot("LegL", rig.hips, new Vector3(-sw * 0.25f, 0, 0));
            rig.legR = Pivot("LegR", rig.hips, new Vector3(sw * 0.25f, 0, 0));
            foreach (var leg in new[] { rig.legL, rig.legR })
            {
                AssetLib.Block(leg, new Vector3(0, -thigh * 0.5f, 0), new Vector3(limb * 1.2f, thigh, limb * 1.2f), s.legs, false, "Thigh");
                var shin = Pivot("Shin", leg, new Vector3(0, -thigh, 0));
                AssetLib.Block(shin, new Vector3(0, -thigh * 0.5f, 0), new Vector3(limb * 1.1f, thigh, limb * 1.1f), s.legs, false, "ShinBox");
                AssetLib.Block(shin, new Vector3(0, -thigh + 0.04f, limb * 0.35f), new Vector3(limb * 1.2f, 0.08f, limb * 2f), s.shoes ?? AssetLib.Solid(new Color(0.12f, 0.1f, 0.09f)), false, "Shoe");
                if (leg == rig.legL) rig.shinL = shin; else rig.shinR = shin;
            }
            s.extras?.Invoke(rig);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return rig;
        }

        static Transform Pivot(string n, Transform parent, Vector3 pos)
        {
            var t = new GameObject(n).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        /// <summary>Adds a part (box) to one of the rig's bones. Used by character specs.</summary>
        public GameObject Part(Transform bone, Vector3 pos, Vector3 size, Material m, string n = "Part")
        {
            return bone != null ? AssetLib.Block(bone, pos, size, m, false, n) : null;
        }

        public void AddEyes(Color c, float spacing, float y, float z, float size, bool light)
        {
            if (head == null) return;
            var mat = AssetLib.EmissiveInstance(c, 6f);
            var l = Part(head, new Vector3(-spacing, y, z), Vector3.one * size, mat, "EyeL");
            var r = Part(head, new Vector3(spacing, y, z), Vector3.one * size, mat, "EyeR");
            eyeRenderers = new Renderer[] { l.GetComponent<Renderer>(), r.GetComponent<Renderer>() };
            if (light)
            {
                var lg = new GameObject("EyeGlow");
                lg.transform.SetParent(head, false);
                lg.transform.localPosition = new Vector3(0, y, z + 0.15f);
                eyeLight = lg.AddComponent<Light>();
                eyeLight.type = LightType.Point;
                eyeLight.color = c;
                eyeLight.range = 2.5f;
                eyeLight.intensity = 1.2f;
                eyeLight.shadows = LightShadows.None;
            }
        }

        public void SetEyes(bool on)
        {
            foreach (var r in eyeRenderers) if (r != null) r.enabled = on;
            if (eyeLight != null) eyeLight.enabled = on;
        }

        public void Attack()
        {
            attackT = 0.4f;
            AnimTrigger("Attack");
        }

        public void Twitch()
        {
            twitchT = 0.35f;
            twitchAngle = UnityEngine.Random.Range(-40f, 40f);
        }

        void AnimTrigger(string n)
        {
            if (anim == null) return;
            foreach (var p in anim.parameters) if (p.name == n && p.type == AnimatorControllerParameterType.Trigger) anim.SetTrigger(n);
        }

        void AnimSet(string n, float f, bool b)
        {
            if (anim == null) return;
            foreach (var p in anim.parameters)
            {
                if (p.name != n) continue;
                if (p.type == AnimatorControllerParameterType.Float) anim.SetFloat(n, f);
                if (p.type == AnimatorControllerParameterType.Bool) anim.SetBool(n, b);
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            attackT = Mathf.Max(0, attackT - dt);
            twitchT = Mathf.Max(0, twitchT - dt);
            if (model != null)
            {
                AnimSet("Speed", speed, false);
                AnimSet("Grab", 0, grabbing);
                AnimSet("IsChasing", 0, chasing);
                AnimSet("Crawl", 0, inVent);
                AnimSet("Stunned", 0, stunned);            // works whether "Stunned" is a bool...
                if (stunned && !wasStunned) AnimTrigger("Stunned"); // ...or a trigger
                wasStunned = stunned;
                AnimSet("Dead", 0, pose == RigPose.Dead || pose == RigPose.Lying);
                AnimSet("Sit", 0, pose == RigPose.Sit);
                if (pose == RigPose.Dead || pose == RigPose.Lying)
                {
                    if (anim == null) model.transform.localRotation = Quaternion.Euler(-90, 0, 0);
                }
                return;
            }
            if (body == null) return;

            float s = Mathf.Clamp01(speed / 3f);
            float stride = crawlerGait ? 0.5f : height * 0.42f;
            phase += dt * speed / Mathf.Max(0.1f, stride) * Mathf.PI * 0.5f;
            float swing = Mathf.Sin(phase) * 35f * s;
            float knee = Mathf.Max(0, Mathf.Sin(phase + 1.3f)) * 45f * s;
            float knee2 = Mathf.Max(0, Mathf.Sin(phase + 1.3f + Mathf.PI)) * 45f * s;

            body.localRotation = Quaternion.identity;
            body.localPosition = Vector3.zero;
            hips.localPosition = new Vector3(0, legLen + Mathf.Abs(Mathf.Sin(phase)) * 0.04f * s, 0);
            float lean = hunch + s * 8f;
            legL.localRotation = Quaternion.Euler(swing, 0, 0);
            legR.localRotation = Quaternion.Euler(-swing, 0, 0);
            shinL.localRotation = Quaternion.Euler(knee, 0, 0);
            shinR.localRotation = Quaternion.Euler(knee2, 0, 0);
            Quaternion aL = Quaternion.Euler(-swing * 0.8f, 0, -6f);
            Quaternion aR = Quaternion.Euler(swing * 0.8f, 0, 6f);
            Quaternion fL = Quaternion.Euler(-15f - s * 30f, 0, 0), fR = fL;

            if (crawlerGait)
            {
                lean = 65f;
                aL = Quaternion.Euler(-70f + swing, 0, -10f);
                aR = Quaternion.Euler(-70f - swing, 0, 10f);
                hips.localPosition = new Vector3(0, legLen * 0.8f, 0);
            }
            if (inVent)
            {
                // flat on all fours: body horizontal, knees on the floor, hands reaching forward
                lean = 84f;
                hips.localPosition = new Vector3(0, legLen * 0.5f + Mathf.Abs(Mathf.Sin(phase)) * 0.03f * s, 0);
                legL.localRotation = Quaternion.Euler(-10f + swing * 0.6f, 0, 0);
                legR.localRotation = Quaternion.Euler(-10f - swing * 0.6f, 0, 0);
                shinL.localRotation = shinR.localRotation = Quaternion.Euler(95f, 0, 0);
                aL = Quaternion.Euler(-84f - swing * 0.7f, 0, -8f);
                aR = Quaternion.Euler(-84f + swing * 0.7f, 0, 8f);
                fL = fR = Quaternion.Euler(-10f, 0, 0);
            }
            if (grabbing)
            {
                aL = Quaternion.Euler(-85f, 0, 15f);
                aR = Quaternion.Euler(-85f, 0, -15f);
                fL = fR = Quaternion.Euler(-20f, 0, 0);
            }
            if (stunned)
            {
                float w = Mathf.Sin(Time.time * 12f) * 6f;
                aL = Quaternion.Euler(-150f + w, 0, 25f);
                aR = Quaternion.Euler(-150f - w, 0, -25f);
                fL = fR = Quaternion.Euler(-100f, 0, 0);
                lean = -10f;
            }
            if (attackT > 0)
            {
                float k = Mathf.Sin(attackT / 0.4f * Mathf.PI);
                aR = Quaternion.Euler(-130f * k - 20f, 0, -10f * k);
                lean += 15f * k;
            }
            torso.localRotation = Quaternion.Euler(lean, 0, 0);
            armL.localRotation = aL;
            armR.localRotation = aR;
            foreL.localRotation = fL;
            foreR.localRotation = fR;
            head.localRotation = Quaternion.Euler(-lean * 0.6f, twitchT > 0 ? twitchAngle : 0f, twitchT > 0 ? twitchAngle * 0.4f : 0f);

            switch (pose)
            {
                case RigPose.Sit:
                    hips.localPosition = new Vector3(0, 0.25f, 0);
                    legL.localRotation = legR.localRotation = Quaternion.Euler(-80f, 0, 0);
                    shinL.localRotation = shinR.localRotation = Quaternion.Euler(30f, 0, 0);
                    torso.localRotation = Quaternion.Euler(-12f, 0, 0);
                    armL.localRotation = Quaternion.Euler(-30f, 0, -15f);
                    armR.localRotation = Quaternion.Euler(-30f, 0, 15f);
                    break;
                case RigPose.Lying:
                case RigPose.Dead:
                    body.localRotation = Quaternion.Euler(-90f, 0, 0);
                    body.localPosition = new Vector3(0, 0.18f, -legLen);
                    legL.localRotation = Quaternion.Euler(0, 0, -5f);
                    legR.localRotation = Quaternion.Euler(0, 0, 5f);
                    shinL.localRotation = shinR.localRotation = Quaternion.identity;
                    torso.localRotation = Quaternion.identity;
                    armL.localRotation = Quaternion.Euler(0, 0, pose == RigPose.Dead ? -40f : -8f);
                    armR.localRotation = Quaternion.Euler(0, 0, pose == RigPose.Dead ? 50f : 8f);
                    head.localRotation = Quaternion.Euler(0, pose == RigPose.Dead ? 35f : 0f, 0);
                    break;
                case RigPose.Crawl:
                    break;
            }
        }
    }

    /// <summary>The look of every character in the game.</summary>
    public static class Characters
    {
        static Material C(float r, float g, float b, float sm = 0.25f, float me = 0f) => AssetLib.Solid(new Color(r, g, b), sm, me);
        static Material T(string tex, float r, float g, float b, float sm = 0.2f, float me = 0f) => AssetLib.Surface(tex, new Color(r, g, b), sm, me);

        public static Rig Bo(Transform p) => Rig.Build(p, new Rig.Spec
        {
            modelName = "Bo", height = 1.78f,
            torso = T("Cloth", 0.2f, 0.3f, 0.6f), legs = T("Cloth", 0.2f, 0.3f, 0.6f), arms = T("Cloth", 0.8f, 0.78f, 0.72f),
            skin = T("Skin", 0.95f, 0.78f, 0.66f),
            extras = r =>
            {
                float hs = r.height * 0.13f;
                r.Part(r.head, new Vector3(0, hs + 0.07f, -0.01f), new Vector3(hs * 0.95f, hs * 0.3f, hs * 1.05f), C(0.95f, 0.82f, 0.45f), "BlondHair");
                r.Part(r.head, new Vector3(0, hs * 0.35f + 0.06f, hs * 0.5f), new Vector3(hs * 0.5f, 0.025f, 0.03f), C(0.9f, 0.78f, 0.45f), "Mustache");
                r.Part(r.torso, new Vector3(0, 0.02f, 0.02f), new Vector3(r.height * 0.27f, 0.08f, r.height * 0.15f), C(0.35f, 0.22f, 0.12f), "ToolBelt");
                r.Part(r.torso, new Vector3(-0.12f, 0.0f, 0.12f), new Vector3(0.05f, 0.18f, 0.04f), C(0.5f, 0.5f, 0.52f, 0.6f, 0.8f), "Hammer");
                r.Part(r.torso, new Vector3(-0.06f, r.torsoLen * 0.6f, r.height * 0.07f), new Vector3(0.04f, r.torsoLen * 0.9f, 0.02f), C(0.2f, 0.3f, 0.6f), "StrapL");
                r.Part(r.foreR, new Vector3(0.02f, -r.armLen * 0.5f, 0.12f), new Vector3(0.05f, 0.05f, 0.35f), C(0.45f, 0.46f, 0.48f, 0.5f, 0.8f), "Wrench");
                r.AddEyes(new Color(0.2f, 0.4f, 0.9f), 0.04f, hs * 0.6f + 0.06f, hs * 0.48f, 0.025f, false);
            }
        });

        public static Rig Greta(Transform p) => Rig.Build(p, new Rig.Spec
        {
            modelName = "Greta", height = 1.68f,
            torso = T("Cloth", 0.32f, 0.33f, 0.3f), legs = T("Cloth", 0.3f, 0.31f, 0.28f), skin = T("Skin", 0.92f, 0.76f, 0.65f),
            extras = r =>
            {
                float hs = r.height * 0.13f;
                r.Part(r.head, new Vector3(0, hs + 0.06f, -0.02f), new Vector3(hs * 0.9f, hs * 0.3f, hs), C(0.35f, 0.22f, 0.12f), "Hair");
                r.Part(r.head, new Vector3(0, hs * 0.9f, -hs * 0.6f), new Vector3(hs * 0.4f, hs * 0.4f, hs * 0.4f), C(0.35f, 0.22f, 0.12f), "Bun");
                r.Part(r.shinL, new Vector3(0, -r.legLen * 0.2f, 0), new Vector3(0.14f, 0.15f, 0.14f), C(0.9f, 0.9f, 0.85f), "Bandage");
            }
        });

        public static Rig Omar(Transform p) => Rig.Build(p, new Rig.Spec
        {
            modelName = "Omar", height = 1.82f,
            torso = T("Cloth", 0.12f, 0.15f, 0.28f), legs = T("Cloth", 0.1f, 0.1f, 0.14f), skin = T("Skin", 0.7f, 0.5f, 0.38f),
            extras = r =>
            {
                float hs = r.height * 0.13f;
                r.Part(r.head, new Vector3(0, hs + 0.08f, 0.02f), new Vector3(hs * 1f, hs * 0.25f, hs * 1.2f), C(0.1f, 0.12f, 0.22f), "Cap");
                r.Part(r.head, new Vector3(0, hs * 0.2f + 0.06f, hs * 0.45f), new Vector3(hs * 0.75f, hs * 0.35f, 0.04f), C(0.08f, 0.06f, 0.05f), "Beard");
                r.Part(r.torso, new Vector3(0.1f, r.torsoLen * 0.8f, r.height * 0.07f), new Vector3(0.06f, 0.06f, 0.01f), C(0.9f, 0.8f, 0.3f, 0.7f, 1f), "Badge");
                r.Part(r.foreR, new Vector3(0, -r.armLen * 0.5f, 0.08f), new Vector3(0.04f, 0.08f, 0.18f), C(0.1f, 0.1f, 0.1f, 0.5f, 0.6f), "Pistol");
            }
        });

        public static Rig Elsa(Transform p) => Rig.Build(p, new Rig.Spec
        {
            modelName = "Elsa", height = 1.7f,
            torso = T("Cloth", 0.85f, 0.85f, 0.82f), arms = T("Cloth", 0.85f, 0.85f, 0.82f), legs = T("Cloth", 0.2f, 0.22f, 0.3f), skin = T("Skin", 0.97f, 0.82f, 0.72f),
            extras = r =>
            {
                float hs = r.height * 0.13f;
                r.Part(r.head, new Vector3(0, hs * 0.7f, -0.04f), new Vector3(hs * 0.95f, hs * 1.1f, hs * 0.9f), C(0.6f, 0.2f, 0.08f), "RedHair");
                r.Part(r.head, new Vector3(0, hs * 0.6f + 0.06f, hs * 0.5f), new Vector3(hs * 0.8f, 0.03f, 0.02f), C(0.05f, 0.05f, 0.05f, 0.8f, 0.5f), "Glasses");
                r.Part(r.foreR, new Vector3(0, -r.armLen * 0.4f, 0.25f), new Vector3(0.04f, 0.06f, 0.7f), C(0.3f, 0.2f, 0.12f), "Rifle");
            }
        });

        public static Rig Uniform(Transform p, bool police) => Rig.Build(p, new Rig.Spec
        {
            modelName = police ? "Police" : "Paramedic", height = 1.8f,
            torso = police ? C(0.08f, 0.1f, 0.2f) : C(0.2f, 0.5f, 0.25f), legs = police ? C(0.06f, 0.07f, 0.12f) : C(0.15f, 0.35f, 0.2f), skin = T("Skin", 0.9f, 0.74f, 0.62f),
            extras = r =>
            {
                r.Part(r.torso, new Vector3(0, r.torsoLen * 0.55f, 0), new Vector3(r.height * 0.27f, 0.06f, r.height * 0.15f), AssetLib.Emissive(new Color(0.9f, 0.9f, 0.3f), 0.6f), "Reflective");
                if (police) r.Part(r.foreR, new Vector3(0, -r.armLen * 0.4f, 0.25f), new Vector3(0.05f, 0.08f, 0.6f), C(0.08f, 0.08f, 0.08f, 0.5f, 0.6f), "Gun");
            }
        });

        public static Rig Stalker(Transform p) => Rig.Build(p, new Rig.Spec
        {
            modelName = "Stalker", height = 2.1f, width = 0.85f, limb = 0.8f, headScale = 0.9f, hunch = 14f,
            torso = T("Metal", 0.06f, 0.06f, 0.07f, 0.7f, 0.7f), legs = T("Metal", 0.05f, 0.05f, 0.06f, 0.7f, 0.7f), skin = T("Metal", 0.07f, 0.07f, 0.08f, 0.7f, 0.7f),
            shoes = C(0.03f, 0.03f, 0.03f),
            extras = r =>
            {
                float hs = r.height * 0.13f * 0.9f;
                r.AddEyes(new Color(1f, 0.05f, 0.02f), 0.06f, hs * 0.6f + 0.06f, hs * 0.48f, 0.05f, true);
                var green = AssetLib.Emissive(new Color(0.2f, 0.9f, 0.25f), 1.5f);
                r.Part(r.torso, new Vector3(0.08f, r.torsoLen * 0.4f, 0.13f), new Vector3(0.12f, 0.08f, 0.02f), green, "Infection1");
                r.Part(r.torso, new Vector3(-0.1f, r.torsoLen * 0.75f, -0.12f), new Vector3(0.09f, 0.14f, 0.02f), green, "Infection2");
                r.Part(r.armL, new Vector3(0, -0.2f, 0.05f), new Vector3(0.02f, 0.25f, 0.02f), green, "Cable");
                r.Part(r.torso, new Vector3(0, r.torsoLen * 0.5f, -0.13f), new Vector3(0.06f, r.torsoLen * 0.9f, 0.05f), C(0.1f, 0.1f, 0.1f, 0.5f, 0.8f), "Spine");
                foreach (var f in new[] { r.foreL, r.foreR })
                    for (int i = -1; i <= 1; i++) r.Part(f, new Vector3(i * 0.03f, -r.armLen * 0.55f, 0.02f), new Vector3(0.015f, 0.16f, 0.015f), C(0.15f, 0.15f, 0.15f, 0.6f, 0.9f), "Claw");
            }
        });

        public static Rig Chainsaw(Transform p) => Rig.Build(p, new Rig.Spec
        {
            modelName = "ChainsawRobot", height = 2.0f, width = 1.35f, limb = 1.4f, hunch = 8f,
            torso = T("Rust", 0.9f, 0.8f, 0.75f, 0.2f, 0.5f), legs = T("Rust", 0.8f, 0.75f, 0.7f, 0.2f, 0.5f), skin = T("Rust", 0.7f, 0.65f, 0.6f, 0.2f, 0.5f),
            extras = r =>
            {
                var spike = C(0.25f, 0.24f, 0.23f, 0.4f, 0.8f);
                for (int i = 0; i < 6; i++)
                {
                    var sp = r.Part(r.torso, new Vector3(-0.25f + i * 0.1f, r.torsoLen * (0.5f + (i % 2) * 0.3f), -0.2f), new Vector3(0.04f, 0.04f, 0.22f), spike, "Spike");
                    sp.transform.localRotation = Quaternion.Euler(-30f, 0, 0);
                }
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 0; i < 3; i++)
                    {
                        var sp = r.Part(r.torso, new Vector3(s * 0.32f, r.torsoLen + 0.02f, -0.06f + i * 0.08f), new Vector3(0.04f, 0.2f, 0.04f), spike, "ShoulderSpike");
                        sp.transform.localRotation = Quaternion.Euler(0, 0, -s * 20f);
                    }
                // the chainsaw arm (right fore arm)
                var bar = r.Part(r.foreR, new Vector3(0, -r.armLen * 0.55f, 0.35f), new Vector3(0.05f, 0.14f, 0.85f), C(0.4f, 0.38f, 0.36f, 0.4f, 0.8f), "SawBar");
                var teeth = r.Part(r.foreR, new Vector3(0, -r.armLen * 0.55f - 0.08f, 0.35f), new Vector3(0.06f, 0.03f, 0.85f), C(0.3f, 0.15f, 0.08f, 0.3f, 0.6f), "SawTeeth");
                r.Part(r.foreR, new Vector3(0, -r.armLen * 0.45f, 0f), new Vector3(0.22f, 0.22f, 0.25f), T("Rust", 0.9f, 0.6f, 0.4f, 0.2f, 0.5f), "Motor");
                r.AddEyes(new Color(1f, 0.75f, 0.1f), 0f, r.height * 0.1f, r.height * 0.065f, 0.06f, false);
            }
        });

        public static Rig Crawler(Transform p)
        {
            var rig = Rig.Build(p, new Rig.Spec
            {
                modelName = "Crawler", height = 1.2f, width = 0.9f, limb = 1.1f, headScale = 1.3f, hunch = 20f,
                torso = T("Cloth", 0.28f, 0.27f, 0.22f), legs = T("Cloth", 0.22f, 0.2f, 0.18f), skin = T("Skin", 0.55f, 0.62f, 0.5f),
                extras = r =>
                {
                    float hs = r.height * 0.13f * 1.3f;
                    var inf = AssetLib.Surface("Rust", new Color(0.15f, 0.3f, 0.12f), 0.6f);
                    r.Part(r.head, new Vector3(0.04f, hs * 0.8f, 0.02f), new Vector3(hs * 0.6f, hs * 0.5f, hs * 0.7f), inf, "Growth");
                    r.Part(r.armR, new Vector3(0, -0.1f, 0), new Vector3(0.11f, 0.2f, 0.11f), inf, "ArmGrowth");
                    r.AddEyes(new Color(0.5f, 1f, 0.2f), 0.04f, hs * 0.55f + 0.06f, hs * 0.48f, 0.035f, true);
                    r.Part(r.head, new Vector3(0, hs * 0.25f + 0.06f, hs * 0.48f), new Vector3(hs * 0.55f, 0.04f, 0.02f), C(0.8f, 0.78f, 0.6f), "Grin");
                }
            });
            rig.crawlerGait = true;
            return rig;
        }

        public static Rig Robot(Transform p, int variant)
        {
            var rust = T("Rust", 0.9f, 0.85f, 0.8f, 0.25f, 0.5f);
            var metal = T("Metal", 0.6f, 0.62f, 0.65f, 0.4f, 0.6f);
            return Rig.Build(p, new Rig.Spec
            {
                modelName = "Robot", height = 1.7f + variant * 0.05f, width = 1.15f, limb = 1.1f, headScale = 1.1f, hunch = 5f,
                torso = variant % 2 == 0 ? rust : metal, legs = metal, arms = rust, skin = metal, head = rust,
                extras = r =>
                {
                    float hs = r.height * 0.13f * 1.1f;
                    r.AddEyes(variant % 2 == 0 ? new Color(0.2f, 0.8f, 1f) : new Color(1f, 0.85f, 0.2f), 0f, hs * 0.55f + 0.06f, hs * 0.48f, 0.07f, false);
                    r.Part(r.head, new Vector3(0, hs + 0.15f, 0), new Vector3(0.015f, 0.18f, 0.015f), metal, "Antenna");
                    r.Part(r.torso, new Vector3(0, r.torsoLen * 0.55f, 0.13f), new Vector3(0.18f, 0.12f, 0.02f), C(0.05f, 0.05f, 0.05f, 0.8f), "Panel");
                    if (variant == 1) r.head.localScale = new Vector3(1.05f, 0.9f, 1f);
                }
            });
        }
    }
}
