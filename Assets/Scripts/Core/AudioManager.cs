using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace S6D
{
    public enum MusicMode { None, Menu, Explore, Creepy, Chase, Boss }

    /// <summary>Ambience (wind + rain), music layers, 3D one-shots and the player's breathing/heartbeat.</summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager I;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, int> variants = new Dictionary<string, int>();
        public static bool Ready;

        AudioSource musicA, musicB, wind, rain, rainIndoor, thunder, breathCalm, breathStress, heart;
        AudioLowPassFilter thunderMuffle;
        bool aActive = true;
        MusicMode mode = MusicMode.None;
        readonly List<AudioSource> pool = new List<AudioSource>();
        int poolIdx;
        public float OutdoorAmount = 1f; // 1 = outside, 0 = inside
        public float Stress01;
        public bool PlayerSoundsOn;
        float musicDuck = 1f;

        public static IEnumerator Prepare(Action<float> progress)
        {
            var names = new List<string>(ProcAudio.Gen.Keys);
            int i = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var n in names)
            {
                i++;
                if (clips.ContainsKey(n)) continue;
                var c = Resources.Load<AudioClip>("Audio/" + n);
                if (c == null) c = ProcAudio.Build(n);
                clips[n] = c;
                int us = n.LastIndexOf('_');
                if (us > 0 && int.TryParse(n.Substring(us + 1), out _))
                {
                    string b = n.Substring(0, us);
                    variants[b] = variants.TryGetValue(b, out var k) ? k + 1 : 1;
                }
                progress?.Invoke(i / (float)names.Count);
                if (watch.ElapsedMilliseconds > 30) { watch.Restart(); yield return null; }
            }
            // Variants from Resources: "thunder_0", "thunder_1"... or more steps than the placeholder has.
            // If any "<base>_0" file exists, the files decide how many variants there are.
            var bases = new HashSet<string>();
            foreach (var n in names)
            {
                int us = n.LastIndexOf('_');
                bases.Add(us > 0 && int.TryParse(n.Substring(us + 1), out _) ? n.Substring(0, us) : n);
            }
            foreach (var b in bases)
            {
                int k = 0;
                AudioClip c;
                while ((c = Resources.Load<AudioClip>("Audio/" + b + "_" + k)) != null) { clips[b + "_" + k] = c; k++; }
                if (k > 0) variants[b] = k;
            }
            Ready = true;
        }

        static readonly Dictionary<string, int> lastVariant = new Dictionary<string, int>();

        public static AudioClip Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (variants.TryGetValue(name, out var cnt))
            {
                // random variant, but never the same one twice in a row
                int v = UnityEngine.Random.Range(0, cnt);
                if (cnt > 1 && lastVariant.TryGetValue(name, out var last) && v == last) v = (v + 1 + UnityEngine.Random.Range(0, cnt - 1)) % cnt;
                lastVariant[name] = v;
                name = name + "_" + v;
            }
            if (clips.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>("Audio/" + name);
            clips[name] = c;
            return c;
        }

        void Awake()
        {
            I = this;
            musicA = NewSource("MusicA", true);
            musicB = NewSource("MusicB", true);
            wind = NewSource("Wind", true);
            rain = NewSource("Rain", true);
            rainIndoor = NewSource("RainIndoor", true);
            thunder = NewSource("Thunder", false);
            thunder.volume = 1f;
            thunderMuffle = thunder.gameObject.AddComponent<AudioLowPassFilter>();
            breathCalm = NewSource("BreathCalm", true);
            breathStress = NewSource("BreathStress", true);
            heart = NewSource("Heart", true);
            for (int i = 0; i < 28; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(transform);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.dopplerLevel = 0f;
                pool.Add(s);
            }
        }

        void OnDestroy() { if (I == this) I = null; }

        AudioSource NewSource(string n, bool loop)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform);
            var s = go.AddComponent<AudioSource>();
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = 0f;
            return s;
        }

        public void StartAmbience()
        {
            Begin(wind, "wind");
            Begin(rain, "rain");
            Begin(rainIndoor, "rain_indoor");
            Begin(breathCalm, "breath_calm");
            Begin(breathStress, "breath_stress");
            Begin(heart, "heartbeat");
        }

        void Begin(AudioSource s, string clip)
        {
            s.clip = Get(clip);
            if (s.clip != null && !s.isPlaying) s.Play();
        }

        public void SetMusic(MusicMode m)
        {
            if (m == mode) return;
            mode = m;
            string clip = m switch
            {
                MusicMode.Menu => "music_menu",
                MusicMode.Explore => "music_explore",
                MusicMode.Creepy => "music_creepy",
                MusicMode.Chase => "music_chase",
                MusicMode.Boss => "music_boss",
                _ => null
            };
            var next = aActive ? musicB : musicA;
            aActive = !aActive;
            if (clip != null)
            {
                next.clip = Get(clip);
                next.volume = 0f;
                next.Play();
            }
            else next.Stop();
        }

        public MusicMode Music => mode;

        public void DuckMusic(float amount) { musicDuck = amount; }

        void Update()
        {
            AudioListener.volume = Settings.Master;
            var cur = aActive ? musicA : musicB;
            var old = aActive ? musicB : musicA;
            float target = mode == MusicMode.None ? 0f : Settings.Music * (mode == MusicMode.Chase || mode == MusicMode.Boss ? 0.75f : 0.5f) * musicDuck;
            float dt = Time.unscaledDeltaTime;
            cur.volume = Mathf.MoveTowards(cur.volume, target, dt * (mode == MusicMode.Chase ? 1.2f : 0.35f));
            old.volume = Mathf.MoveTowards(old.volume, 0f, dt * 0.5f);
            if (old.volume <= 0f && old.isPlaying) old.Stop();

            // outside: full rain + wind. Inside: rain drumming on the roof, distant wind, muffled thunder.
            float o = OutdoorAmount;
            wind.volume = Mathf.Lerp(0.15f, 0.55f, o);
            rain.volume = Mathf.Lerp(0.03f, 0.6f, o);
            rainIndoor.volume = Mathf.Lerp(0.4f, 0f, o);
            thunderMuffle.cutoffFrequency = Mathf.Lerp(650f, 22000f, o * o);
            float s = PlayerSoundsOn ? Stress01 : 0f;
            breathCalm.volume = PlayerSoundsOn ? Mathf.Clamp01(0.25f - s) * 0.6f : 0f;
            breathStress.volume = Mathf.Clamp01((s - 0.25f) * 1.6f) * 0.8f;
            breathStress.pitch = 1f + s * 0.25f;
            heart.volume = Mathf.Clamp01((s - 0.4f) * 2f) * 0.9f;
            heart.pitch = 1f + s * 0.6f;
        }

        public void Play2D(string name, float vol = 1f, float pitch = 1f)
        {
            var c = Get(name);
            if (c == null) return;
            var s = NextPooled();
            s.transform.position = Vector3.zero;
            s.spatialBlend = 0f;
            s.pitch = pitch;
            s.volume = vol;
            s.clip = c;
            s.Play();
        }

        /// <summary>Thunder clap: loud and clear outdoors, low and muffled through the walls indoors.</summary>
        public void Thunder()
        {
            var c = Get("thunder");
            if (c == null) return;
            thunder.pitch = UnityEngine.Random.Range(0.9f, 1.05f);
            thunder.PlayOneShot(c, Mathf.Lerp(0.6f, 1f, OutdoorAmount));
        }

        public AudioSource PlayAt(string name, Vector3 pos, float vol = 1f, float maxDist = 30f, float pitch = 1f, float minDist = 1.5f)
        {
            var c = Get(name);
            if (c == null) return null;
            var s = NextPooled();
            s.transform.position = pos;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDist;
            s.maxDistance = maxDist;
            s.pitch = pitch;
            s.volume = vol;
            s.clip = c;
            s.Play();
            return s;
        }

        AudioSource NextPooled()
        {
            for (int i = 0; i < pool.Count; i++)
            {
                poolIdx = (poolIdx + 1) % pool.Count;
                if (!pool[poolIdx].isPlaying) return pool[poolIdx];
            }
            poolIdx = (poolIdx + 1) % pool.Count;
            return pool[poolIdx];
        }

        /// <summary>A looping 3D sound attached to an object (chainsaw, buzzing lamp, machine).</summary>
        public static AudioSource Loop3D(GameObject owner, string name, float vol, float maxDist, float minDist = 1.5f)
        {
            var s = owner.AddComponent<AudioSource>();
            s.clip = Get(name);
            s.loop = true;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDist;
            s.maxDistance = maxDist;
            s.volume = vol;
            s.dopplerLevel = 0f;
            s.playOnAwake = false;
            if (s.clip != null)
            {
                s.time = UnityEngine.Random.Range(0f, s.clip.length * 0.9f);
                s.Play();
            }
            return s;
        }
    }
}
