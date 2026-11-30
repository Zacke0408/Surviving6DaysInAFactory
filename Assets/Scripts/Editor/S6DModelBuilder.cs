using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace S6D.EditorTools
{
    /// <summary>
    /// Tools → S6D → Build Models From Asset Store
    ///
    /// Turns the Asset Store models in Assets/AssetStore into the prefabs the game loads from
    /// Resources/Models/&lt;Name&gt; (see ASSETS_ATT_LADDA_NER.md):
    ///   1. materials with Built-in/HDRP shaders are converted to URP Lit (textures, colours, cut-out, emission)
    ///   2. character FBX files are set to Humanoid so the Mixamo animations in Assets/Animationer fit them
    ///   3. an Animator Controller is built (Tools → Create Monster Animator logic) and assigned
    ///   4. a small prefab with the exact game name is written: the model, turned to face +Z,
    ///      without colliders, rigidbodies, lights, audio or missing scripts
    /// Running it again rebuilds everything, so the table below can be tweaked freely.
    /// </summary>
    public static class S6DModelBuilder
    {
        const string Store = "Assets/AssetStore/";
        const string OutDir = "Assets/Resources/Models";
        const string CtrlDir = "Assets/Animations";
        const string HumanCtrl = CtrlDir + "/S6D_Humanoid.controller";

        enum Anim { None, Humanoid, Own }

        class Part
        {
            public string src;          // path under Assets/AssetStore/ (or a full "Assets/..." path)
            public Vector3 pos, euler;  // extra parts: pos in units of the main model's size (1,0,0 = right beside it, 0,1,0 = on top)
            public string bone;         // attach to this bone (e.g. "RightHand") instead of the root
            public float size;          // longest side = size × the main model's height (bone) or longest side (others); 0 = keep
            public bool lay;            // turn it so its longest side lies flat (tools on a table)
        }

        enum Pivot { Feet, Center }

        class Entry
        {
            public string name;
            public Anim anim;
            public string ownClips;     // folder/file with the model's own clips (Anim.Own)
            public Vector3 euler;       // turns the main model so it faces +Z and stands upright
            public Color? tint;         // multiplies the base colour of every material (e.g. black Stalker)
            public string mat;          // material for every renderer of the main model (models that come without one)
            public Pivot pivot = Pivot.Feet;
            public string[] keepBones;  // cut out only the triangles driven by these bones (a piece of a character)
            public List<Part> parts = new List<Part>();
        }

        static Entry Piece(this Entry e, params string[] bones) { e.keepBones = bones; return e; }

        static Entry OnTop(this Entry e, string src, float x, float z, float size, float yaw = 0f)
        {
            e.parts.Add(new Part { src = src, pos = new Vector3(x, 1f, z), euler = new Vector3(0, yaw, 0), size = size, lay = true });
            return e;
        }

        static Entry E(string name, string src, Anim anim = Anim.None, float yaw = 0f, float pitch = 0f, float roll = 0f)
        {
            var e = new Entry { name = name, anim = anim, euler = new Vector3(pitch, yaw, roll) };
            e.parts.Add(new Part { src = src });
            return e;
        }

        static Entry With(this Entry e, string src, Vector3 pos, Vector3 euler = default, float size = 0f)
        {
            e.parts.Add(new Part { src = src, pos = pos, euler = euler, size = size });
            return e;
        }

        static Entry Mat(this Entry e, string mat) { e.mat = mat; return e; }
        static Entry Centered(this Entry e) { e.pivot = Pivot.Center; return e; }
        static string Full(string src) => src.StartsWith("Assets/") ? src : Store + src;

        static Entry InHand(this Entry e, string src, string bone, float size, Vector3 euler)
        {
            e.parts.Add(new Part { src = src, bone = bone, size = size, euler = euler });
            return e;
        }

        static Entry Own(this Entry e, string clips) { e.anim = Anim.Own; e.ownClips = clips; return e; }
        static Entry Tint(this Entry e, Color c) { e.tint = c; return e; }

        // ------------------------------------------------------------------ what goes where
        static List<Entry> Table() => new List<Entry>
        {
            // monsters
            E("Stalker", "MonsterMutant 7/Prefab/Base mesh MonsterMutant7 skin3.prefab").Own("MonsterMutant 7/Animations").Tint(new Color(0.16f, 0.15f, 0.16f)),
            E("ChainsawRobot", "Robot1F_Workshop_3D/Prefabs/Robot1.prefab").Own("Robot1F_Workshop_3D/Animation").Tint(new Color(0.62f, 0.45f, 0.33f))
                .InHand("Rescue3DAssets/Chainsaw/Chainsaw.prefab", "RightHand", 0.42f, Vector3.zero),
            E("Crawler", "ZombieMale_AAB/Prefabs/URP/ZombieMale_AAB_URP.prefab", Anim.Humanoid).Tint(new Color(0.75f, 0.9f, 0.7f)),
            E("Robot", "MyAssets/CyberSoldier/CyberSoldier.fbx", Anim.Humanoid).Tint(new Color(0.55f, 0.47f, 0.4f)),
            E("RobotFriend", "Sci_fi_Drones/Prefabs/Robot_Scout_Rockie.prefab", yaw: -90f),

            // people
            E("Bo", "Bubba_The_Handyman/URP/Prefabs/Handyman_ver_1.prefab", Anim.Humanoid),
            E("Greta", "npc_casual_set_00/Prefabs/npc_csl_00_character_01f_01.prefab", Anim.Humanoid),
            E("Omar", "BodyGuards/Meshes/SkelMesh_Bodyguard_01.fbx", Anim.Humanoid).Mat("BodyGuards/Meshes/Materials/Boduguard_01_D.mat"),
            E("Elsa", "npc_casual_set_00/Prefabs/npc_csl_00_character_02f_02.prefab", Anim.Humanoid),
            E("Police", "BodyGuards/Meshes/SkelMesh_Bodyguard_03.fbx", Anim.Humanoid).Mat("BodyGuards/Meshes/Materials/Boduguard_03_D.mat"),
            E("Paramedic", "Protection_suite/Prefab/Mesh_protective suit.prefab", Anim.Humanoid),

            // hiding places and the factory
            E("Locker", "Locker_HQ/Prefabs/locker_rusty_a.prefab"),
            E("Barrel", "Metal Barrels/Prefabs/RuinedSteelBarrel.prefab"),
            E("Dumpster", "Dumpster/Prefab/Dumpster.prefab"),
            E("Bed", "Asset pack for horror game/Prefabs/Broken bed.prefab"),
            E("Shelf", "LowPolyMetalRack/Prefabs/WireShelf A.prefab"),
            E("Crates", "Diabolical Games/Destructible Objects/OBJECTS/Crate 3/Prefabs/Crate 3.prefab")
                .With("Diabolical Games/Destructible Objects/OBJECTS/Crate 3/Prefabs/Crate 3.prefab", new Vector3(1.05f, 0, 0.1f), new Vector3(0, 14, 0))
                .With("Diabolical Games/Destructible Objects/OBJECTS/Crate 3/Prefabs/Crate 3.prefab", new Vector3(0.5f, 1f, 0.05f), new Vector3(0, -25, 0), 0.85f),
            E("SaveDesk", "Asset pack for horror game/Prefabs/Wooden table.prefab")
                .With("AK STUDIO ART/Radio/Prefabs/Radio.prefab", new Vector3(0.15f, 1f, 0), new Vector3(0, 180, 0), 0.2f),

            // vehicles
            E("Truck", "TruckLevo2/Prefabs/SK_Truck_Levo_M1035.prefab", yaw: 180f),
            E("PoliceCar", "Police Car & Helicopter/Prefabs/Interceptor.prefab").Mat("Police Car & Helicopter/Models/Materials/car.mat"),
            E("Ambulance", "FreeAmbulance/prefabs/ambulance.prefab"),

            // in the hand (first person) - not scaled by the game: points along +Z, centred
            E("Flashlight", "Flashlight/Model/Flashlight.prefab", pitch: 90f).Centered(),

            // on the ground
            E("Item_Battery", "Survival Tools/Prefabs/battery.prefab"),
            E("Item_Food", "Survival Tools/Prefabs/cannedfood.prefab"),
            E("Item_Healthkit", "Survival Tools/Prefabs/firstaid.prefab"),
            E("Item_Flashlight", "Survival Tools/Prefabs/flashlight.prefab"),
            E("Item_Key", "asset_store/key_lock/prefab/prf_key_01.prefab"),
            E("Item_PistolAmmo", "Ammo/Prefabs/Ammo_00.prefab"),
            E("Item_RifleAmmo", "Ammo/Prefabs/Ammo_Pack_00.prefab"),
            E("Item_AK47", "DelthorGames/AKM/Prefabs/AKM.prefab"),
            E("Item_Knife", "Dnk_Dev/KitchenRustyKnife/P_KitchenRustyKnife.prefab"),
            E("Item_Backpack", "Assets/Bags - Props for Interior/Bags - Props for Interior/models/prefab/backpack_1.prefab"),
            E("Item_Pistol", "Other/police_pistol.fbx", yaw: 90f).Tint(new Color(0.12f, 0.12f, 0.13f)),
            E("Item_RobotPart", "Robot1F_Workshop_3D/Prefabs/Robot1.prefab").Piece("head", "neck").Tint(new Color(0.62f, 0.45f, 0.33f)),

            // weapons in the hand: barrel/blade along +Z, centred - the game fits them to the placeholder size
            E("Weapon_Knife", "Dnk_Dev/KitchenRustyKnife/P_KitchenRustyKnife.prefab", yaw: 90f).Centered(),
            E("Weapon_AK47", "DelthorGames/AKM/Prefabs/AKM.prefab", yaw: 180f).Centered(),
            E("Weapon_Pistol", "Other/police_pistol.fbx", yaw: 90f).Centered().Tint(new Color(0.12f, 0.12f, 0.13f)),

            // a workbench: the old table with tools on it
            E("Workbench", "Asset pack for horror game/Prefabs/Wooden table.prefab")
                .OnTop("PretoriusLab/IndustrialProps/Prefabs/Crowbar.prefab", -0.25f, 0.1f, 0.32f, 20f)
                .OnTop("PretoriusLab/IndustrialProps/Prefabs/Pickaxe.prefab", 0.2f, -0.15f, 0.3f, -70f)
                .OnTop("PretoriusLab/IndustrialProps/Prefabs/PlasticCan.prefab", 0.38f, 0.2f, 0.12f)
                .OnTop("Survival Tools/Prefabs/pills.prefab", -0.05f, -0.2f, 0.05f)
                .OnTop("Survival Tools/Prefabs/walkie.prefab", 0.05f, 0.25f, 0.08f, 30f),

            // the factory: production line machines from Unity Factory, dirtied down from showroom white
            E("Machine", "UnityFactorySceneHDRP/Scene_Factory/Background/Prefabs/Line_07.prefab").Tint(new Color(0.5f, 0.47f, 0.42f)),
            E("MachineWithRobot", "UnityFactorySceneHDRP/Scene_Factory/Background/Prefabs/Line_06.prefab").Tint(new Color(0.5f, 0.47f, 0.42f))
                .With("UnityFactorySceneHDRP/Scene_Factory/Movable/Prefabs/Arm.prefab", new Vector3(0.95f, 0, 0.1f), new Vector3(0, -90, 0)),
            E("Conveyor", "UnityFactorySceneHDRP/Scene_Factory/Background/Prefabs/Line_05.prefab").Tint(new Color(0.5f, 0.47f, 0.42f)),
        };

        // ------------------------------------------------------------------ menu
        [MenuItem("Tools/S6D/Build Models From Asset Store")]
        public static void BuildAll()
        {
            if (!AssetDatabase.IsValidFolder(Store.TrimEnd('/'))) { Debug.LogWarning("No " + Store); return; }
            var log = new List<string>();
            ConvertMaterials(log);
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(CtrlDir);
            AssetDatabase.Refresh();

            var table = Table();
            foreach (var e in table.Where(x => x.anim == Anim.Humanoid))
                foreach (var p in e.parts.Where(p => p.bone == null).Take(1)) MakeHumanoid(Full(p.src), log);

            AnimatorController human = null;
            if (table.Any(x => x.anim == Anim.Humanoid) && AssetDatabase.IsValidFolder(S6DAnimationImport.Folder))
                human = MonsterAnimatorCreator.Build(new[] { S6DAnimationImport.Folder }, HumanCtrl);

            foreach (var e in table)
            {
                try { Build(e, human, log); }
                catch (System.Exception ex) { log.Add("!! " + e.name + ": " + ex.Message); Debug.LogException(ex); }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("S6D model builder:\n" + string.Join("\n", log));
        }

        // ------------------------------------------------------------------ prefab
        static void Build(Entry e, AnimatorController human, List<string> log)
        {
            var root = new GameObject(e.name);
            try
            {
                GameObject main = null;
                Bounds mb = default;
                foreach (var p in e.parts)
                {
                    var src = AssetDatabase.LoadAssetAtPath<GameObject>(Full(p.src));
                    if (src == null) { log.Add("!! " + e.name + ": missing " + p.src); continue; }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
                    if (PrefabUtility.IsPartOfPrefabInstance(go))
                        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    Clean(go);
                    if (main == null)
                    {
                        main = go;
                        go.transform.SetParent(root.transform, false);
                        go.transform.localPosition = Vector3.zero;
                        go.transform.localRotation = Quaternion.Euler(e.euler);
                        if (e.mat != null)
                        {
                            var m = AssetDatabase.LoadAssetAtPath<Material>(Full(e.mat));
                            if (m == null) log.Add("!! " + e.name + ": missing material " + e.mat);
                            else foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = Enumerable.Repeat(m, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
                        }
                        if (e.tint.HasValue) TintMaterials(go, e.name, e.tint.Value);
                        if (e.keepBones != null)
                        {
                            var piece = CutPiece(go, e.name, e.keepBones, log);
                            if (piece == null) return;
                            Object.DestroyImmediate(go);
                            main = go = piece;
                            go.transform.SetParent(root.transform, false);
                        }
                        // feet (or the middle) on the origin, centred left/right and front/back
                        var b0 = Bounds(go);
                        if (e.anim == Anim.None || e.pivot == Pivot.Center)
                            go.transform.position -= e.pivot == Pivot.Center ? b0.center : new Vector3(b0.center.x, b0.min.y, b0.center.z);
                        mb = Bounds(go);
                        continue;
                    }
                    if (p.bone != null)
                    {
                        var bone = FindBone(main, p.bone);
                        if (bone == null) { log.Add("!! " + e.name + ": no bone " + p.bone + " - " + p.src + " placed at the root"); bone = main.transform; }
                        go.transform.SetParent(bone, true);
                        go.transform.position = bone.position;
                        go.transform.rotation = root.transform.rotation * Quaternion.Euler(p.euler);
                        Fit(go, p.size * mb.size.y);
                        // the handle (bounds centre) in the hand
                        go.transform.position += bone.position - Bounds(go).center;
                    }
                    else
                    {
                        go.transform.SetParent(root.transform, false);
                        go.transform.localRotation = Quaternion.Euler(p.euler);
                        if (p.lay)
                        {
                            var lb = Bounds(go);
                            if (lb.size.y > lb.size.x && lb.size.y > lb.size.z) go.transform.rotation = Quaternion.Euler(0, 0, 90) * go.transform.rotation;
                        }
                        if (p.size > 0) Fit(go, p.size * Mathf.Max(mb.size.x, mb.size.y, mb.size.z));
                        var b = Bounds(go);
                        var target = new Vector3(mb.center.x + p.pos.x * mb.size.x, mb.min.y + p.pos.y * mb.size.y, mb.center.z + p.pos.z * mb.size.z);
                        go.transform.position += target - new Vector3(b.center.x, b.min.y, b.center.z);
                    }
                }
                if (main == null) return;

                // materials from packages outside Assets/AssetStore (e.g. imported by hand) may still be Built-in
                var conv = new HashSet<Texture>();
                foreach (var m in root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct())
                    if (!IsUrp(m.shader) && AssetDatabase.GetAssetPath(m).StartsWith("Assets/")) { ConvertOne(m, conv); log.Add(e.name + ": converted " + m.name); }
                if (conv.Count > 0) FixNormals(conv);
                // Unity's built-in Default-Material is not URP (pink) and can't be changed: use grey instead
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r.sharedMaterials.Any(m => m != null && !IsUrp(m.shader) && !AssetDatabase.GetAssetPath(m).StartsWith("Assets/")))
                        r.sharedMaterials = r.sharedMaterials.Select(m => m != null && !IsUrp(m.shader) && !AssetDatabase.GetAssetPath(m).StartsWith("Assets/") ? Grey() : m).ToArray();

                // anything still without a material would be invisible pink - give it plain grey
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r.sharedMaterials.Any(m => m == null))
                    {
                        log.Add("!! " + e.name + ": " + r.name + " had no material - grey");
                        r.sharedMaterials = r.sharedMaterials.Select(m => m != null ? m : Grey()).ToArray();
                    }

                if (e.anim != Anim.None)
                {
                    var an = main.GetComponentInChildren<Animator>();
                    if (an == null) an = main.AddComponent<Animator>();
                    AnimatorController ctrl = human;
                    if (e.anim == Anim.Own)
                        ctrl = MonsterAnimatorCreator.Build(new[] { Store + e.ownClips }, CtrlDir + "/S6D_" + e.name + ".controller");
                    else
                    {
                        var avatar = AvatarOf(main);
                        if (avatar != null) an.avatar = avatar;
                        if (an.avatar == null || !an.avatar.isHuman) log.Add("!! " + e.name + ": no humanoid avatar - Mixamo clips will not play");
                    }
                    an.runtimeAnimatorController = ctrl;
                    an.applyRootMotion = false;
                    an.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                }

                string path = OutDir + "/" + e.name + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                var bb = Bounds(root);
                log.Add($"{e.name}: {e.parts[0].src}  size {bb.size.x:0.00} x {bb.size.y:0.00} x {bb.size.z:0.00}");
            }
            finally { Object.DestroyImmediate(root); }
        }

        /// <summary>Removes everything that is not a visual: physics, scripts, lights, sound, cameras.</summary>
        static void Clean(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is Animator || c is LODGroup) continue;
                if (c is Joint || c is Rigidbody || c is Collider || c is Light || c is AudioSource || c is Camera ||
                    c is ParticleSystem || c is MonoBehaviour || c is Cloth || c is ReflectionProbe)
                    Object.DestroyImmediate(c);
            }
        }

        /// <summary>
        /// A static mesh made of the triangles of a skinned model that mainly follow the given bones
        /// (e.g. "head" of a robot = a loose robot part). Saved as Resources/Models/Meshes/&lt;name&gt;.asset.
        /// </summary>
        static GameObject CutPiece(GameObject model, string name, string[] bones, List<string> log)
        {
            var smr = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderByDescending(r => r.sharedMesh != null ? r.sharedMesh.vertexCount : 0).FirstOrDefault();
            if (smr == null || smr.sharedMesh == null) { log.Add("!! " + name + ": no skinned mesh to cut"); return null; }
            var src = smr.sharedMesh;
            var keep = new HashSet<int>();
            for (int i = 0; i < smr.bones.Length; i++)
                if (smr.bones[i] != null && bones.Any(b => smr.bones[i].name.ToLowerInvariant() == b.ToLowerInvariant())) keep.Add(i);
            var bw = src.boneWeights;
            bool Mine(int v) => bw.Length > v && keep.Contains(bw[v].boneIndex0) && bw[v].weight0 >= 0.5f;
            var verts = src.vertices; var nrm = src.normals; var uv = src.uv; var tan = src.tangents;
            var map = new Dictionary<int, int>();
            var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var nt = new List<Vector4>();
            var subs = new List<List<int>>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var outT = new List<int>();
                for (int t = 0; t < tris.Length; t += 3)
                {
                    if (!(Mine(tris[t]) && Mine(tris[t + 1]) && Mine(tris[t + 2]))) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = tris[t + k];
                        if (!map.TryGetValue(v, out int ni))
                        {
                            ni = nv.Count; map[v] = ni;
                            nv.Add(verts[v]);
                            if (nrm.Length > v) nn.Add(nrm[v]);
                            if (uv.Length > v) nu.Add(uv[v]);
                            if (tan.Length > v) nt.Add(tan[v]);
                        }
                        outT.Add(ni);
                    }
                }
                subs.Add(outT);
            }
            if (nv.Count == 0) { log.Add("!! " + name + ": no triangles on bones " + string.Join(",", bones)); return null; }
            var mesh = new Mesh { name = name };
            mesh.indexFormat = nv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(nv);
            if (nn.Count == nv.Count) mesh.SetNormals(nn);
            if (nu.Count == nv.Count) mesh.SetUVs(0, nu);
            if (nt.Count == nv.Count) mesh.SetTangents(nt);
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateBounds();
            if (nn.Count != nv.Count) mesh.RecalculateNormals();
            string dir = OutDir + "/Meshes";
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            string p = dir + "/" + name + ".asset";
            AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(mesh, p);

            var go = new GameObject(name + "_Piece");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
            // the skinned mesh lives in the bind pose of its own transform - keep that orientation (+ scale)
            go.transform.rotation = smr.transform.rotation;
            go.transform.localScale = smr.transform.lossyScale;
            return go;
        }

        static void Fit(GameObject go, float longest)
        {
            var b = Bounds(go);
            float l = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (l > 1e-5f && longest > 0f) go.transform.localScale *= longest / l;
        }

        static Material grey;
        static Material Grey()
        {
            if (grey != null) return grey;
            string p = OutDir + "/Materials/S6D_Grey.mat";
            grey = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (grey != null) return grey;
            Directory.CreateDirectory(OutDir + "/Materials");
            AssetDatabase.Refresh();
            grey = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            grey.SetColor("_BaseColor", new Color(0.4f, 0.4f, 0.42f));
            AssetDatabase.CreateAsset(grey, p);
            return grey;
        }

        /// <summary>Humanoid bone if the model has an avatar, otherwise a transform named like it ("Hand_R", "r_hand", "RightHand"...).</summary>
        static Transform FindBone(GameObject main, string bone)
        {
            var an = main.GetComponentInChildren<Animator>();
            if (an != null && an.isHuman && System.Enum.TryParse<HumanBodyBones>(bone, out var hb))
            {
                var t = an.GetBoneTransform(hb);
                if (t != null) return t;
            }
            bool right = bone.StartsWith("Right");
            string part = (right ? bone.Substring(5) : bone.StartsWith("Left") ? bone.Substring(4) : bone).ToLowerInvariant();
            Transform best = null;
            int bestDepth = int.MaxValue;
            foreach (var t in main.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant().Replace("mixamorig:", "");
                if (!n.Contains(part) || n.Contains("finger") || n.Contains("thumb") || n.Contains("index") || n.Contains("end")) continue;
                bool isR = n.Contains("right") || n.EndsWith("_r") || n.EndsWith(".r") || n.EndsWith(" r") || n.StartsWith("r_") || n.StartsWith("r ") || n.Contains("_r_");
                bool isL = n.Contains("left") || n.EndsWith("_l") || n.EndsWith(".l") || n.EndsWith(" l") || n.StartsWith("l_") || n.StartsWith("l ") || n.Contains("_l_");
                if (right ? !isR || isL : isR) continue;
                int depth = 0; for (var x = t; x != null; x = x.parent) depth++;
                if (depth < bestDepth) { best = t; bestDepth = depth; }
            }
            return best;
        }

        static void TintMaterials(GameObject root, string name, Color tint)
        {
            string dir = OutDir + "/Materials";
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var made = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    if (!made.TryGetValue(m, out var t))
                    {
                        t = new Material(m) { name = name + "_" + m.name };
                        if (t.HasProperty("_BaseColor")) t.SetColor("_BaseColor", t.GetColor("_BaseColor") * tint);
                        string p = dir + "/" + t.name + ".mat";
                        AssetDatabase.DeleteAsset(p);
                        AssetDatabase.CreateAsset(t, p);
                        made[m] = t;
                    }
                    mats[i] = t;
                }
                r.sharedMaterials = mats;
            }
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ------------------------------------------------------------------ humanoid
        static string ModelPath(string assetPath)
        {
            if (assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) return assetPath;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (go == null) return null;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string p = AssetDatabase.GetAssetPath(smr.sharedMesh);
                if (AssetImporter.GetAtPath(p) is ModelImporter) return p;
            }
            return null;
        }

        static void MakeHumanoid(string assetPath, List<string> log)
        {
            string fbx = ModelPath(assetPath);
            if (fbx == null || !(AssetImporter.GetAtPath(fbx) is ModelImporter mi)) { log.Add("!! no skinned model in " + assetPath); return; }
            if (mi.animationType != ModelImporterAnimationType.Human)
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.SaveAndReimport();
            }
            bool Ok() { var a = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault(); return a != null && a.isValid && a.isHuman; }
            if (!Ok() && mi.avatarSetup == ModelImporterAvatarSetup.CopyFromOther)
            {
                // the avatar is copied from another file - import that one first, then this one again
                if (mi.sourceAvatar != null) AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(mi.sourceAvatar), ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
                if (!Ok())
                {
                    mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    mi.sourceAvatar = null;
                    mi.SaveAndReimport();
                }
            }
            if (!Ok()) log.Add("!! " + fbx + ": Unity could not build a humanoid avatar");
        }

        static Avatar AvatarOf(GameObject main)
        {
            foreach (var smr in main.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string p = AssetDatabase.GetAssetPath(smr.sharedMesh);
                var av = AssetDatabase.LoadAllAssetsAtPath(p).OfType<Avatar>().FirstOrDefault(a => a.isHuman && a.isValid);
                if (av != null) return av;
            }
            return null;
        }

        // ------------------------------------------------------------------ materials
        static bool IsUrp(Shader s) => s != null && s.name != "Hidden/InternalErrorShader" && s.isSupported &&
                                       (s.name.StartsWith("Universal Render Pipeline/") || s.name.StartsWith("Shader Graphs/") || s.name.StartsWith("URP"));

        /// <summary>Built-in Standard / custom / HDRP materials → URP Lit, keeping their textures and settings.</summary>
        public static void ConvertMaterials(List<string> log)
        {
            int n = 0;
            var normals = new HashSet<Texture>();
            foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { Store.TrimEnd('/') }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                if (m != null && !IsUrp(m.shader)) { ConvertOne(m, normals); n++; }
            }
            FixNormals(normals);
            log.Add("Materials converted to URP: " + n);
        }

        static void FixNormals(IEnumerable<Texture> normals)
        {
            // normal maps must be imported as normal maps, or URP shows them as blue colour
            foreach (var t in normals)
            {
                string p = AssetDatabase.GetAssetPath(t);
                if (AssetImporter.GetAtPath(p) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.SaveAndReimport();
                }
            }
            AssetDatabase.SaveAssets();
        }

        static void ConvertOne(Material m, HashSet<Texture> normals)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            {
                string oldShader = m.shader != null ? m.shader.name : "";
                var kw = new HashSet<string>(m.shaderKeywords);

                var tex = new Dictionary<string, (Texture t, Vector2 s, Vector2 o)>();
                var fl = new Dictionary<string, float>();
                var col = new Dictionary<string, Color>();
                var so = new SerializedObject(m);
                var te = so.FindProperty("m_SavedProperties.m_TexEnvs");
                for (int i = 0; te != null && i < te.arraySize; i++)
                {
                    var el = te.GetArrayElementAtIndex(i);
                    var t = el.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                    if (t != null) tex[el.FindPropertyRelative("first").stringValue] = (t, el.FindPropertyRelative("second.m_Scale").vector2Value, el.FindPropertyRelative("second.m_Offset").vector2Value);
                }
                var fa = so.FindProperty("m_SavedProperties.m_Floats");
                for (int i = 0; fa != null && i < fa.arraySize; i++)
                {
                    var el = fa.GetArrayElementAtIndex(i);
                    fl[el.FindPropertyRelative("first").stringValue] = el.FindPropertyRelative("second").floatValue;
                }
                var ca = so.FindProperty("m_SavedProperties.m_Colors");
                for (int i = 0; ca != null && i < ca.arraySize; i++)
                {
                    var el = ca.GetArrayElementAtIndex(i);
                    col[el.FindPropertyRelative("first").stringValue] = el.FindPropertyRelative("second").colorValue;
                }
                (Texture t, Vector2 s, Vector2 o) T(params string[] names)
                {
                    foreach (var k in names) if (tex.TryGetValue(k, out var v)) return v;
                    foreach (var k in names)    // looser: "_Albedo" matches "_AlbedoTex"
                        foreach (var kv in tex) if (kv.Key.IndexOf(k.Trim('_'), System.StringComparison.OrdinalIgnoreCase) >= 0) return kv.Value;
                    return (null, Vector2.one, Vector2.zero);
                }
                float F(float def, params string[] names) { foreach (var k in names) if (fl.TryGetValue(k, out var v)) return v; return def; }
                Color C(Color def, params string[] names) { foreach (var k in names) if (col.TryGetValue(k, out var v)) return v; return def; }

                var albedo = T("_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_Diffuse", "_Color");
                var normal = T("_BumpMap", "_NormalMap", "_Normal");
                var metal = T("_MetallicGlossMap", "_MetallicMap", "_Metallic", "_MaskMap");
                var occ = T("_OcclusionMap", "_Occlusion", "_AO");
                var emis = T("_EmissionMap", "_EmissiveColorMap", "_Emission");
                Color baseCol = C(Color.white, "_BaseColor", "_Color");
                float mode = F(0, "_Mode");
                // HDRP's mask map has metal in R and smoothness in A - the same channels URP reads from its metallic map
                bool hdrpMask = false;

                m.shader = lit;
                m.shaderKeywords = new string[0];
                m.SetFloat("_WorkflowMode", 1);
                if (albedo.t != null)
                {
                    m.SetTexture("_BaseMap", albedo.t);
                    m.SetTextureScale("_BaseMap", albedo.s);
                    m.SetTextureOffset("_BaseMap", albedo.o);
                }
                m.SetColor("_BaseColor", baseCol);
                if (normal.t != null)
                {
                    m.SetTexture("_BumpMap", normal.t);
                    m.SetFloat("_BumpScale", F(1, "_BumpScale", "_NormalScale"));
                    m.EnableKeyword("_NORMALMAP");
                    normals.Add(normal.t);
                }
                if (metal.t != null && !hdrpMask)
                {
                    m.SetTexture("_MetallicGlossMap", metal.t);
                    m.SetFloat("_Smoothness", F(1, "_GlossMapScale"));
                    m.SetFloat("_SmoothnessTextureChannel", 0);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                else
                {
                    m.SetFloat("_Metallic", F(0, "_Metallic"));
                    m.SetFloat("_Smoothness", Mathf.Min(0.6f, F(0.3f, "_Glossiness", "_Smoothness")));
                }
                if (occ.t != null)
                {
                    m.SetTexture("_OcclusionMap", occ.t);
                    m.SetFloat("_OcclusionStrength", F(1, "_OcclusionStrength"));
                    m.EnableKeyword("_OCCLUSIONMAP");
                }
                Color ec = C(Color.black, "_EmissionColor", "_EmissiveColor");
                if ((kw.Contains("_EMISSION") || tex.ContainsKey("_EmissiveColorMap")) && (emis.t != null || ec.maxColorComponent > 0.01f))
                {
                    if (emis.t != null) m.SetTexture("_EmissionMap", emis.t);
                    m.SetColor("_EmissionColor", ec.maxColorComponent > 0.01f ? ec : Color.white);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                bool twoSided = oldShader.IndexOf("two", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                oldShader.IndexOf("double", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                oldShader.IndexOf("2side", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                oldShader.IndexOf("cull", System.StringComparison.OrdinalIgnoreCase) >= 0 || F(2, "_Cull", "_CullMode") == 0;
                m.SetFloat("_Cull", twoSided ? 0 : 2);
                m.doubleSidedGI = twoSided;
                bool cutout = mode == 1 || kw.Contains("_ALPHATEST_ON") || oldShader.IndexOf("cutout", System.StringComparison.OrdinalIgnoreCase) >= 0
                              || oldShader.IndexOf("alpha", System.StringComparison.OrdinalIgnoreCase) >= 0 || oldShader.IndexOf("leaf", System.StringComparison.OrdinalIgnoreCase) >= 0;
                bool transparent = mode >= 2 || kw.Contains("_ALPHABLEND_ON") || kw.Contains("_ALPHAPREMULTIPLY_ON");
                m.SetFloat("_Surface", 0);
                m.SetFloat("_AlphaClip", 0);
                m.SetOverrideTag("RenderType", "Opaque");
                m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 0); m.SetFloat("_ZWrite", 1);
                m.renderQueue = -1;
                if (transparent)
                {
                    m.SetFloat("_Surface", 1);
                    m.SetFloat("_Blend", 0);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0);
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
                else if (cutout)
                {
                    m.SetFloat("_AlphaClip", 1);
                    m.SetFloat("_Cutoff", F(0.5f, "_Cutoff", "_AlphaCutoff"));
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                    m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
                EditorUtility.SetDirty(m);
            }
        }

        // ------------------------------------------------------------------ previews
        /// <summary>Renders every Resources/Models prefab (front, 3/4 and side, walking pose if animated) to PNG files.</summary>
        public static void RenderPreviews(string outDir, IEnumerable<string> names = null)
        {
            Directory.CreateDirectory(outDir);
            var sunGo = new GameObject("PreviewSun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.transform.rotation = Quaternion.Euler(35, 150, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.5f);
            RenderSettings.fog = false;
            var camGo = new GameObject("PreviewCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.35f, 0.37f, 0.4f);
            cam.fieldOfView = 30f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = Vector3.one * 5f;
            var fm = new Material(Shader.Find("Universal Render Pipeline/Lit")); fm.SetColor("_BaseColor", new Color(0.25f, 0.25f, 0.25f));
            floor.GetComponent<Renderer>().sharedMaterial = fm;

            const int W = 400, H = 400;
            var rt = new RenderTexture(W, H, 24);
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { OutDir });
            foreach (var g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                string name = Path.GetFileNameWithoutExtension(path);
                if (names != null && !names.Contains(name)) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var an = go.GetComponentInChildren<Animator>();
                bool sampling = false;
                if (an != null && an.runtimeAnimatorController is AnimatorController ac)
                {
                    // the walk clip of the Locomotion blend tree, posed a third of the way in
                    var tree = ac.layers[0].stateMachine.states.Select(s => s.state.motion).OfType<BlendTree>().FirstOrDefault();
                    var clip = tree != null && tree.children.Length > 1 ? tree.children[1].motion as AnimationClip : null;
                    if (clip != null)
                    {
                        AnimationMode.StartAnimationMode();
                        AnimationMode.BeginSampling();
                        AnimationMode.SampleAnimationClip(an.gameObject, clip, clip.length * 0.3f);
                        AnimationMode.EndSampling();
                        sampling = true;
                    }
                }
                var b = Bounds(go);
                floor.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
                float r = Mathf.Max(b.extents.magnitude, 0.05f);
                float dist = r / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                cam.nearClipPlane = dist * 0.02f; cam.farClipPlane = dist * 10f;
                var sheet = new Texture2D(W * 3, H, TextureFormat.RGB24, false);
                float[] yaws = { 0f, 35f, 90f };
                for (int v = 0; v < 3; v++)
                {
                    var dir = Quaternion.Euler(-12f, yaws[v], 0) * Vector3.forward; // camera in front (+Z) of the model
                    cam.transform.position = b.center + dir * dist;
                    cam.transform.LookAt(b.center);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, W, H), W * v, 0);
                }
                sheet.Apply();
                if (sampling) AnimationMode.StopAnimationMode();
                File.WriteAllBytes(Path.Combine(outDir, name + ".png"), sheet.EncodeToPNG());
                Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(go);
                cam.targetTexture = null;
                RenderTexture.active = null;
            }
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo); Object.DestroyImmediate(sunGo); Object.DestroyImmediate(floor);
        }

        /// <summary>Batch mode: build everything, render previews to the folder given after -s6dpreview, quit.</summary>
        public static void Batch()
        {
            var args = System.Environment.GetCommandLineArgs().ToList();
            int i = args.IndexOf("-s6dpreview");
            BuildAll();
            if (i >= 0 && i + 1 < args.Count) RenderPreviews(args[i + 1]);
            EditorApplication.Exit(0);
        }
    }
}
