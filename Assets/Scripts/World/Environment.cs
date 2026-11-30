using UnityEngine;

namespace S6D
{
    /// <summary>Ceiling lamp that can flicker, buzz and depend on the power grid.</summary>
    public class FlickerLight : MonoBehaviour
    {
        public Light lamp;
        public bool flicker, powerGrid;
        Material bulbMat;
        System.Collections.Generic.List<Material> glow;
        float lastGlow = -1f;
        Color col;
        float baseIntensity, seed, cutT, checkT;
        AudioSource buzz;
        bool inRange = true;

        /// <summary>
        /// model: optional Resources/Models lamp ("Lamp_Hanging", "Lamp_Tube", "Lamp_Cage"...) hung at the end of
        /// the cable, modelHeight = its size in metres. Without the model a simple shade + bulb is built.
        /// </summary>
        public static FlickerLight Create(Transform parent, Vector3 ceilingPos, float cable, bool flicker, bool powerGrid, Color col, float intensity, float range,
                                          string model = null, float modelHeight = 0.5f)
        {
            var go = new GameObject(powerGrid ? "HallLamp" : "Lamp");
            go.transform.SetParent(parent, false);
            go.transform.position = ceilingPos;
            var f = go.AddComponent<FlickerLight>();
            f.flicker = flicker; f.powerGrid = powerGrid; f.col = col; f.baseIntensity = intensity; f.seed = Random.value * 100f;
            var dark = AssetLib.Solid(new Color(0.12f, 0.12f, 0.12f), 0.4f, 0.6f);
            float lightY = -cable - 0.4f;
            if (model != null)
            {
                // the cable runs from the ceiling down to the model's top
                float wire = Mathf.Max(0f, cable - modelHeight);
                var holder = new GameObject("Model").transform;
                holder.SetParent(go.transform, false);
                holder.localPosition = new Vector3(0, -wire, 0);
                holder.localRotation = Quaternion.Euler(0, Random.Range(0, 4) * 90f, 0);
                f.glow = AssetLib.LampModel(model, holder, modelHeight, true);
                if (f.glow != null)
                {
                    if (wire > 0.05f) AssetLib.Block(go.transform, new Vector3(0, -wire * 0.5f, 0), new Vector3(0.02f, wire, 0.02f), dark, false, "Cable");
                    lightY = -cable - 0.15f;
                }
                else Destroy(holder.gameObject);
            }
            if (f.glow == null)
            {
                AssetLib.Block(go.transform, new Vector3(0, -cable * 0.5f, 0), new Vector3(0.02f, cable, 0.02f), dark, false, "Cable");
                var shade = AssetLib.Cyl(go.transform, new Vector3(0, -cable - 0.1f, 0), 0.55f, 0.2f, dark, false, "Shade");
                shade.transform.localScale = new Vector3(0.55f, 0.1f, 0.55f);
                f.bulbMat = AssetLib.EmissiveInstance(col, 3f);
                AssetLib.Ball(go.transform, new Vector3(0, -cable - 0.22f, 0), 0.16f, f.bulbMat, "Bulb");
            }
            var lg = new GameObject("Light");
            lg.transform.SetParent(go.transform, false);
            lg.transform.localPosition = new Vector3(0, lightY, 0);
            f.lamp = lg.AddComponent<Light>();
            f.lamp.type = LightType.Point;
            f.lamp.color = col;
            f.lamp.range = range;
            f.lamp.intensity = intensity;
            f.lamp.shadows = LightShadows.None;
            if (flicker) f.buzz = AudioManager.Loop3D(go, "buzz", 0.35f, 9f, 1f);
            return f;
        }

        void Update()
        {
            checkT -= Time.deltaTime;
            if (checkT <= 0)
            {
                checkT = 0.5f;
                var cam = Game.I != null ? Game.I.Cam : null;
                inRange = cam == null || (cam.transform.position - transform.position).sqrMagnitude < 50f * 50f;
            }
            bool powered = !powerGrid || (Game.I != null && Game.I.HasFlag("power"));
            float k = powered ? 1f : 0f;
            if (powered && flicker)
            {
                float n = Mathf.PerlinNoise(Time.time * 6f, seed);
                k = n > 0.35f ? 1f : n * 0.6f;
                cutT -= Time.deltaTime;
                if (cutT < 0)
                {
                    cutT = Random.Range(0.5f, 5f);
                    if (Random.value < 0.35f) k = 0f;
                }
                if (cutT > 0 && cutT < 0.12f) k = 0f;
            }
            lamp.enabled = inRange && k > 0.02f;
            lamp.intensity = baseIntensity * k;
            if (bulbMat != null) bulbMat.SetColor("_EmissionColor", col * (3f * k));
            if (glow != null && Mathf.Abs(k - lastGlow) > 0.01f)
            {
                lastGlow = k;
                foreach (var m in glow) m.SetColor("_EmissionColor", col * (2.5f * k));
            }
            if (buzz != null) buzz.volume = powered ? 0.35f * k : 0f;
        }
    }

    /// <summary>Day/night cycle (10 min each), rain, wind, fog, ambient light and lightning.</summary>
    public class WorldEnv : MonoBehaviour
    {
        public const float Phase = 600f;
        public float T = 150f;  // 0 = 18:00, 600 = 06:00, 1200 = 18:00
        public int Day = 1;
        public bool IsDay => T >= Phase;
        public Light Sun;
        ParticleSystem rain;
        float ambient = 0.03f, flash, lightningT = 20f, thunderT = -1f;
        Color fogCol = new Color(0.03f, 0.035f, 0.04f);
        bool lastDay;
        public bool Paused;

        public string ClockText
        {
            get
            {
                float hours = (18f + T / 1200f * 24f) % 24f;
                int h = Mathf.FloorToInt(hours), m = Mathf.FloorToInt((hours - h) * 60f);
                return h.ToString("00") + ":" + m.ToString("00");
            }
        }

        public void Init()
        {
            var sg = new GameObject("Sun");
            sg.transform.SetParent(transform);
            Sun = sg.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 1f;
            RenderSettings.sun = Sun;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.2f;

            var rg = new GameObject("Rain");
            rg.transform.SetParent(transform);
            rain = rg.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.loop = true;
            main.duration = 5f;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = 0.03f;
            main.maxParticles = 6000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.7f, 0.75f, 0.8f, 0.35f);
            var vel = rain.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.5f, -0.5f);
            vel.y = new ParticleSystem.MinMaxCurve(-20f, -16f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var em = rain.emission;
            em.rateOverTime = 2500f;
            var sh = rain.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(36f, 0.2f, 36f);
            var r = rg.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1f;
            r.sharedMaterial = AssetLib.Particle(new Color(0.75f, 0.8f, 0.85f, 0.3f));
            rain.Play();
            lastDay = IsDay;
        }

        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            float dt = Time.deltaTime;
            bool playing = g.State == GameState.Playing;
            if (playing && !Paused)
            {
                T += dt;
                if (T >= Phase * 2f) T -= Phase * 2f;
            }
            if (IsDay != lastDay)
            {
                lastDay = IsDay;
                if (IsDay)
                {
                    Day++;
                    g.Hud.BigTitle("DAY " + Day, "The sun is up. The monsters hate sunlight.");
                }
                else g.Hud.BigTitle("NIGHT " + Day, "Darkness falls. More of them come out...");
                g.OnDayNightChanged(IsDay);
            }

            // sun
            float dayK = DayFactor();
            Sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(-20f, 50f, dayK) + 10f, 35f, 0);
            Sun.color = Color.Lerp(new Color(0.45f, 0.55f, 0.8f), new Color(0.85f, 0.86f, 0.88f), dayK);
            Sun.intensity = Mathf.Lerp(0.07f, 0.85f, dayK) + flash;

            // environment depends on where the camera is
            Vector3 camPos = g.Cam.transform.position;
            bool outdoor = g.Level == null || g.Level.IsOutdoor(camPos);
            bool dark = g.Level != null && g.Level.IsDark(camPos);
            float target;
            Color fogTarget;
            float fogDensity;
            if (outdoor)
            {
                target = Mathf.Lerp(0.04f, 0.24f, dayK);
                fogTarget = Color.Lerp(new Color(0.03f, 0.035f, 0.045f), new Color(0.33f, 0.34f, 0.36f), dayK);
                fogDensity = Mathf.Lerp(0.035f, 0.02f, dayK);
            }
            else if (dark)
            {
                target = 0.0f;
                fogTarget = new Color(0.005f, 0.005f, 0.006f);
                fogDensity = 0.06f;
            }
            else
            {
                target = Mathf.Lerp(0.012f, 0.035f, dayK);
                fogTarget = new Color(0.012f, 0.013f, 0.015f);
                fogDensity = 0.04f;
            }
            ambient = Mathf.MoveTowards(ambient, target, dt * 0.15f);
            fogCol = Color.Lerp(fogCol, fogTarget, dt * 2f);
            float a = ambient + (outdoor ? flash * 0.3f : flash * 0.03f);
            RenderSettings.ambientLight = new Color(a * 0.9f, a * 0.95f, a * 1.05f);
            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, fogDensity, dt * 2f);
            g.Cam.backgroundColor = fogCol;
            AudioManager.I.OutdoorAmount = Mathf.MoveTowards(AudioManager.I.OutdoorAmount, outdoor ? 1f : 0f, dt * 1.5f);

            // rain follows the camera, only emits outdoors
            rain.transform.position = camPos + Vector3.up * 14f + g.Cam.transform.forward * 6f;
            var em = rain.emission;
            em.enabled = outdoor;

            // lightning
            flash = Mathf.MoveTowards(flash, 0f, dt * 12f);
            if (g.State == GameState.Playing || g.State == GameState.Menu)
            {
                lightningT -= dt;
                if (lightningT <= 0)
                {
                    lightningT = Random.Range(25f, 80f) * (IsDay ? 2f : 1f);
                    flash = 2.5f;
                    thunderT = Random.Range(0.6f, 2.5f);
                }
                if (thunderT > 0)
                {
                    thunderT -= dt;
                    if (thunderT < 0.15f && thunderT > 0.1f) flash = 1.6f;
                    if (thunderT <= 0) AudioManager.I.Thunder();
                }
            }
        }

        /// <summary>Call after changing T directly (loading a save) so no "new day" is announced.</summary>
        public void SyncDay() { lastDay = IsDay; }

        public float DayFactor()
        {
            // smooth transitions at dawn (T~600) and dusk (T~0/1200)
            float k;
            if (T < Phase) k = Mathf.Clamp01((T - (Phase - 40f)) / 40f);
            else k = Mathf.Clamp01((Phase * 2f - T) / 40f);
            return Mathf.SmoothStep(0, 1, k);
        }
    }
}
