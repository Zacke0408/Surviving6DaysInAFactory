using System;
using System.Collections.Generic;
using UnityEngine;

namespace S6D
{
    /// <summary>
    /// Procedurally synthesised placeholder sounds and music.
    /// Any clip can be replaced by putting an AudioClip with the same name in Assets/Resources/Audio/.
    /// </summary>
    public static class ProcAudio
    {
        public const int SR = 32000;
        const float TAU = Mathf.PI * 2f;
        static System.Random rng = new System.Random(1);
        static float R() => (float)rng.NextDouble() * 2f - 1f;
        static float R01() => (float)rng.NextDouble();
        static float[] B(float sec) => new float[Mathf.CeilToInt(sec * SR)];

        // ------------------------------------------------------------------ DSP helpers
        class LP
        {
            float y, a;
            public LP(float fc) { Set(fc); }
            public void Set(float fc) { a = 1f - Mathf.Exp(-TAU * Mathf.Clamp(fc, 5f, SR * 0.45f) / SR); }
            public float P(float x) { y += a * (x - y); return y; }
        }

        class HP
        {
            readonly LP lp;
            public HP(float fc) { lp = new LP(fc); }
            public float P(float x) => x - lp.P(x);
        }

        class BP
        {
            float b0, b2, a1, a2, x1, x2, y1, y2, q;
            public BP(float f, float q) { this.q = q; Set(f); }
            public void Set(float f)
            {
                float w0 = TAU * Mathf.Clamp(f, 20f, SR * 0.45f) / SR;
                float alpha = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + alpha;
                b0 = alpha / a0; b2 = -alpha / a0; a1 = -2f * Mathf.Cos(w0) / a0; a2 = (1f - alpha) / a0;
            }
            public float P(float x)
            {
                float y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase)) - 1f;
        static float Sq(float phase) => (phase - Mathf.Floor(phase)) < 0.5f ? 1f : -1f;
        static float Env(float t, float att, float dec) => t < 0 ? 0 : (t < att ? t / att : Mathf.Exp(-(t - att) * dec));

        static void Normalize(float[] d, float peak)
        {
            float m = 0.0001f;
            for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
            float k = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        static float[] Loopify(float[] d, float fadeSec)
        {
            int f = Mathf.Min((int)(fadeSec * SR), d.Length / 3);
            int n = d.Length - f;
            var o = new float[n];
            Array.Copy(d, o, n);
            for (int i = 0; i < f; i++)
            {
                float k = i / (float)f;
                o[i] = d[i] * k + d[n + i] * (1f - k);
            }
            return o;
        }

        /// <summary>Wrap the tail of a buffer around to its start (perfect loops for music).</summary>
        static float[] Wrap(float[] d, int loopLen)
        {
            var o = new float[loopLen];
            for (int i = 0; i < d.Length; i++) o[i % loopLen] += d[i];
            return o;
        }

        static void Verb(float[] d, float mix, float fb)
        {
            float[] delays = { 0.0297f, 0.0371f, 0.0411f, 0.0437f, 0.0533f };
            var wet = new float[d.Length];
            foreach (var ds in delays)
            {
                int dl = (int)(ds * SR * 1.6f);
                var buf = new float[dl];
                int p = 0;
                float lpState = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float o = buf[p];
                    lpState += 0.4f * (o - lpState);
                    buf[p] = d[i] + lpState * fb;
                    p = (p + 1) % dl;
                    wet[i] += o;
                }
            }
            for (int i = 0; i < d.Length; i++) d[i] = d[i] * (1f - mix * 0.5f) + wet[i] * mix * 0.25f;
        }

        static void Add(float[] d, float startSec, float[] src, float gain)
        {
            int s = (int)(startSec * SR);
            for (int i = 0; i < src.Length && s + i < d.Length; i++) if (s + i >= 0) d[s + i] += src[i] * gain;
        }

        // ------------------------------------------------------------------ building blocks
        static float[] Thump(float freq, float dur, float decay, float noiseAmt)
        {
            var d = B(dur);
            var lp = new LP(900);
            float ph = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR;
                float f = freq * (1f + 1.5f * Mathf.Exp(-t * 40f));
                ph += f / SR;
                d[i] = Mathf.Sin(TAU * ph) * Mathf.Exp(-t * decay) + lp.P(R()) * noiseAmt * Mathf.Exp(-t * decay * 2f);
            }
            return d;
        }

        static float[] Ring(float[] partials, float dur, float decay, float amp)
        {
            var d = B(dur);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR, s = 0;
                for (int k = 0; k < partials.Length; k++) s += Mathf.Sin(TAU * partials[k] * t + k) * Mathf.Exp(-t * decay * (1f + k * 0.3f));
                d[i] = s * amp / partials.Length;
            }
            return d;
        }

        static float[] NoiseBurst(float dur, float decay, float lpF, float hpF)
        {
            var d = B(dur);
            var lp = new LP(lpF);
            var hp = new HP(hpF);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR;
                d[i] = hp.P(lp.P(R())) * Mathf.Exp(-t * decay);
            }
            return d;
        }

        static float[] Tone(float f, float dur, float att, float dec, bool square = false)
        {
            var d = B(dur);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR;
                float s = square ? Sq(f * t) * 0.5f : Mathf.Sin(TAU * f * t);
                d[i] = s * Env(t, att, dec);
            }
            return d;
        }

        // Formant "speech" for robot monster voices.
        struct Seg { public char cons; public float f1a, f2a, f1b, f2b, dur; public Seg(char c, float a1, float a2, float b1, float b2, float d) { cons = c; f1a = a1; f2a = a2; f1b = b1; f2b = b2; dur = d; } }

        static float[] Speak(Seg[] segs, float f0)
        {
            float total = 0.4f;
            foreach (var s in segs) total += s.dur + 0.04f;
            var d = B(total);
            var bp1 = new BP(500, 6);
            var bp2 = new BP(1500, 8);
            var hiss = new HP(3500);
            int pos = (int)(0.05f * SR);
            float ph = 0;
            for (int si = 0; si < segs.Length; si++)
            {
                var s = segs[si];
                int len = (int)(s.dur * SR);
                for (int i = 0; i < len && pos + i < d.Length; i++)
                {
                    float k = i / (float)len;
                    if ((i & 31) == 0)
                    {
                        bp1.Set(Mathf.Lerp(s.f1a, s.f1b, k));
                        bp2.Set(Mathf.Lerp(s.f2a, s.f2b, k));
                    }
                    float fq = f0 * (1.1f - 0.25f * ((pos + i) / (float)d.Length)) * (1f + 0.02f * Mathf.Sin(i * 0.003f));
                    ph += fq / SR;
                    float src = Saw(ph);
                    float consAmt = 0f;
                    float cl = 0.07f * SR;
                    if (s.cons == 's' && i < cl * 1.6f) consAmt = 1f;
                    if (s.cons == 'f' && i < cl) consAmt = 0.6f;
                    if (s.cons == 'k' && i < cl * 0.4f) consAmt = 1.2f;
                    if (s.cons == 'n' && i < cl) src *= 0.4f;
                    float voicedEnv = Mathf.Clamp01(k * 8f) * Mathf.Clamp01((1f - k) * 6f);
                    float v = (bp1.P(src) * 1.2f + bp2.P(src) * 0.8f) * voicedEnv * (consAmt > 0 ? 0.3f : 1f);
                    float c = hiss.P(R()) * consAmt * 0.5f;
                    d[pos + i] = v + c;
                }
                pos += len + (int)(0.04f * SR);
            }
            // robot / infected treatment: ring mod + distortion + sub growl
            var lp = new LP(180);
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)SR;
                float x = d[i] * (0.65f + 0.35f * Mathf.Sin(TAU * 55f * t));
                x = (float)Math.Tanh(x * 3f);
                d[i] = x + lp.P(R()) * Mathf.Abs(x) * 2.5f;
            }
            Verb(d, 0.35f, 0.5f);
            Normalize(d, 0.95f);
            return d;
        }

        // ------------------------------------------------------------------ catalogue
        public static readonly Dictionary<string, Func<float[]>> Gen = new Dictionary<string, Func<float[]>>();
        public static readonly Dictionary<string, bool> Loops = new Dictionary<string, bool>();

        static void Def(string n, Func<float[]> f, bool loop = false) { Gen[n] = f; Loops[n] = loop; }

        static ProcAudio()
        {
            // ---------- ambience
            Def("wind", () =>
            {
                var d = B(12.5f);
                float b = 0;
                var lp = new LP(450);
                var bp = new BP(900, 6);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    b = (b + 0.02f * R()) / 1.02f;
                    float gust = 0.55f + 0.25f * Mathf.Sin(TAU * 0.08f * t) + 0.2f * Mathf.Sin(TAU * 0.21f * t + 1f) + 0.1f * Mathf.Sin(TAU * 0.37f * t);
                    if ((i & 63) == 0) bp.Set(700f + 350f * Mathf.Sin(TAU * 0.11f * t));
                    float whistle = bp.P(R()) * 0.3f * Mathf.Max(0, Mathf.Sin(TAU * 0.05f * t + 2f));
                    d[i] = lp.P(b * 3.5f) * gust + whistle * gust;
                }
                d = Loopify(d, 0.5f);
                Normalize(d, 0.6f);
                return d;
            }, true);

            Def("rain", () =>
            {
                var d = B(8.4f);
                var hp = new HP(1100);
                var lp = new LP(7000);
                for (int i = 0; i < d.Length; i++) d[i] = lp.P(hp.P(R())) * 0.3f;
                int drops = (int)(8.4f * 350f);
                for (int k = 0; k < drops; k++)
                {
                    int s = (int)(R01() * d.Length);
                    float f = 1800f + R01() * 3500f, a = 0.05f + R01() * 0.25f;
                    for (int i = 0; i < 0.025f * SR && s + i < d.Length; i++)
                        d[s + i] += Mathf.Sin(TAU * f * i / SR) * a * Mathf.Exp(-i / (float)SR * 250f);
                }
                d = Loopify(d, 0.4f);
                Normalize(d, 0.5f);
                return d;
            }, true);

            Def("rain_indoor", () =>
            {
                // the rain heard through a metal roof: same noise, muffled
                var d = Gen["rain"]();
                var lp = new LP(900);
                for (int i = 0; i < d.Length; i++) d[i] = lp.P(d[i]);
                d = Loopify(d, 0.4f);
                Normalize(d, 0.5f);
                return d;
            }, true);

            Def("thunder", () =>
            {
                var d = B(6f);
                float b = 0;
                var lp = new LP(160);
                var hp = new HP(800);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    b = (b + 0.02f * R()) / 1.02f;
                    float swell = 0.6f + 0.4f * Mathf.Sin(TAU * 0.7f * t + Mathf.Sin(t * 3f));
                    d[i] = lp.P(b * 6f) * Env(t, 0.15f, 0.6f) * swell + hp.P(R()) * Mathf.Exp(-t * 7f) * 0.4f;
                }
                Normalize(d, 0.9f);
                return d;
            });

            Def("buzz", () =>
            {
                var d = B(2f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] = Mathf.Sin(TAU * 100f * t) * 0.5f + Mathf.Sin(TAU * 200f * t) * 0.25f + Mathf.Sin(TAU * 300f * t) * 0.12f + Saw(120f * t) * 0.08f;
                }
                for (int k = 0; k < 14; k++)
                {
                    int s = (int)(R01() * (d.Length - 2000));
                    for (int i = 0; i < 600; i++) d[s + i] += R() * 0.6f * Mathf.Exp(-i / 150f);
                }
                Normalize(d, 0.35f);
                return d;
            }, true);

            // ---------- footsteps
            for (int v = 0; v < 4; v++)
            {
                int vv = v;
                Def("step_concrete_" + v, () =>
                {
                    var d = Thump(70f + vv * 8f, 0.25f, 40f, 0f);
                    Add(d, 0f, NoiseBurst(0.2f, 35f, 1600f + vv * 300f, 200f), 0.9f);
                    Normalize(d, 0.6f);
                    return d;
                });
                Def("step_gravel_" + v, () =>
                {
                    var d = Thump(60f + vv * 6f, 0.2f, 45f, 0f);
                    for (int c = 0; c < 6; c++) Add(d, c * 0.025f + R01() * 0.02f, NoiseBurst(0.06f, 70f, 2200f + vv * 400f + R01() * 800f, 900f), 0.6f);
                    Normalize(d, 0.6f);
                    return d;
                });
                Def("step_metal_" + v, () =>
                {
                    var d = Thump(80f, 0.35f, 40f, 0f);
                    Add(d, 0f, NoiseBurst(0.2f, 40f, 2500f, 300f), 0.7f);
                    Add(d, 0f, Ring(new[] { 420f + vv * 40f, 713f, 1190f + vv * 70f }, 0.35f, 12f, 0.5f), 1f);
                    Normalize(d, 0.6f);
                    return d;
                });
            }
            for (int v = 0; v < 3; v++)
            {
                int vv = v;
                Def("step_heavy_" + v, () =>
                {
                    var d = Thump(46f + vv * 4f, 0.8f, 9f, 0.6f);
                    Add(d, 0.01f, Ring(new[] { 210f + vv * 15f, 347f, 523f, 891f + vv * 30f }, 0.7f, 6f, 0.6f), 1f);
                    Normalize(d, 0.9f);
                    return d;
                });
                Def("step_skitter_" + v, () =>
                {
                    var d = B(0.25f);
                    for (int c = 0; c < 4; c++) Add(d, c * 0.045f + R01() * 0.02f, NoiseBurst(0.04f, 120f, 5000f, 1500f), 0.8f);
                    Normalize(d, 0.5f);
                    return d;
                });
                Def("step_robot_" + v, () =>
                {
                    var d = Thump(90f, 0.4f, 25f, 0.2f);
                    Add(d, 0f, Ring(new[] { 520f + vv * 50f, 860f, 1330f }, 0.3f, 18f, 0.4f), 1f);
                    float ph = 0;
                    for (int i = 0; i < d.Length; i++)
                    {
                        float t = i / (float)SR;
                        ph += (600f + 900f * t) / SR;
                        d[i] += Mathf.Sin(TAU * ph) * 0.08f * Mathf.Exp(-t * 6f);
                    }
                    Normalize(d, 0.55f);
                    return d;
                });
            }

            // ---------- doors & world
            Def("door_open", () =>
            {
                var d = B(1.2f);
                var b1 = new BP(600, 5);
                var b2 = new BP(1400, 8);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float rate = 40f + 30f * Mathf.Sin(TAU * 1.3f * t) + R() * 10f;
                    float prev = ph;
                    ph += rate / SR;
                    float imp = Mathf.Floor(ph) != Mathf.Floor(prev) ? 1f : 0f;
                    if ((i & 63) == 0) { b1.Set(500f + 400f * t); b2.Set(1300f + 600f * t); }
                    d[i] = (b1.P(imp) + b2.P(imp) * 0.6f) * Mathf.Sin(Mathf.PI * t / 1.2f);
                }
                Normalize(d, 0.7f);
                return d;
            });
            Def("door_slam", () =>
            {
                var d = Thump(55f, 1.6f, 8f, 0.9f);
                Add(d, 0f, Ring(new[] { 180f, 290f, 441f, 677f }, 1.5f, 4f, 0.6f), 1f);
                Verb(d, 0.4f, 0.6f);
                Normalize(d, 0.95f);
                return d;
            });
            Def("bang", () =>
            {
                var d = Thump(60f, 0.9f, 10f, 1f);
                Add(d, 0f, Ring(new[] { 150f, 233f, 397f, 610f, 950f }, 0.9f, 6f, 0.9f), 1f);
                Verb(d, 0.45f, 0.6f);
                Normalize(d, 1f);
                return d;
            });
            Def("gate", () =>
            {
                var d = Thump(45f, 2.2f, 5f, 1f);
                Add(d, 0f, Ring(new[] { 120f, 211f, 333f, 512f, 788f }, 2.2f, 2.5f, 0.9f), 1f);
                for (int c = 0; c < 8; c++) Add(d, 0.2f + c * 0.12f, Ring(new[] { 1800f + c * 90f, 2700f }, 0.1f, 40f, 0.3f), 1f);
                Verb(d, 0.5f, 0.7f);
                Normalize(d, 1f);
                return d;
            });
            Def("valve", () =>
            {
                var d = B(1.3f);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += (1100f + 250f * Mathf.Sin(TAU * 9f * t) + R() * 80f) / SR;
                    d[i] = Mathf.Sin(TAU * ph) * 0.3f * Mathf.Sin(Mathf.PI * t / 1.3f);
                }
                Add(d, 0f, Ring(new[] { 300f, 470f, 820f }, 0.5f, 10f, 0.8f), 1f);
                Normalize(d, 0.7f);
                return d;
            });
            Def("steam", () =>
            {
                var d = B(2.8f);
                var hp = new HP(1800);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] = hp.P(R()) * Env(t, 0.05f, 0.9f) * (0.8f + 0.2f * Mathf.Sin(t * 40f));
                }
                Normalize(d, 0.9f);
                return d;
            });
            Def("power_on", () =>
            {
                var d = B(3f);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float f = Mathf.Lerp(35f, 100f, Mathf.Clamp01(t / 1.8f));
                    ph += f / SR;
                    d[i] = (Mathf.Sin(TAU * ph) + 0.4f * Mathf.Sin(TAU * ph * 2f) + 0.2f * Saw(ph * 3f)) * Mathf.Clamp01(t * 2f) * Mathf.Clamp01((3f - t) * 1.5f) * 0.5f;
                }
                Add(d, 0f, Thump(60f, 0.6f, 12f, 1f), 1f);
                Normalize(d, 0.9f);
                return d;
            });
            Def("machine_rumble", () =>
            {
                var d = B(4f);
                var lp = new LP(200);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] = lp.P(R()) * 2f + Mathf.Sin(TAU * 50f * t) * 0.3f + Saw(25f * t) * 0.15f;
                }
                d = Loopify(d, 0.3f);
                Normalize(d, 0.6f);
                return d;
            }, true);

            // ---------- creatures
            Def("scream_far", () =>
            {
                var d = B(3.2f);
                var f1 = new BP(850, 5); var f2 = new BP(1250, 6); var f3 = new BP(2700, 8);
                var lp = new LP(2500);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float f0 = 480f + 380f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 2.4f)) + 25f * Mathf.Sin(TAU * 6f * t);
                    ph += f0 / SR;
                    float s = Saw(ph);
                    float env = Mathf.Clamp01(t / 0.2f) * Mathf.Clamp01((2.6f - t) / 0.5f);
                    d[i] = lp.P(f1.P(s) + f2.P(s) * 0.8f + f3.P(s) * 0.4f) * env;
                }
                Verb(d, 0.8f, 0.75f);
                Normalize(d, 0.8f);
                return d;
            });
            Def("laugh", () =>
            {
                var d = B(2.6f);
                var f1 = new BP(650, 4); var f2 = new BP(2100, 6);
                var hp = new HP(2000);
                float ph = 0;
                for (int s = 0; s < 11; s++)
                {
                    int start = (int)((0.05f + s * 0.18f + R01() * 0.03f) * SR);
                    float pitch = 430f - s * 14f + R() * 30f;
                    for (int i = 0; i < 0.14f * SR && start + i < d.Length; i++)
                    {
                        float t = i / (float)SR;
                        ph += pitch * (1f + 0.15f * Mathf.Sin(TAU * 30f * t)) / SR;
                        float src = Saw(ph);
                        float aspir = t < 0.03f ? hp.P(R()) * 0.6f : 0f;
                        float env = Mathf.Clamp01((t - 0.02f) * 40f) * Mathf.Clamp01((0.14f - t) * 25f);
                        d[start + i] += (f1.P(src) + f2.P(src) * 0.7f) * env + aspir;
                    }
                }
                Verb(d, 0.4f, 0.6f);
                Normalize(d, 0.8f);
                return d;
            });
            Def("growl", () =>
            {
                var d = B(2.3f);
                var lp = new LP(300);
                var bp = new BP(320, 3);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float trem = 0.6f + 0.4f * Mathf.Sin(TAU * 13f * t);
                    d[i] = (Mathf.Sin(TAU * 55f * t) * 0.6f + lp.P(R()) * 2f * trem + bp.P(Saw(68f * t + 0.3f * Mathf.Sin(t * 20f))) * 1.5f) * Mathf.Sin(Mathf.PI * t / 2.3f);
                }
                Normalize(d, 0.85f);
                return d;
            });
            Def("roar", () =>
            {
                var d = B(3.2f);
                var lp = new LP(300);
                var bp = new BP(1500, 3);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += Mathf.Lerp(250f, 800f, Mathf.Sin(Mathf.PI * t / 3.2f)) / SR;
                    float env = Env(t, 0.2f, 0.7f);
                    float x = Mathf.Sin(TAU * 50f * t) * 0.6f + lp.P(R()) * 2.5f + bp.P(Saw(ph)) * 1.2f;
                    d[i] = (float)Math.Tanh(x * 2f) * env;
                }
                Verb(d, 0.5f, 0.7f);
                Normalize(d, 1f);
                return d;
            });
            Def("screech", () =>
            {
                var d = B(1.3f);
                var hp = new HP(1500);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float fm = Mathf.Sin(TAU * 2200f * t + 4f * Mathf.Sin(TAU * 330f * t));
                    float x = fm * 0.7f + hp.P(R()) * 0.6f + Saw(170f * t) * 0.3f;
                    d[i] = (float)Math.Tanh(x * 4f) * Env(t, 0.01f, 2.2f);
                }
                Normalize(d, 1f);
                return d;
            });
            Def("monster_breath", () =>
            {
                var d = B(2.4f);
                var bp = new BP(300, 1.5f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float env = Mathf.Max(0, Mathf.Sin(TAU * t / 2.4f));
                    d[i] = (bp.P(R()) * 2f + Mathf.Sin(TAU * 45f * t) * 0.3f) * env;
                }
                Normalize(d, 0.7f);
                return d;
            });
            Def("chainsaw", () =>
            {
                var d = B(1.7f);
                var hp = new HP(500);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += (92f + 6f * Mathf.Sin(TAU * 7f * t) + R() * 4f) / SR;
                    d[i] = (float)Math.Tanh(Saw(ph) * 3f) * 0.7f + hp.P(R()) * 0.3f;
                }
                d = Loopify(d, 0.2f);
                Normalize(d, 0.7f);
                return d;
            }, true);
            Def("chainsaw_sputter", () =>
            {
                var d = B(1.8f);
                float[] starts = { 0f, 0.27f, 0.41f, 0.78f, 1.12f, 1.35f };
                foreach (var s in starts)
                {
                    var c = B(0.14f);
                    float ph = 0;
                    for (int i = 0; i < c.Length; i++)
                    {
                        float t = i / (float)SR;
                        ph += (60f + R() * 10f) / SR;
                        c[i] = (float)Math.Tanh(Saw(ph) * 4f) * Mathf.Sin(Mathf.PI * t / 0.14f);
                    }
                    Add(d, s, c, 0.8f);
                }
                Normalize(d, 0.7f);
                return d;
            });

            // ---------- player
            Def("breath_calm", () =>
            {
                var d = B(3.2f);
                var bp = new BP(900, 1.5f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float inh = t < 1.2f ? Mathf.Sin(Mathf.PI * t / 1.2f) : 0f;
                    float exh = t > 1.4f && t < 3f ? Mathf.Sin(Mathf.PI * (t - 1.4f) / 1.6f) : 0f;
                    if ((i & 63) == 0) bp.Set(inh > 0 ? 1400f : 800f);
                    d[i] = bp.P(R()) * (inh * 0.6f + exh);
                }
                Normalize(d, 0.35f);
                return d;
            }, true);
            Def("breath_stress", () =>
            {
                var d = B(1.3f);
                var bp = new BP(1200, 1.5f);
                var vb = new BP(600, 4);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float inh = t < 0.45f ? Mathf.Sin(Mathf.PI * t / 0.45f) : 0f;
                    float exh = t > 0.55f && t < 1.2f ? Mathf.Sin(Mathf.PI * (t - 0.55f) / 0.65f) : 0f;
                    d[i] = bp.P(R()) * (inh + exh * 0.9f) + vb.P(Saw(135f * t)) * exh * 0.5f;
                }
                Normalize(d, 0.7f);
                return d;
            }, true);
            Def("heartbeat", () =>
            {
                var d = B(0.9f);
                Add(d, 0f, Thump(55f, 0.3f, 18f, 0.1f), 1f);
                Add(d, 0.28f, Thump(48f, 0.3f, 22f, 0.1f), 0.7f);
                Normalize(d, 0.8f);
                return d;
            }, true);
            Def("hurt", () =>
            {
                var d = Thump(80f, 0.45f, 15f, 0.5f);
                var vb = new BP(500, 3);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] += vb.P(Saw((125f - t * 40f) * t)) * Env(t, 0.03f, 8f) * 1.5f;
                }
                Normalize(d, 0.8f);
                return d;
            });
            Def("gasp", () =>
            {
                var d = B(0.7f);
                var bp = new BP(1500, 1.2f);
                var vb = new BP(800, 4);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += (220f + 120f * t) / SR;
                    d[i] = (bp.P(R()) + vb.P(Saw(ph)) * 0.8f) * Env(t, 0.05f, 4f);
                }
                Normalize(d, 0.9f);
                return d;
            });
            Def("stomp", () => { var d = Thump(55f, 0.5f, 10f, 1f); Normalize(d, 1f); return d; });
            Def("kick", () => { var d = Thump(90f, 0.3f, 20f, 0.8f); Add(d, 0, NoiseBurst(0.2f, 15f, 3000f, 800f), 0.4f); Normalize(d, 0.9f); return d; });

            // ---------- weapons
            Def("gun_pistol", () =>
            {
                var d = NoiseBurst(0.9f, 40f, 9000f, 100f);
                Add(d, 0f, Thump(70f, 0.6f, 14f, 0f), 1.2f);
                Verb(d, 0.5f, 0.6f);
                Normalize(d, 1f);
                return d;
            });
            Def("gun_rifle", () =>
            {
                var d = NoiseBurst(1.3f, 22f, 7000f, 60f);
                Add(d, 0f, Thump(52f, 1f, 8f, 0f), 1.5f);
                Verb(d, 0.6f, 0.7f);
                Normalize(d, 1f);
                return d;
            });
            Def("gun_ak", () =>
            {
                var d = NoiseBurst(0.45f, 45f, 8000f, 120f);
                Add(d, 0f, Thump(65f, 0.35f, 18f, 0f), 1.1f);
                Verb(d, 0.35f, 0.5f);
                Normalize(d, 0.95f);
                return d;
            });
            Def("gun_empty", () => { var d = Ring(new[] { 3000f, 4100f }, 0.1f, 150f, 1f); Normalize(d, 0.5f); return d; });
            Def("reload", () =>
            {
                var d = B(0.8f);
                Add(d, 0.05f, Ring(new[] { 2200f, 3300f }, 0.1f, 80f, 1f), 1f);
                Add(d, 0.5f, Ring(new[] { 1800f, 2900f, 4100f }, 0.15f, 60f, 1f), 1f);
                Normalize(d, 0.6f);
                return d;
            });
            Def("punch", () => { var d = Thump(90f, 0.25f, 30f, 0.8f); Normalize(d, 0.8f); return d; });
            Def("swish", () =>
            {
                var d = B(0.3f);
                var bp = new BP(1500, 2);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    if ((i & 31) == 0) bp.Set(1500f + 9000f * t);
                    d[i] = bp.P(R()) * Mathf.Sin(Mathf.PI * t / 0.3f);
                }
                Normalize(d, 0.6f);
                return d;
            });
            Def("hit_metal", () => { var d = Ring(new[] { 340f, 560f, 910f, 1450f }, 0.6f, 7f, 1f); Add(d, 0, NoiseBurst(0.05f, 80f, 6000f, 500f), 0.5f); Normalize(d, 0.8f); return d; });
            Def("hit_flesh", () =>
            {
                var d = Thump(70f, 0.35f, 20f, 0.3f);
                var lp = new LP(600);
                for (int i = 0; i < d.Length; i++) d[i] += lp.P(R()) * 2f * Env(i / (float)SR, 0.01f, 12f) * (0.5f + 0.5f * Mathf.Sin(i * 0.05f));
                Normalize(d, 0.8f);
                return d;
            });
            Def("zap", () =>
            {
                var d = B(0.45f);
                var hp = new HP(1000);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] = hp.P(R()) * (Sq(60f * t) > 0 ? 1f : 0.3f) * Env(t, 0.01f, 6f) + Saw(180f * t) * 0.2f * Env(t, 0.01f, 6f);
                }
                Normalize(d, 0.6f);
                return d;
            });

            // ---------- UI / devices
            Def("pickup", () => { var d = B(0.3f); Add(d, 0, Tone(880f, 0.1f, 0.005f, 30f), 1f); Add(d, 0.08f, Tone(1320f, 0.2f, 0.005f, 15f), 1f); Normalize(d, 0.4f); return d; });
            Def("ui_click", () => { var d = Tone(1600f, 0.05f, 0.001f, 80f); Normalize(d, 0.3f); return d; });
            Def("radio", () =>
            {
                var d = B(0.9f);
                var bp = new BP(2000, 0.7f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float gate = Mathf.PerlinNoise(t * 30f, 0f) > 0.4f ? 1f : 0.3f;
                    d[i] = bp.P(R()) * gate * 0.6f;
                }
                Add(d, 0f, Tone(1000f, 0.1f, 0.005f, 5f), 0.4f);
                Add(d, 0.75f, Tone(1250f, 0.1f, 0.005f, 5f), 0.4f);
                Normalize(d, 0.5f);
                return d;
            });
            Def("save", () =>
            {
                var d = B(1.4f);
                for (int c = 0; c < 7; c++) Add(d, c * 0.11f + R01() * 0.04f, Ring(new[] { 1500f + R01() * 900f, 2900f }, 0.06f, 90f, 1f), 0.8f);
                Add(d, 0.9f, Ring(new[] { 1760f, 3520f }, 0.5f, 6f, 1f), 0.8f);
                Normalize(d, 0.5f);
                return d;
            });
            Def("keypad_beep", () => { var d = Tone(1400f, 0.1f, 0.003f, 30f, true); Normalize(d, 0.3f); return d; });
            Def("keypad_ok", () => { var d = B(0.45f); Add(d, 0, Tone(1400f, 0.15f, 0.003f, 20f, true), 1); Add(d, 0.15f, Tone(2100f, 0.3f, 0.003f, 10f, true), 1); Normalize(d, 0.35f); return d; });
            Def("keypad_wrong", () => { var d = Tone(300f, 0.5f, 0.003f, 4f, true); Normalize(d, 0.35f); return d; });
            Def("skill_tick", () => { var d = Ring(new[] { 2000f }, 0.06f, 60f, 1f); Normalize(d, 0.3f); return d; });
            Def("skill_good", () => { var d = B(0.5f); Add(d, 0, Tone(1320f, 0.4f, 0.005f, 8f), 1); Add(d, 0.05f, Tone(1760f, 0.4f, 0.005f, 8f), 1); Normalize(d, 0.4f); return d; });
            Def("skill_fail", () =>
            {
                var d = B(0.7f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] = (Saw(220f * t) + Saw(233f * t)) * Env(t, 0.005f, 5f);
                }
                Add(d, 0, NoiseBurst(0.3f, 10f, 3000f, 200f), 0.5f);
                Normalize(d, 0.6f);
                return d;
            });
            Def("build", () =>
            {
                var d = B(2.7f);
                float[] hits = { 0.1f, 0.5f, 0.9f, 1.35f, 1.75f, 2.2f };
                foreach (var h in hits) { Add(d, h, Thump(120f, 0.3f, 25f, 0.4f), 0.6f); Add(d, h, Ring(new[] { 900f + R01() * 400f, 1700f }, 0.3f, 15f, 1f), 0.8f); }
                Normalize(d, 0.7f);
                return d;
            });
            Def("robot_beep", () => { var d = B(0.5f); Add(d, 0, Tone(900f, 0.15f, 0.005f, 10f, true), 1); Add(d, 0.18f, Tone(600f, 0.25f, 0.005f, 8f, true), 1); Normalize(d, 0.35f); return d; });
            Def("servo", () =>
            {
                var d = B(0.6f);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += (500f + 700f * Mathf.Sin(Mathf.PI * t / 0.6f)) / SR;
                    d[i] = (Mathf.Sin(TAU * ph) + Sq(ph * 0.5f) * 0.2f) * Mathf.Sin(Mathf.PI * t / 0.6f);
                }
                Normalize(d, 0.35f);
                return d;
            });
            Def("siren", () =>
            {
                var d = B(4.4f);
                float ph = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += (650f + 350f * Mathf.Sin(TAU * 0.5f * t)) / SR;
                    d[i] = Mathf.Sin(TAU * ph) * 0.7f + Mathf.Sin(TAU * ph * 2f) * 0.2f;
                }
                d = Loopify(d, 0.4f);
                Normalize(d, 0.5f);
                return d;
            }, true);
            Def("crow", () =>
            {
                var d = B(0.7f);
                var bp = new BP(1200, 2);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float env = Mathf.Max(Env(t, 0.02f, 10f), Env(t - 0.3f, 0.02f, 10f) * 0.8f);
                    d[i] = bp.P(Saw(600f * t) + R() * 0.8f) * env;
                }
                Normalize(d, 0.5f);
                return d;
            });

            // ---------- monster voices (replace with your own recordings in Resources/Audio!)
            Def("voice_iseeyou", () => Speak(new[]
            {
                new Seg(' ', 750, 1150, 300, 2200, 0.3f),
                new Seg('s', 300, 2300, 280, 2300, 0.32f),
                new Seg(' ', 280, 2200, 320, 800, 0.45f),
            }, 78f));
            Def("voice_gotyou", () => Speak(new[]
            {
                new Seg('f', 300, 2200, 300, 2200, 0.18f), new Seg('n', 700, 1200, 500, 1000, 0.22f), new Seg(' ', 400, 2000, 300, 2300, 0.2f),
                new Seg(' ', 750, 1150, 300, 2200, 0.25f), new Seg('k', 600, 900, 600, 900, 0.25f), new Seg(' ', 280, 2200, 320, 800, 0.45f),
            }, 74f));
            Def("voice_lifeover", () => Speak(new[]
            {
                new Seg('f', 300, 2200, 300, 2200, 0.18f), new Seg('n', 700, 1200, 500, 1000, 0.2f), new Seg(' ', 400, 2000, 300, 2300, 0.18f),
                new Seg(' ', 300, 800, 500, 1300, 0.22f), new Seg(' ', 400, 1900, 750, 1150, 0.28f), new Seg('s', 400, 1900, 400, 1900, 0.22f),
                new Seg(' ', 500, 900, 500, 900, 0.2f), new Seg(' ', 500, 1300, 500, 1300, 0.2f), new Seg('n', 700, 1100, 400, 800, 0.45f),
            }, 70f));
            Def("voice_killedhim", () => Speak(new[]
            {
                new Seg(' ', 750, 1150, 300, 2200, 0.22f), new Seg('f', 300, 2200, 300, 2200, 0.16f), new Seg('n', 700, 1200, 500, 1000, 0.18f),
                new Seg(' ', 400, 2000, 300, 2300, 0.18f), new Seg('k', 400, 2000, 500, 1700, 0.25f), new Seg(' ', 400, 2000, 400, 2000, 0.25f),
                new Seg('n', 700, 1100, 400, 800, 0.3f), new Seg('n', 500, 1300, 400, 2000, 0.3f), new Seg('k', 600, 1700, 600, 1700, 0.22f),
                new Seg('s', 500, 900, 500, 900, 0.25f), new Seg(' ', 300, 2200, 280, 2300, 0.4f),
            }, 66f));
            Def("voice_bossintro", () => Speak(new[]
            {
                new Seg(' ', 280, 2200, 320, 800, 0.3f), new Seg('k', 700, 1700, 400, 2000, 0.3f), new Seg(' ', 300, 800, 300, 800, 0.2f), new Seg('n', 300, 2200, 300, 2200, 0.35f),
                new Seg('n', 700, 1100, 400, 800, 0.35f), new Seg('n', 500, 1300, 400, 2000, 0.25f), new Seg('k', 600, 1700, 600, 1700, 0.25f),
                new Seg('s', 500, 900, 500, 900, 0.3f), new Seg(' ', 300, 2200, 280, 2300, 0.5f),
            }, 60f));

            // ---------- music
            Def("music_explore", () =>
            {
                float len = 32f;
                var d = B(len + 4f);
                var lp = new LP(400);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float lfo = 0.6f + 0.4f * Mathf.Sin(TAU * t / 16f);
                    float drone = Mathf.Sin(TAU * 55f * t) + Mathf.Sin(TAU * 55.4f * t) * 0.8f + Mathf.Sin(TAU * 82.4f * t) * 0.4f * lfo + Mathf.Sin(TAU * 110.3f * t) * 0.25f;
                    d[i] = lp.P(drone * 0.4f + R() * 0.05f);
                }
                float[] swells = { 5f, 13f, 21f, 28f };
                foreach (var s in swells)
                {
                    var sw = B(5f);
                    for (int i = 0; i < sw.Length; i++)
                    {
                        float t = i / (float)SR;
                        sw[i] = (Mathf.Sin(TAU * 932f * t) + Mathf.Sin(TAU * 880f * t)) * Mathf.Sin(Mathf.PI * t / 5f) * 0.06f;
                    }
                    Add(d, s, sw, 1f);
                }
                for (int k = 0; k < 9; k++) Add(d, 1.5f + k * 3.4f + R01(), Ring(new[] { 1200f + R01() * 800f, 1870f, 2960f }, 2f, 2f, 0.12f), 1f);
                Verb(d, 0.6f, 0.75f);
                d = Wrap(d, (int)(len * SR));
                Normalize(d, 0.5f);
                return d;
            }, true);
            Def("music_creepy", () =>
            {
                float len = 28.8f;
                var d = B(len + 4f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    d[i] = (Mathf.Sin(TAU * 49f * t) + Mathf.Sin(TAU * 52f * t)) * 0.18f;
                }
                float[] notes = { 659.3f, 622.3f, 523.3f, 466.2f, 440f, 349.2f, 329.6f, 311.1f };
                for (int k = 0; k < 32; k++)
                {
                    float f = notes[(k * 5 + (k / 4)) % notes.Length] * (1f + R() * 0.006f);
                    var n = B(2.5f);
                    for (int i = 0; i < n.Length; i++)
                    {
                        float t = i / (float)SR;
                        float wob = 1f + 0.004f * Mathf.Sin(TAU * 5f * t);
                        n[i] = (Mathf.Sin(TAU * f * wob * t) + 0.3f * Mathf.Sin(TAU * f * 2f * t)) * Env(t, 0.005f, 2.2f) * 0.25f;
                    }
                    Add(d, k * 0.9f, n, 1f);
                }
                Verb(d, 0.7f, 0.8f);
                d = Wrap(d, (int)(len * SR));
                Normalize(d, 0.5f);
                return d;
            }, true);
            Def("music_chase", () => Beat(140f, false));
            Loops["music_chase"] = true;
            Def("music_boss", () => Beat(152f, true));
            Loops["music_boss"] = true;
            Def("music_menu", () =>
            {
                float len = 24f;
                var d = B(len + 6f);
                float b = 0;
                var lp = new LP(300);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    b = (b + 0.02f * R()) / 1.02f;
                    d[i] = lp.P(b * 2f) * 0.5f + (Mathf.Sin(TAU * 73.4f * t) + Mathf.Sin(TAU * 77.8f * t)) * 0.08f;
                }
                for (int k = 0; k < 4; k++)
                {
                    float f = k % 2 == 0 ? 196f : 185f;
                    Add(d, k * 6f, Ring(new[] { f, f * 2f, f * 2.76f, f * 5.4f }, 5.5f, 0.6f, 0.5f), 1f);
                }
                Verb(d, 0.7f, 0.8f);
                d = Wrap(d, (int)(len * SR));
                Normalize(d, 0.5f);
                return d;
            }, true);
        }

        static float[] Beat(float bpm, bool boss)
        {
            float beat = 60f / bpm;
            int bars = 8;
            float len = beat * 4 * bars;
            var d = B(len + 2f);
            // drums
            for (int k = 0; k < bars * 4; k++)
            {
                float t0 = k * beat;
                Add(d, t0, Thump(boss ? 48f : 55f, 0.4f, 12f, 0.2f), boss ? 0.9f : 0.7f);
                if (boss) Add(d, t0 + beat * 0.5f, Thump(48f, 0.3f, 14f, 0.1f), 0.5f);
                if (k % 2 == 1) Add(d, t0, NoiseBurst(0.25f, 18f, 7000f, 900f), 0.35f);
            }
            // bass ostinato (8ths)
            float[] riff = boss ? new[] { 41.2f, 41.2f, 43.65f, 41.2f, 58.27f, 41.2f, 55f, 51.9f } : new[] { 82.4f, 87.3f, 82.4f, 58.3f, 82.4f, 87.3f, 98f, 87.3f };
            var lp = new LP(boss ? 500f : 400f);
            for (int k = 0; k < bars * 8; k++)
            {
                float f = riff[k % riff.Length];
                int s = (int)(k * beat * 0.5f * SR);
                int n = (int)(beat * 0.5f * SR);
                for (int i = 0; i < n && s + i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float x = Saw(f * t) + Saw(f * 1.005f * t);
                    if (boss) x = (float)Math.Tanh(x * 2f);
                    d[s + i] += lp.P(x) * 0.5f * Env(t, 0.005f, 6f);
                }
            }
            // dissonant tremolo strings
            for (int i = 0; i < (int)(len * SR); i++)
            {
                float t = i / (float)SR;
                float trem = 0.5f + 0.5f * Mathf.Sin(TAU * 12f * t);
                float swell = 0.3f + 0.7f * ((t % (len / 2f)) / (len / 2f));
                float s = Saw(329.6f * t) + Saw(349.2f * t) + (boss ? Saw(466.2f * t) : 0f);
                d[i] += s * trem * swell * 0.05f;
            }
            // stabs
            for (int bar = 0; bar < bars; bar += boss ? 1 : 2)
            {
                var st = B(0.6f);
                for (int i = 0; i < st.Length; i++)
                {
                    float t = i / (float)SR;
                    st[i] = (Saw(164.8f * t) + Saw(233.1f * t) + Saw(311.1f * t)) * Env(t, 0.01f, 6f) * 0.25f;
                }
                Add(d, bar * beat * 4, st, 1f);
            }
            Verb(d, 0.25f, 0.5f);
            d = Wrap(d, (int)(len * SR));
            Normalize(d, 0.6f);
            return d;
        }

        public static AudioClip Build(string name)
        {
            if (!Gen.TryGetValue(name, out var f)) return null;
            rng = new System.Random(name.Length * 7919 + name[name.Length - 1]);
            var data = f();
            var clip = AudioClip.Create(name, data.Length, 1, SR, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
