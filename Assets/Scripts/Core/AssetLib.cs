using System.Collections.Generic;
using UnityEngine;

namespace S6D
{
    /// <summary>
    /// Central place for materials, meshes and textures.
    /// Every lookup first checks Assets/Resources (so downloaded assets replace the placeholders),
    /// and falls back to procedurally generated content.
    ///   Resources/Textures/&lt;Name&gt;          (+ optional &lt;Name&gt;_Normal)
    ///   Resources/Models/&lt;Name&gt;            (prefab, e.g. "Stalker", "Bo", "Locker")
    ///   Resources/Audio/&lt;Name&gt;             (AudioClip, e.g. "voice_iseeyou", "music_chase")
    ///   Resources/UI/&lt;Name&gt;                (Texture2D, e.g. "LoadingScreen", "Jumpscare_Stalker")
    /// </summary>
    public static class AssetLib
    {
        static Material baseLit, baseEmissive, baseCutout, baseParticle;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();

        static Material LoadBase(string res, string shader)
        {
            var m = Resources.Load<Material>(res);
            if (m != null) return m;
            var sh = Shader.Find(shader);
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            return new Material(sh);
        }

        static Material BaseLit => baseLit != null ? baseLit : (baseLit = LoadBase("S6D_Lit", "Universal Render Pipeline/Lit"));
        static Material BaseEmissive => baseEmissive != null ? baseEmissive : (baseEmissive = LoadBase("S6D_LitEmissive", "Universal Render Pipeline/Lit"));
        static Material BaseCutout => baseCutout != null ? baseCutout : (baseCutout = LoadBase("S6D_LitCutout", "Universal Render Pipeline/Lit"));
        static Material BaseParticle => baseParticle != null ? baseParticle : (baseParticle = LoadBase("S6D_Particle", "Universal Render Pipeline/Particles/Unlit"));

        public static Material Surface(string texName, Color tint, float smooth = 0.15f, float metal = 0f)
        {
            string key = "S_" + texName + tint + smooth + metal;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(BaseLit) { name = key };
            m.SetTexture("_BaseMap", Tex(texName));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            var n = Resources.Load<Texture2D>("Textures/" + texName + "_Normal");
            if (n != null)
            {
                m.SetTexture("_BumpMap", n);
                m.EnableKeyword("_NORMALMAP");
            }
            mats[key] = m;
            return m;
        }

        public static Material Solid(Color c, float smooth = 0.3f, float metal = 0f)
        {
            string key = "C_" + c + smooth + metal;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(BaseLit) { name = key };
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            mats[key] = m;
            return m;
        }

        public static Material Emissive(Color c, float intensity)
        {
            string key = "E_" + c + intensity;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(BaseEmissive) { name = key };
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetColor("_BaseColor", c * 0.3f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            mats[key] = m;
            return m;
        }

        /// <summary>Unique (non-shared) emissive material so it can be animated per object.</summary>
        public static Material EmissiveInstance(Color c, float intensity)
        {
            var m = new Material(Emissive(c, intensity));
            return m;
        }

        public static Material Cutout(string texName, Color tint)
        {
            string key = "X_" + texName + tint;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(BaseCutout) { name = key };
            m.SetTexture("_BaseMap", Tex(texName));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); // double sided
            m.renderQueue = 2450;
            m.SetFloat("_Metallic", 0.6f);
            m.SetFloat("_Smoothness", 0.3f);
            var n = Resources.Load<Texture2D>("Textures/" + texName + "_Normal");
            if (n != null)
            {
                m.SetTexture("_BumpMap", n);
                m.EnableKeyword("_NORMALMAP");
            }
            mats[key] = m;
            return m;
        }

        public static Material Particle(Color c)
        {
            string key = "P_" + c;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(BaseParticle) { name = key };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            mats[key] = m;
            return m;
        }

        // ------------------------------------------------------------ textures

        public static Texture2D Tex(string name)
        {
            if (texCache.TryGetValue(name, out var t)) return t;
            t = Resources.Load<Texture2D>("Textures/" + name);
            if (t == null) t = TexGen.Make(name);
            texCache[name] = t;
            return t;
        }

        public static Texture2D UI(string name) => Resources.Load<Texture2D>("UI/" + name);

        /// <summary>True if a real (downloaded) texture exists in Resources/Textures.</summary>
        public static bool HasTex(string name) => Resources.Load<Texture2D>("Textures/" + name) != null;

        // ------------------------------------------------------------ models

        /// <summary>Instantiates Resources/Models/name if it exists, scaled to targetHeight. Returns null otherwise.</summary>
        public static GameObject TryModel(string name, Transform parent, float targetHeight) => TryModel(name, parent, targetHeight, false);

        /// <summary>hangFromTop: the model's top is put at the parent's origin (ceiling lamps) instead of its bottom.</summary>
        public static GameObject TryModel(string name, Transform parent, float targetHeight, bool hangFromTop)
        {
            var prefab = Resources.Load<GameObject>("Models/" + name);
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, parent);
            go.name = name + "_Model";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            if (targetHeight > 0f)
            {
                var rends = go.GetComponentsInChildren<Renderer>();
                if (rends.Length > 0)
                {
                    var b = rends[0].bounds;
                    foreach (var r in rends) b.Encapsulate(r.bounds);
                    if (b.size.y > 0.01f)
                    {
                        float s = targetHeight / b.size.y;
                        go.transform.localScale *= s;
                        float bottom = (b.min.y - parent.position.y) * s;
                        float top = (b.max.y - parent.position.y) * s;
                        go.transform.localPosition = new Vector3(0, hangFromTop ? -top : -bottom, 0);
                    }
                }
            }
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            // the NavMesh agent moves the character - animations must not walk the model away from it
            foreach (var a in go.GetComponentsInChildren<Animator>()) a.applyRootMotion = false;
            return go;
        }

        /// <summary>
        /// Lamp model (Resources/Models/Lamp_*) with materials built from Resources/Textures/&lt;name&gt;
        /// (+ _Normal, _Emission, _Glass). Returns the emissive materials so the caller can make them
        /// glow and flicker (set "_EmissionColor"), or null if the model doesn't exist.
        /// </summary>
        public static List<Material> LampModel(string name, Transform parent, float height, bool hangFromTop)
        {
            var go = TryModel(name, parent, height, hangFromTop);
            if (go == null) return null;
            var glow = new List<Material>();
            var emissionMap = Resources.Load<Texture2D>("Textures/" + name + "_Emission");
            bool hasGlass = HasTex(name + "_Glass");
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    bool glass = slots[i] != null && slots[i].name.ToLowerInvariant().Contains("glass");
                    var m = new Material(Surface(glass && hasGlass ? name + "_Glass" : name, Color.white, glass ? 0.8f : 0.45f, glass ? 0f : 0.6f));
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    if (!(glass && hasGlass) && emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
                    m.SetColor("_EmissionColor", Color.black);
                    slots[i] = m;
                    glow.Add(m);
                }
                r.sharedMaterials = slots;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return glow;
        }

        /// <summary>
        /// If Resources/Models/name exists: hides the placeholder boxes under root and puts the model there instead.
        /// Colliders are kept, so gameplay works the same.
        /// </summary>
        public static bool ReplaceVisual(GameObject root, string name, float height)
        {
            if (root == null || Resources.Load<GameObject>("Models/" + name) == null) return false;
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.enabled = false;
            return TryModel(name, root.transform, height) != null;
        }

        /// <summary>
        /// Like ReplaceVisual, but the model gets the same longest side as the placeholder boxes and sits where they were.
        /// Good for flat or long things (a knife, a rifle, a key) that would become huge if scaled by height.
        /// </summary>
        public static bool ReplaceVisualFit(GameObject root, string name, Transform parent = null)
        {
            if (root == null || Resources.Load<GameObject>("Models/" + name) == null) return false;
            var space = parent != null ? parent : root.transform;
            var old = root.GetComponentsInChildren<Renderer>();
            if (!LocalBounds(space, old, out var target)) return false;
            foreach (var r in old) r.enabled = false;
            var go = TryModel(name, space, 0f);
            if (go == null) return false;
            FitInto(go, space, target, true);
            return true;
        }

        /// <summary>Bounds of the renderers' meshes in the local space of <paramref name="space"/> (exact, also when rotated).</summary>
        public static bool LocalBounds(Transform space, IEnumerable<Renderer> renderers, out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (var r in renderers)
            {
                Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
                if (m == null) continue;
                var mb = m.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var l = space.InverseTransformPoint(r.transform.TransformPoint(c));
                    if (!any) { b = new Bounds(l, Vector3.zero); any = true; }
                    else b.Encapsulate(l);
                }
            }
            return any;
        }

        /// <summary>Scales a model (child of <paramref name="space"/>) so its longest side matches the target and moves it onto it.</summary>
        public static void FitInto(GameObject model, Transform space, Bounds target, bool sitOnBottom)
        {
            var rs = model.GetComponentsInChildren<Renderer>();
            if (!LocalBounds(space, rs, out var mb)) return;
            float want = Mathf.Max(target.size.x, target.size.y, target.size.z), have = Mathf.Max(mb.size.x, mb.size.y, mb.size.z);
            if (have > 1e-5f) model.transform.localScale *= want / have;
            LocalBounds(space, rs, out mb);
            var d = target.center - mb.center;
            if (sitOnBottom) d.y = target.min.y - mb.min.y;
            model.transform.position += space.TransformVector(d);
        }

        // ------------------------------------------------------------ meshes

        /// <summary>Box mesh whose UVs are in world units (1 UV = tile metres) so textures never stretch.</summary>
        public static Mesh Box(Vector3 size, float tile = 2f)
        {
            string key = size.x.ToString("F2") + "_" + size.y.ToString("F2") + "_" + size.z.ToString("F2") + "_" + tile;
            if (meshCache.TryGetValue(key, out var mesh)) return mesh;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            Vector3 h = size * 0.5f;
            void Face(Vector3 normal, Vector3 u, Vector3 w, float uLen, float wLen)
            {
                int i = v.Count;
                Vector3 c = Vector3.Scale(normal, h);
                Vector3 hu = u * (uLen * 0.5f), hw = w * (wLen * 0.5f);
                v.Add(c - hu - hw); v.Add(c + hu - hw); v.Add(c + hu + hw); v.Add(c - hu + hw);
                for (int k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(uLen / tile, 0)); uv.Add(new Vector2(uLen / tile, wLen / tile)); uv.Add(new Vector2(0, wLen / tile));
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 1);
                tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }
            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.down, Vector3.left, Vector3.forward, size.x, size.z);
            mesh = new Mesh { name = "Box_" + key };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            meshCache[key] = mesh;
            return mesh;
        }

        static Mesh cyl, sph;
        public static Mesh Cylinder => cyl != null ? cyl : (cyl = PrimMesh(PrimitiveType.Cylinder));
        public static Mesh Sphere => sph != null ? sph : (sph = PrimMesh(PrimitiveType.Sphere));

        static Mesh PrimMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return m;
        }

        // ------------------------------------------------------------ geometry helpers

        public static GameObject Block(Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider = true, string name = "Block")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = Box(size);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        public static GameObject Cyl(Transform parent, Vector3 pos, float diameter, float height, Material mat, bool collider = false, string name = "Cyl")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            go.AddComponent<MeshFilter>().sharedMesh = Cylinder;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider)
            {
                var c = go.AddComponent<CapsuleCollider>();
                c.radius = 0.5f; c.height = 2f;
            }
            return go;
        }

        public static GameObject Ball(Transform parent, Vector3 pos, float diameter, Material mat, string name = "Ball")
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * diameter;
            go.AddComponent<MeshFilter>().sharedMesh = Sphere;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }
    }

    /// <summary>Procedural, tileable placeholder textures (grey, dirty and realistic-ish).</summary>
    public static class TexGen
    {
        const int S = 256;

        static float Fbm(float x, float y, int oct, float seed)
        {
            float a = 0.5f, f = 1f, s = 0f;
            for (int i = 0; i < oct; i++)
            {
                s += a * (Mathf.PerlinNoise(x * f + seed, y * f + seed * 1.3f) - 0.5f);
                f *= 2f; a *= 0.5f;
            }
            return s;
        }

        // Seamless fBm: blend 4 shifted samples.
        static float Seam(int px, int py, float scale, int oct, float seed)
        {
            float u = px / (float)S, v = py / (float)S;
            float x = u * scale, y = v * scale;
            float a = Fbm(x, y, oct, seed), b = Fbm(x - scale, y, oct, seed);
            float c = Fbm(x, y - scale, oct, seed), d = Fbm(x - scale, y - scale, oct, seed);
            return a * (1 - u) * (1 - v) + b * u * (1 - v) + c * (1 - u) * v + d * u * v;
        }

        static float Hash(int x, int y, int s)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h & 0xffff) / 65535f;
        }

        public static Texture2D Make(string name)
        {
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    px[y * S + x] = Pixel(name, x, y);
                }
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        static Color Pixel(string name, int x, int y)
        {
            float grain = (Hash(x, y, 7) - 0.5f) * 0.06f;
            switch (name)
            {
                case "Concrete":
                {
                    float big = Seam(x, y, 4f, 4, 11.1f);
                    float streak = Seam(x, y / 6, 12f, 2, 3.3f);
                    float g = 0.44f + big * 0.22f + grain - Mathf.Max(0, streak) * 0.18f;
                    return new Color(g, g * 0.99f, g * 0.97f);
                }
                case "ConcreteFloor":
                {
                    float big = Seam(x, y, 3f, 5, 21.7f);
                    float stain = Mathf.Clamp01(Seam(x, y, 6f, 3, 5.5f) * 3f);
                    float g = 0.34f + big * 0.2f + grain - stain * 0.12f;
                    if (x % 128 < 2 || y % 128 < 2) g *= 0.7f;
                    return new Color(g, g * 0.98f, g * 0.95f);
                }
                case "Rust":
                {
                    float n = Seam(x, y, 5f, 5, 33.3f);
                    float r = Mathf.Clamp01(n * 4f + 0.5f);
                    var metal = new Color(0.3f, 0.3f, 0.31f);
                    var rust = new Color(0.42f, 0.22f, 0.1f);
                    var c = Color.Lerp(metal, rust, r) * (0.85f + grain * 3f);
                    if (Hash(x, y, 3) > 0.985f) c *= 0.5f;
                    c.a = 1;
                    return c;
                }
                case "Metal":
                {
                    float brushed = Seam(x / 8, y, 30f, 2, 8.8f);
                    float g = 0.27f + brushed * 0.1f + grain * 0.5f;
                    if (Hash(x / 3, y, 9) > 0.995f) g += 0.15f;
                    return new Color(g, g, g * 1.03f);
                }
                case "Asphalt":
                {
                    float big = Seam(x, y, 3f, 4, 44.4f);
                    float g = 0.17f + big * 0.08f + (Hash(x, y, 1) > 0.9f ? 0.06f : 0f) + grain;
                    return new Color(g, g, g * 1.04f);
                }
                case "Wood":
                {
                    float plank = (x % 64) < 2 ? 0.6f : 1f;
                    float g = Seam(x * 6, y / 2, 4f, 3, 2.2f + (x / 64));
                    var c = new Color(0.42f, 0.3f, 0.19f) * (0.85f + g * 0.5f) * plank;
                    c.a = 1;
                    return c;
                }
                case "Tile":
                {
                    bool grout = (x % 32) < 2 || (y % 32) < 2;
                    float dirt = Mathf.Clamp01(Seam(x, y, 4f, 4, 12.1f) * 2.5f + 0.2f);
                    float g = grout ? 0.25f : 0.62f - dirt * 0.25f + grain;
                    return new Color(g * 0.95f, g, g * 0.97f);
                }
                case "ChainLink":
                {
                    int m = 32;
                    int a = (x + y) % m, b = (x - y + 4096) % m;
                    bool wire = a < 3 || b < 3;
                    return new Color(0.5f, 0.5f, 0.52f, wire ? 1f : 0f);
                }
                case "Cloth":
                {
                    float w = ((x + y) % 4 < 2 ? 0.04f : -0.04f) + grain;
                    float g = 0.8f + w + Seam(x, y, 3f, 3, 6.6f) * 0.3f;
                    return new Color(g, g, g);
                }
                case "Skin":
                {
                    float g = 0.9f + Seam(x, y, 6f, 3, 1.1f) * 0.2f + grain * 0.5f;
                    return new Color(g, g, g);
                }
            }
            float d = 0.5f + Seam(x, y, 4f, 4, 1f) * 0.3f + grain;
            return new Color(d, d, d);
        }

        /// <summary>Full-screen jumpscare face (used when no Resources/UI/Jumpscare_X image exists).</summary>
        public static Texture2D JumpscareFace(MonsterKind kind)
        {
            int w = 256, h = 256;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color eye = kind == MonsterKind.Stalker ? new Color(1f, 0.05f, 0.02f) : kind == MonsterKind.Crawler ? new Color(0.5f, 1f, 0.2f) : new Color(1f, 0.7f, 0.1f);
            Color skin = kind == MonsterKind.Stalker ? new Color(0.06f, 0.06f, 0.07f) : kind == MonsterKind.Crawler ? new Color(0.35f, 0.4f, 0.3f) : new Color(0.35f, 0.2f, 0.1f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x - w / 2f) / (w / 2f), v = (y - h / 2f) / (h / 2f);
                    float face = u * u / 0.55f + (v - 0.05f) * (v - 0.05f) / 0.9f;
                    float n = Fbm(x * 0.05f, y * 0.05f, 4, 9f);
                    Color c = Color.black;
                    if (face < 1f) c = skin * (0.7f + n * 1.4f) * (1.2f - face * 0.6f);
                    // eyes
                    foreach (float ex in new[] { -0.32f, 0.32f })
                    {
                        float dx = u - ex, dy = v - 0.18f;
                        float d = Mathf.Sqrt(dx * dx * 1.5f + dy * dy * 3f);
                        if (d < 0.22f) c = Color.Lerp(c, eye * 2f, Mathf.Clamp01(1f - d / 0.22f) * 1.3f);
                        if (d < 0.06f) c = Color.white;
                    }
                    // mouth with teeth
                    if (v < -0.2f && v > -0.62f && Mathf.Abs(u) < 0.5f - (v + 0.4f) * (v + 0.4f))
                    {
                        float tooth = Mathf.Abs(((u * 10f) % 1f + 1f) % 1f - 0.5f);
                        bool upper = v > -0.35f && (v + 0.2f) > -tooth * 0.3f;
                        bool lower = v < -0.47f && (v + 0.62f) < tooth * 0.3f;
                        c = upper || lower ? new Color(0.75f, 0.72f, 0.6f) : new Color(0.15f, 0f, 0f);
                    }
                    // infection veins
                    if (face < 1f && Mathf.Abs(Fbm(x * 0.03f, y * 0.12f, 3, 4f)) < 0.012f) c = Color.Lerp(c, new Color(0.2f, 0.9f, 0.3f), 0.6f);
                    c.a = 1f;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
            return t;
        }

        public static Texture2D FlashlightCookie()
        {
            int s = 128;
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - s / 2f) / (s / 2f), dy = (y - s / 2f) / (s / 2f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float v = Mathf.Clamp01(1f - d);
                    v = Mathf.Pow(v, 0.6f);
                    v *= 0.85f + 0.15f * Mathf.Sin(d * 40f);
                    if (d < 0.35f) v = Mathf.Min(1f, v * 1.25f);
                    t.SetPixel(x, y, new Color(v, v, v, v));
                }
            }
            t.Apply();
            return t;
        }
    }
}
