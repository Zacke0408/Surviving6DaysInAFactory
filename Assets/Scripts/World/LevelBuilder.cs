using System;
using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace S6D
{
    /// <summary>Turns the ASCII maps in Level into the 3D factory.</summary>
    public static class LevelBuilder
    {
        const float C = Level.C, FH = Level.FH;
        static Level L;
        static Transform root, dyn;
        static Material wallMat, floorMat, tileMat, metalFloor, asphalt, roofMat, rust, metal, wood;
        static readonly HashSet<string> landingSkip = new HashSet<string>();

        public static IEnumerator Build(Level lvl, Action<float, string> progress)
        {
            L = lvl;
            landingSkip.Clear();
            L.Parse();
            root = new GameObject("Static").transform;
            root.SetParent(L.transform, false);
            dyn = new GameObject("Dynamic").transform;
            dyn.SetParent(L.transform, false);

            // old 1907 factory: brick walls if a Brick texture exists, otherwise concrete
            wallMat = AssetLib.HasTex("Brick") ? AssetLib.Surface("Brick", new Color(0.85f, 0.85f, 0.85f), 0.08f)
                                               : AssetLib.Surface("Concrete", new Color(0.78f, 0.78f, 0.77f), 0.1f);
            floorMat = AssetLib.Surface("ConcreteFloor", new Color(0.8f, 0.8f, 0.8f), 0.3f);
            tileMat = AssetLib.Surface("Tile", new Color(0.85f, 0.88f, 0.86f), 0.4f);
            metalFloor = AssetLib.Surface("Metal", new Color(0.65f, 0.65f, 0.68f), 0.45f, 0.7f);
            asphalt = AssetLib.Surface("Asphalt", new Color(0.9f, 0.9f, 0.92f), 0.55f);
            roofMat = AssetLib.Surface("Concrete", new Color(0.45f, 0.45f, 0.45f), 0.1f);
            rust = AssetLib.Surface("Rust", new Color(0.9f, 0.85f, 0.8f), 0.25f, 0.5f);
            metal = AssetLib.Surface("Metal", new Color(0.55f, 0.56f, 0.58f), 0.4f, 0.7f);
            wood = AssetLib.Surface("Wood", new Color(0.75f, 0.7f, 0.65f), 0.15f);

            progress(0.05f, "Pouring concrete...");
            yield return null;
            Ground();
            Walls();
            yield return null;
            progress(0.2f, "Building floors...");
            FloorsAndRoofs();
            yield return null;
            progress(0.3f, "Hanging doors...");
            DoorFrames();
            Fences();
            Vents();
            Ramps();
            Railings();
            Exterior();
            yield return null;
            progress(0.45f, "Placing machines...");
            PlaceObjects(true);
            yield return null;
            progress(0.55f, "Teaching the monsters to walk...");
            yield return null;
            Bake();
            yield return null;
            progress(0.75f, "Waking the robots...");
            PlaceObjects(false);
            Lamps();
            ReverbZones();
            yield return null;
            progress(0.85f, "Locking the gate...");
            StaticBatchingUtility.Combine(root.gameObject);
            yield return null;
        }

        // ------------------------------------------------------------------ helpers
        static float Z(int r) => (L.H - 1 - r) * C;
        static float X(int x) => x * C;
        static Vector3 P(int f, int x, int r) => L.CellPos(f, x, r);

        static int Hash(int x, int r, int s = 0) => Mathf.Abs((x * 73856093) ^ (r * 19349663) ^ (s * 83492791)) % 1000;

        static GameObject Box(Vector3 pos, Vector3 size, Material m, bool col = true, Transform parent = null, string n = "Block") => AssetLib.Block(parent ?? root, pos, size, m, col, n);

        static bool Indoor(int f, int x, int r)
        {
            if (f < 0 || f > 1 || x < 0 || r < 0 || x >= L.W || r >= L.H) return false;
            int id = L.Region[f][x, r];
            return id >= 0 && !L.Regions[id].outdoor;
        }

        static Level.RegionInfo Reg(int f, int x, int r)
        {
            if (x < 0 || r < 0 || x >= L.W || r >= L.H) return null;
            int id = L.Region[f][x, r];
            return id >= 0 ? L.Regions[id] : null;
        }

        static Material FloorMatFor(int f, int x, int r)
        {
            var reg = Reg(f, x, r);
            if (reg == null) return floorMat;
            if (reg.vent || reg.name == "Catwalk") return metalFloor;
            if (reg.name == "Medical Bay") return tileMat;
            return floorMat;
        }

        /// <summary>Rotation that faces away from the nearest wall.</summary>
        static Quaternion Face(int f, int x, int r, out bool againstWall)
        {
            var dirs = new[] { (0, -1, 0f), (1, 0, 90f), (0, 1, 180f), (-1, 0, 270f) }; // N, E, S, W (rotation that faces that way)
            foreach (var d in dirs)
            {
                char c = L.At(f, x + d.Item1, r + d.Item2);
                if (Level.IsWallish(c))
                {
                    againstWall = true;
                    return Quaternion.Euler(0, d.Item3 + 180f, 0);
                }
            }
            againstWall = false;
            return Quaternion.Euler(0, (Hash(x, r) % 4) * 90f, 0);
        }

        // ------------------------------------------------------------------ geometry
        static void Ground()
        {
            float w = L.W * C + 160f, d = L.H * C + 160f;
            var center = new Vector3((L.W - 1) * C * 0.5f, -0.5f, (L.H - 1) * C * 0.5f);
            if (!AssetLib.HasTex("Grass"))
            {
                var g = Box(center, new Vector3(w, 1f, d), asphalt, true, null, "Ground");
                g.GetComponent<MeshFilter>().sharedMesh = AssetLib.Box(new Vector3(w, 1f, d), 4f);
                return;
            }
            // asphalt yard around the factory, overgrown grass beyond it
            float yw = L.W * C + 4f, yd = L.H * C + 4f;
            var yard = Box(center, new Vector3(yw, 1f, yd), asphalt, true, null, "Ground");
            yard.GetComponent<MeshFilter>().sharedMesh = AssetLib.Box(new Vector3(yw, 1f, yd), 4f);
            var grassMat = AssetLib.Surface("Grass", new Color(0.7f, 0.72f, 0.65f), 0.2f);
            var field = Box(center + Vector3.down * 0.02f, new Vector3(w, 1f, d), grassMat, true, null, "Field");
            field.GetComponent<MeshFilter>().sharedMesh = AssetLib.Box(new Vector3(w, 1f, d), 3f);
        }

        static void Runs(int f, Func<int, int, bool> pred, Func<int, int, object> key, Action<int, int, int, object> build)
        {
            for (int r = 0; r < L.H; r++)
            {
                int x = 0;
                while (x < L.W)
                {
                    if (!pred(x, r)) { x++; continue; }
                    object k = key(x, r);
                    int x1 = x;
                    while (x1 + 1 < L.W && pred(x1 + 1, r) && Equals(key(x1 + 1, r), k)) x1++;
                    build(x, x1, r, k);
                    x = x1 + 1;
                }
            }
        }

        static void Walls()
        {
            for (int f = 0; f < 2; f++)
            {
                int ff = f;
                Runs(f, (x, r) => L.At(ff, x, r) == '#', (x, r) => 0, (x0, x1, r, k) =>
                {
                    float w = (x1 - x0 + 1) * C;
                    Box(new Vector3((X(x0) + X(x1)) * 0.5f, ff * FH + FH * 0.5f, Z(r)), new Vector3(w, FH, C), wallMat, true, null, "Wall");
                });
            }
        }

        static void FloorsAndRoofs()
        {
            // ground floor tiles (visual; the big ground collider is underneath)
            Runs(0, (x, r) => Indoor(0, x, r) || Level.IsDoor(L.At(0, x, r)) && (Indoor(0, x, r - 1) || Indoor(0, x, r + 1) || Indoor(0, x - 1, r) || Indoor(0, x + 1, r)),
                (x, r) => FloorMatFor(0, x, r), (x0, x1, r, k) =>
                {
                    Box(new Vector3((X(x0) + X(x1)) * 0.5f, 0.02f, Z(r)), new Vector3((x1 - x0 + 1) * C, 0.04f, C), (Material)k, false, null, "FloorTile");
                });
            // upper slabs (also the ground floor ceiling)
            Runs(1, (x, r) => { char u = L.At(1, x, r); return Level.IsFloorish(u) || Level.IsDoor(u); }, (x, r) => FloorMatFor(1, x, r), (x0, x1, r, k) =>
            {
                Box(new Vector3((X(x0) + X(x1)) * 0.5f, FH - 0.15f, Z(r)), new Vector3((x1 - x0 + 1) * C, 0.3f, C), (Material)k, true, null, "Slab");
            });
            // roofs
            Runs(0, (x, r) => RoofY(x, r) > 0, (x, r) => RoofY(x, r), (x0, x1, r, k) =>
            {
                float y = (float)k;
                Box(new Vector3((X(x0) + X(x1)) * 0.5f, y + 0.15f, Z(r)), new Vector3((x1 - x0 + 1) * C, 0.3f, C), roofMat, true, null, "Roof");
            });
        }

        public static float RoofY(int x, int r)
        {
            char u = L.At(1, x, r), g = L.At(0, x, r);
            if (Level.IsFloorish(u) || u == 'o') return 2 * FH;
            if (u == '#' || Level.IsDoor(u)) return 0f;
            if (Indoor(0, x, r)) return FH;
            return 0f;
        }

        public static float CeilingY(int f, int x, int r)
        {
            if (f == 1) return 2 * FH;
            char u = L.At(1, x, r);
            if (Level.IsFloorish(u) || Level.IsDoor(u)) return FH - 0.3f;
            float y = RoofY(x, r);
            return y > 0 ? y : FH;
        }

        static void DoorFrames()
        {
            for (int f = 0; f < 2; f++)
            {
                for (int r = 0; r < L.H; r++)
                {
                    for (int x = 0; x < L.W; x++)
                    {
                        char c = L.At(f, x, r);
                        if (!Level.IsDoor(c)) continue;
                        bool alongX = Level.IsWallish(L.At(f, x - 1, r)) || Level.IsWallish(L.At(f, x + 1, r));
                        if (Level.IsWallish(L.At(f, x, r - 1)) && Level.IsWallish(L.At(f, x, r + 1))) alongX = false;
                        Vector3 b = P(f, x, r);
                        float lintelH = FH - 2.5f;
                        if (alongX)
                        {
                            Box(b + new Vector3(-1.15f, FH * 0.5f, 0), new Vector3(0.7f, FH, C), wallMat, true, null, "Jamb");
                            Box(b + new Vector3(1.15f, FH * 0.5f, 0), new Vector3(0.7f, FH, C), wallMat, true, null, "Jamb");
                            Box(b + new Vector3(0, 2.5f + lintelH * 0.5f, 0), new Vector3(1.6f, lintelH, C), wallMat, true, null, "Lintel");
                        }
                        else
                        {
                            Box(b + new Vector3(0, FH * 0.5f, -1.15f), new Vector3(C, FH, 0.7f), wallMat, true, null, "Jamb");
                            Box(b + new Vector3(0, FH * 0.5f, 1.15f), new Vector3(C, FH, 0.7f), wallMat, true, null, "Jamb");
                            Box(b + new Vector3(0, 2.5f + lintelH * 0.5f, 0), new Vector3(C, lintelH, 1.6f), wallMat, true, null, "Lintel");
                        }
                    }
                }
            }
        }

        static void SpawnDoorLeaves()
        {
            for (int f = 0; f < 2; f++)
            {
                for (int r = 0; r < L.H; r++)
                {
                    for (int x = 0; x < L.W; x++)
                    {
                        char c = L.At(f, x, r);
                        if (!Level.IsDoor(c)) continue;
                        bool alongX = Level.IsWallish(L.At(f, x - 1, r)) || Level.IsWallish(L.At(f, x + 1, r));
                        if (Level.IsWallish(L.At(f, x, r - 1)) && Level.IsWallish(L.At(f, x, r + 1))) alongX = false;
                        DoorKind kind = c == 'D' ? DoorKind.Normal : c == 'K' ? DoorKind.Keypad : c == 'P' ? DoorKind.Power : DoorKind.Locked;
                        int key = (c >= '1' && c <= '9') ? c - '0' : 0;
                        var d = Door.Create(dyn, P(f, x, r), alongX, kind, key, f + "_" + x + "_" + r);
                        L.Doors.Add(d);
                    }
                }
            }
        }

        static void Fences()
        {
            var chain = AssetLib.Cutout("ChainLink", new Color(0.7f, 0.7f, 0.72f));
            var post = AssetLib.Solid(new Color(0.3f, 0.3f, 0.3f), 0.4f, 0.8f);
            float h = 3.6f;
            for (int r = 0; r < L.H; r++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    if (L.At(0, x, r) != 'F') continue;
                    Vector3 b = P(0, x, r);
                    AssetLib.Cyl(root, b + Vector3.up * h * 0.5f, 0.1f, h, post);
                    bool hx = Level.IsFence(L.At(0, x - 1, r)) || Level.IsFence(L.At(0, x + 1, r));
                    bool hz = Level.IsFence(L.At(0, x, r - 1)) || Level.IsFence(L.At(0, x, r + 1));
                    if (!hx && !hz) hx = true;
                    if (hx)
                    {
                        Box(b + Vector3.up * h * 0.5f, new Vector3(C, h, 0.05f), chain, true, null, "Fence");
                        Box(b + Vector3.up * (h + 0.05f), new Vector3(C, 0.05f, 0.05f), post, false, null, "Wire");
                    }
                    if (hz)
                    {
                        Box(b + Vector3.up * h * 0.5f, new Vector3(0.05f, h, C), chain, true, null, "Fence");
                        Box(b + Vector3.up * (h + 0.05f), new Vector3(0.05f, 0.05f, C), post, false, null, "Wire");
                    }
                }
            }
            // the gate (blocking collider is static; leaves are dynamic so they can open in the ending)
            for (int r = 0; r < L.H; r++)
            {
                int x0 = -1, x1 = -1;
                for (int x = 0; x < L.W; x++) if (L.At(0, x, r) == 'G') { if (x0 < 0) x0 = x; x1 = x; }
                if (x0 < 0) continue;
                float left = X(x0) - C * 0.5f, right = X(x1) + C * 0.5f, z = Z(r);
                var blocker = new GameObject("GateBlocker");
                blocker.transform.SetParent(root, false);
                blocker.transform.position = new Vector3((left + right) * 0.5f, 2f, z);
                blocker.AddComponent<BoxCollider>().size = new Vector3(right - left, 4f, 0.3f);
                L.AddMarker("gate", new Vector3((left + right) * 0.5f, 0, z), Quaternion.identity);
                L.AddMarker("gateBlocker", blocker.transform.position, Quaternion.identity);
                gateLeft = left; gateRight = right; gateZ = z;
            }
        }

        static float gateLeft, gateRight, gateZ;

        static void SpawnGate()
        {
            if (gateRight <= gateLeft) return;
            var go = new GameObject("Gate");
            go.transform.SetParent(dyn, false);
            go.transform.position = new Vector3((gateLeft + gateRight) * 0.5f, 0, gateZ);
            var gate = go.AddComponent<Gate>();
            var m = AssetLib.Surface("Rust", new Color(0.6f, 0.55f, 0.5f), 0.3f, 0.6f);
            float half = (gateRight - gateLeft) * 0.5f;
            Transform Leaf(float hingeX, float dir)
            {
                var t = new GameObject("Leaf").transform;
                t.SetParent(go.transform, false);
                t.position = new Vector3(hingeX, 0, gateZ);
                for (float s = 0.1f; s < half; s += 0.3f) AssetLib.Block(t, new Vector3(dir * s, 1.9f, 0), new Vector3(0.05f, 3.6f, 0.05f), m, false, "Bar");
                AssetLib.Block(t, new Vector3(dir * half * 0.5f, 0.3f, 0), new Vector3(half, 0.1f, 0.08f), m, false, "Rail");
                AssetLib.Block(t, new Vector3(dir * half * 0.5f, 3.5f, 0), new Vector3(half, 0.1f, 0.08f), m, false, "Rail");
                return t;
            }
            gate.leafL = Leaf(gateLeft, 1f);
            gate.leafR = Leaf(gateRight, -1f);
            AssetLib.Block(go.transform, new Vector3(0, 1.6f, 0.05f), new Vector3(0.6f, 0.4f, 0.12f), AssetLib.Solid(new Color(0.3f, 0.3f, 0.32f), 0.6f, 1f), false, "Chains");
            AssetLib.Block(go.transform, new Vector3(0, 1.4f, 0.1f), new Vector3(0.15f, 0.2f, 0.08f), AssetLib.Solid(new Color(0.6f, 0.5f, 0.2f), 0.6f, 1f), false, "Padlock");
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 1.8f, 0); col.size = new Vector3(gateRight - gateLeft, 3.6f, 0.4f);
            L.AddMarker("gateObj", go.transform.position, Quaternion.identity);
            Game.I.GateRef = gate;
        }

        static void Vents()
        {
            var grate = AssetLib.Cutout("ChainLink", new Color(0.4f, 0.4f, 0.42f));
            for (int r = 0; r < L.H; r++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    char c = L.At(0, x, r);
                    if (!Level.IsVent(c)) continue;
                    Vector3 b = P(0, x, r);
                    Box(b + new Vector3(0, 1.2f + (FH - 1.2f) * 0.5f, 0), new Vector3(C, FH - 1.2f, C), wallMat, true, null, "VentBlock");
                    Box(b + new Vector3(0, 1.17f, 0), new Vector3(C, 0.06f, C), metal, false, null, "VentCeiling");
                    Box(b + new Vector3(0, 0.03f, 0), new Vector3(C, 0.06f, C), metalFloor, false, null, "VentFloor");
                    if (c != 'V') continue;
                    foreach (var d in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                    {
                        char n = L.At(0, x + d.Item1, r + d.Item2);
                        if (!Level.IsFloorish(n)) continue;
                        Vector3 e = b + new Vector3(d.Item1 * C * 0.5f, 0.6f, -d.Item2 * C * 0.5f);
                        Vector3 s = d.Item1 != 0 ? new Vector3(0.05f, 1.2f, C) : new Vector3(C, 1.2f, 0.05f);
                        Box(e, s, grate, true, null, "VentGrate");
                    }
                }
            }
        }

        static void Ramps()
        {
            for (int x = 0; x < L.W; x++)
            {
                int r = 0;
                while (r < L.H)
                {
                    if (L.At(0, x, r) != '/') { r++; continue; }
                    int r0 = r, r1 = r;
                    while (r1 + 1 < L.H && L.At(0, x, r1 + 1) == '/') r1++;
                    bool topNorth = Level.IsFloorish(L.At(1, x, r0 - 1));
                    int n = r1 - r0 + 1;
                    float len = n * C;
                    float zb = topNorth ? Z(r1) - C * 0.5f : Z(r0) + C * 0.5f;
                    float zt = topNorth ? Z(r0) + C * 0.5f : Z(r1) - C * 0.5f;
                    float dir = topNorth ? 1f : -1f;
                    float ang = Mathf.Atan2(FH, len) * Mathf.Rad2Deg;
                    var ramp = new GameObject("RampCollider");
                    ramp.transform.SetParent(root, false);
                    ramp.transform.position = new Vector3(X(x), FH * 0.5f - 0.12f, (zb + zt) * 0.5f);
                    ramp.transform.rotation = Quaternion.Euler(-ang * dir, 0, 0);
                    ramp.AddComponent<BoxCollider>().size = new Vector3(C - 0.3f, 0.25f, Mathf.Sqrt(len * len + FH * FH));
                    int steps = 20;
                    float sd = len / steps, sh = FH / steps;
                    for (int i = 0; i < steps; i++)
                    {
                        float zc = zb + dir * (i + 0.5f) * sd;
                        float hgt = (i + 1) * sh;
                        Box(new Vector3(X(x), hgt * 0.5f, zc), new Vector3(C - 0.3f, hgt, sd), floorMat, false, null, "Step");
                    }
                    int topR = topNorth ? r0 : r1;
                    landingSkip.Add(x + "_" + topR + "_" + (topNorth ? "N" : "S"));
                    r = r1 + 1;
                }
            }
        }

        static void Railings()
        {
            var m = AssetLib.Solid(new Color(0.65f, 0.55f, 0.15f), 0.4f, 0.6f);
            for (int r = 0; r < L.H; r++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    if (L.At(1, x, r) != 'o') continue;
                    foreach (var d in new[] { (0, -1, "N"), (1, 0, "E"), (0, 1, "S"), (-1, 0, "W") })
                    {
                        char n = L.At(1, x + d.Item1, r + d.Item2);
                        if (!Level.IsFloorish(n)) continue;
                        if (landingSkip.Contains(x + "_" + r + "_" + d.Item3)) continue;
                        Vector3 b = P(1, x, r) + new Vector3(d.Item1 * C * 0.5f, 0, -d.Item2 * C * 0.5f);
                        bool along = d.Item1 == 0;
                        Vector3 rail = along ? new Vector3(C, 0.06f, 0.06f) : new Vector3(0.06f, 0.06f, C);
                        Box(b + Vector3.up * 1.05f, rail, m, false, null, "Rail");
                        Box(b + Vector3.up * 0.55f, rail, m, false, null, "Rail");
                        for (int i = -1; i <= 1; i++)
                            Box(b + (along ? new Vector3(i * C * 0.5f, 0.52f, 0) : new Vector3(0, 0.52f, i * C * 0.5f)), new Vector3(0.06f, 1.05f, 0.06f), m, false, null, "Post");
                        var col = new GameObject("RailCollider");
                        col.transform.SetParent(root, false);
                        col.transform.position = b + Vector3.up * 0.6f;
                        col.AddComponent<BoxCollider>().size = along ? new Vector3(C, 1.2f, 0.1f) : new Vector3(0.1f, 1.2f, C);
                    }
                }
            }
        }

        static void Exterior()
        {
            // chimneys
            AssetLib.Cyl(root, new Vector3(X(16), 2 * FH + 7f, Z(12)), 2.2f, 14f, AssetLib.Surface("Concrete", new Color(0.5f, 0.42f, 0.38f), 0.1f), true);
            AssetLib.Cyl(root, new Vector3(X(26), 2 * FH + 5f, Z(10)), 1.8f, 10f, AssetLib.Surface("Concrete", new Color(0.5f, 0.42f, 0.38f), 0.1f), true);
            // sign above the main entrance
            var sign = Box(new Vector3(X(21), 3.8f, Z(26) - C * 0.5f - 0.15f), new Vector3(9f, 2.0f, 0.2f), rust, false, null, "Sign");
            var tgo = new GameObject("SignText");
            tgo.transform.SetParent(sign.transform, false);
            tgo.transform.localPosition = new Vector3(0, 0, -0.12f);
            tgo.transform.localRotation = Quaternion.identity;
            var tm = tgo.AddComponent<TextMesh>();
            tm.text = "LINDQVIST ROBOTICS\nEST. 1907";
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            tm.characterSize = 0.12f;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.6f, 0.08f, 0.05f);

            // Nick's car outside the gate
            var car = new GameObject("NicksCar").transform;
            car.SetParent(root, false);
            car.position = new Vector3(X(24) + 2f, 0, Z(35) - 9f);
            car.rotation = Quaternion.Euler(0, 20f, 0);
            var paint = AssetLib.Solid(new Color(0.3f, 0.1f, 0.08f), 0.6f, 0.4f);
            AssetLib.Block(car, new Vector3(0, 0.7f, 0), new Vector3(1.8f, 0.7f, 4.3f), paint, true, "Body");
            AssetLib.Block(car, new Vector3(0, 1.3f, -0.3f), new Vector3(1.6f, 0.6f, 2.2f), AssetLib.Solid(new Color(0.05f, 0.06f, 0.07f), 0.9f, 0.2f), false, "Cabin");
            foreach (var wx in new[] { -0.85f, 0.85f }) foreach (var wz in new[] { -1.4f, 1.4f })
                AssetLib.Cyl(car, new Vector3(wx, 0.35f, wz), 0.7f, 0.25f, AssetLib.Solid(new Color(0.05f, 0.05f, 0.05f))).transform.localRotation = Quaternion.Euler(0, 0, 90);
            for (int s = -1; s <= 1; s += 2)
            {
                AssetLib.Block(car, new Vector3(s * 0.6f, 0.8f, 2.16f), new Vector3(0.3f, 0.15f, 0.02f), AssetLib.Emissive(new Color(1f, 0.95f, 0.8f), 4f), false, "Headlight");
                var hl = new GameObject("HeadlightBeam");
                hl.transform.SetParent(car, false);
                hl.transform.localPosition = new Vector3(s * 0.6f, 0.8f, 2.3f);
                hl.transform.localRotation = Quaternion.Euler(8f, -15f, 0);
                var l = hl.AddComponent<Light>();
                l.type = LightType.Spot; l.range = 30f; l.spotAngle = 45f; l.intensity = 6f; l.color = new Color(1f, 0.95f, 0.85f); l.shadows = LightShadows.None;
            }
            AssetLib.ReplaceVisual(car.gameObject, "Car", 1.6f);
            L.AddMarker("car", car.position, car.rotation);

            // dead trees beyond the fence
            var bark = AssetLib.Solid(new Color(0.1f, 0.09f, 0.08f), 0.1f);
            var rnd = new System.Random(7);
            for (int i = 0; i < 46; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                Vector3 c = new Vector3((L.W - 1) * C * 0.5f, 0, (L.H - 1) * C * 0.5f);
                float rx = (L.W * C * 0.5f + 12f + (float)rnd.NextDouble() * 50f);
                float rz = (L.H * C * 0.5f + 12f + (float)rnd.NextDouble() * 50f);
                Vector3 p = c + new Vector3(Mathf.Cos(a) * rx, 0, Mathf.Sin(a) * rz);
                float h = 6f + (float)rnd.NextDouble() * 8f;
                AssetLib.Cyl(root, p + Vector3.up * h * 0.5f, 0.35f, h, bark);
                for (int b = 0; b < 4; b++)
                {
                    float yaw = (float)rnd.NextDouble() * 360f;
                    var rotB = Quaternion.Euler(-35f - b * 8f, yaw, 0);
                    var br = AssetLib.Block(root, p + Vector3.up * (h * (0.55f + b * 0.1f)) + rotB * Vector3.forward * 1.2f, new Vector3(0.12f, 0.12f, 2.6f), bark, false, "Branch");
                    br.transform.rotation = rotB;
                }
            }
        }

        // ------------------------------------------------------------------ objects
        static void PlaceObjects(bool staticPhase)
        {
            if (!staticPhase) { SpawnDoorLeaves(); SpawnGate(); }
            for (int f = 0; f < 2; f++)
            {
                for (int r = 0; r < L.H; r++)
                {
                    for (int x = 0; x < L.W; x++)
                    {
                        char c = L.At(f, x, r);
                        if (c == '.' || c == '_' || c == ',' || c == '#' || c == ' ' || c == 'o') { if (!staticPhase && Indoor(f, x, r)) Debris(f, x, r); continue; }
                        if (staticPhase) StaticObject(f, x, r, c); else DynamicObject(f, x, r, c);
                    }
                }
            }
        }

        static void Debris(int f, int x, int r)
        {
            int h = Hash(x, r, f + 3);
            if (h % 11 != 0) return;
            Vector3 b = P(f, x, r) + new Vector3((h % 7 - 3) * 0.3f, 0, (h % 5 - 2) * 0.4f);
            var m = h % 2 == 0 ? wood : rust;
            var d = Box(b + Vector3.up * 0.05f, new Vector3(0.3f + (h % 3) * 0.3f, 0.06f + (h % 4) * 0.04f, 0.2f + (h % 5) * 0.15f), m, false, dyn, "Debris");
            d.transform.rotation = Quaternion.Euler(0, h % 180, 0);
            if (h % 3 == 0)
            {
                var paper = Box(b + new Vector3(0.6f, 0.01f, 0.3f), new Vector3(0.21f, 0.005f, 0.29f), AssetLib.Solid(new Color(0.6f, 0.58f, 0.5f)), false, dyn, "Paper");
                paper.transform.rotation = Quaternion.Euler(0, h % 90, 0);
            }
        }

        static void StaticObject(int f, int x, int r, char c)
        {
            Vector3 b = P(f, x, r);
            var rot = Face(f, x, r, out bool wall);
            Vector3 back = rot * Vector3.back;
            string id = f + "_" + x + "_" + r;
            switch (c)
            {
                case 'b':
                    L.HideSpots.Add(HidingSpot.Create(HideKind.Barrel, root, b + back * (wall ? 0.6f : 0f), rot, id));
                    break;
                case 'l':
                    L.HideSpots.Add(HidingSpot.Create(HideKind.Locker, root, b + back * (wall ? 0.75f : 0f), rot, id));
                    break;
                case 't':
                    L.HideSpots.Add(HidingSpot.Create(HideKind.Dumpster, root, b + back * (wall ? 0.5f : 0f), rot, id));
                    break;
                case 'u':
                    L.HideSpots.Add(HidingSpot.Create(HideKind.Bed, root, b + back * (wall ? 0.3f : 0f), rot * Quaternion.Euler(0, 90f, 0), id));
                    break;
                case 's': Shelf(f, x, r, b); break;
                case 'c': Crates(b, x, r); break;
                case 'm': Machine(b, x, r); break;
                case 'k': Conveyor(f, x, r, b); break;
                case 'w':
                {
                    var wb = new GameObject("Workbench").transform;
                    wb.SetParent(root, false);
                    wb.position = b;
                    Box(new Vector3(0, 0.45f, 0), new Vector3(2.2f, 0.9f, 1f), wood, true, wb, "Bench");
                    Box(new Vector3(-0.5f, 0.95f, 0), new Vector3(0.4f, 0.1f, 0.3f), rust, false, wb, "Vise");
                    Box(new Vector3(0.4f, 0.93f, 0.1f), new Vector3(0.5f, 0.05f, 0.1f), metal, false, wb, "Tools");
                    AssetLib.ReplaceVisual(wb.gameObject, "Workbench", 1.0f);
                    break;
                }
                case 'T': Truck(b); break;
                case 'S':
                {
                    var reg = Reg(f, x, r);
                    var sp = SavePoint.Create(root, b + back * (wall ? 0.9f : 0f), rot, "save_" + id, reg != null ? reg.name : "");
                    L.SavePoints.Add(sp);
                    break;
                }
            }
        }

        static void DynamicObject(int f, int x, int r, char c)
        {
            Vector3 b = P(f, x, r);
            var rot = Face(f, x, r, out bool wall);
            Vector3 back = rot * Vector3.back;
            string id = f + "_" + x + "_" + r;
            Vector3 floorY = Vector3.up * 0.05f;
            void Item(ItemType t, int n, int key = 0) => Pickup.Spawn(t, n, key, b + floorY + new Vector3(((Hash(x, r) % 5) - 2) * 0.15f, 0, ((Hash(r, x) % 5) - 2) * 0.15f), id);
            void Note(string nid) => NoteObject.Spawn(dyn, nid, b + back * (wall ? 1.0f : 0f), rot);

            switch (c)
            {
                case 'a': Item(ItemType.PistolAmmo, 8); return;
                case 'n': Item(ItemType.RifleAmmo, 5); return;
                case 'e': Item(ItemType.Food, 1); return;
                case 'h': Item(ItemType.Healthkit, 1); return;
                case 'y': Item(ItemType.Battery, 1); return;
                case 'p': Item(ItemType.RobotPart, 1); return;
                case 'r':
                {
                    var go = new GameObject("BrokenRobot");
                    go.transform.SetParent(dyn, false);
                    go.transform.position = b;
                    go.transform.rotation = rot * Quaternion.Euler(0, (Hash(x, r) % 60) - 30, 0);
                    var rig = Characters.Robot(go.transform, Hash(x, r) % 2);
                    rig.pose = Hash(x, r) % 3 == 0 ? RigPose.Dead : RigPose.Sit;
                    rig.SetEyes(false);
                    if (rig.pose == RigPose.Sit) go.transform.position += back * 0.6f;
                    go.AddComponent<BrokenRobot>().rig = rig;
                    var col = go.AddComponent<BoxCollider>();
                    col.center = new Vector3(0, 0.5f, 0); col.size = new Vector3(0.8f, 1f, 0.8f);
                    return;
                }
                case 'x': L.AddMarker("robot", b, rot); return;
                case 'Z': L.AddMarker("stalker", b, rot); return;
                case 'C': L.AddMarker("chainsaw", b, rot); return;
                case 'Y': L.AddMarker("crawler", b, rot); return;
                case '@': L.AddMarker("start", b, Quaternion.Euler(0, 0, 0)); return;
                case 'B': L.AddMarker("boss", b, Quaternion.Euler(0, 180, 0)); return;
                case '(': L.AddMarker("loot", b, rot); return;
                case 'Q':
                    L.Floodlights.Add(Floodlight.Create(dyn, b, P(0, 22, 4)));
                    return;
            }

            if (f == 0)
            {
                switch (c)
                {
                    case '!': Item(ItemType.Flashlight, 1); break;
                    case '$': Note("news"); break;
                    case '%': Note("founder"); break;
                    case '&': Item(ItemType.Pistol, 1); break;
                    case '=': Item(ItemType.Knife, 1); break;
                    case '?': Note("workshop"); break;
                    case '|': Note("guard"); break;
                    case '^': Note("power"); break;
                    case ';': Note("code"); break;
                    case ':': Note("chainsaw"); break;
                    case '"': Item(ItemType.Key, 1, 2); break;
                    case '~': FuseBox.Create(dyn, b + back * 0.2f, rot); break;
                    case ']': Valve.Create(dyn, b + back * 0.3f, rot, 0); break;
                    case '{': Valve.Create(dyn, b + back * 0.3f, rot, 1); break;
                    case '}': Valve.Create(dyn, b + back * 0.3f, rot, 2); break;
                    case '[': Cage.Create(dyn, b); L.AddMarker("elsa", b, Quaternion.Euler(0, 270, 0)); break;
                    case '+': L.AddMarker("greta", b, rot); break;
                }
            }
            else
            {
                switch (c)
                {
                    case '!': Note("manager"); break;
                    case '$': Item(ItemType.AK47, 1); break;
                    case '&': Item(ItemType.Rifle, 1); break;
                    case '*': Pickup.Spawn(ItemType.Backpack, 1, 0, b + floorY, id); break;
                    case '=': Item(ItemType.Fuse, 1); break;
                    case '?': Note("repairman"); break;
                    case '<': Note("elsa"); break;
                    case '>': Note("nurse"); break;
                    case '+': L.AddMarker("omar", b, rot); break;
                }
            }
        }

        static void Shelf(int f, int x, int r, Vector3 b)
        {
            bool alongZ = L.At(f, x, r - 1) == 's' || L.At(f, x, r + 1) == 's';
            var size = new Vector3(1.1f, 3.2f, C); // local: runs along z, rotated below
            var m = AssetLib.Surface("Metal", new Color(0.35f, 0.38f, 0.36f), 0.3f, 0.6f);
            var frame = new GameObject("Shelf");
            frame.transform.SetParent(root, false);
            frame.transform.position = b;
            frame.AddComponent<BoxCollider>().center = new Vector3(0, 1.6f, 0);
            frame.GetComponent<BoxCollider>().size = size;
            for (int i = 0; i < 4; i++) AssetLib.Block(frame.transform, new Vector3(0, 0.2f + i * 0.95f, 0), new Vector3(size.x, 0.05f, size.z), m, false, "Plank");
            foreach (var sx in new[] { -0.5f, 0.5f }) foreach (var sz in new[] { -0.5f, 0.5f })
                AssetLib.Block(frame.transform, new Vector3(sx * (size.x - 0.05f), 1.6f, sz * (size.z - 0.05f)), new Vector3(0.05f, 3.2f, 0.05f), m, false, "Upright");
            for (int i = 0; i < 4; i++)
            {
                int h = Hash(x, r, i);
                if (h % 3 == 0) continue;
                float off = (h % 5 - 2) * 0.4f;
                var box = AssetLib.Block(frame.transform, new Vector3(0, 0.4f + i * 0.95f, off), new Vector3(0.5f + h % 3 * 0.1f, 0.35f, 0.5f), h % 2 == 0 ? wood : AssetLib.Surface("Cloth", new Color(0.5f, 0.45f, 0.35f)), false, "Box");
                box.transform.localRotation = Quaternion.Euler(0, h % 30, 0);
            }
            frame.transform.rotation = Quaternion.Euler(0, alongZ ? 0f : 90f, 0);
            AssetLib.ReplaceVisual(frame, "Shelf", 3.2f);
        }

        static void Crates(Vector3 b, int x, int r)
        {
            int h = Hash(x, r);
            var grp = new GameObject("Crates").transform;
            grp.SetParent(root, false);
            grp.position = b;
            Box(new Vector3(0, 0.6f, 0), new Vector3(1.2f, 1.2f, 1.2f), wood, true, grp, "Crate");
            if (h % 2 == 0) Box(new Vector3(0.1f, 1.6f, -0.1f), new Vector3(0.8f, 0.8f, 0.8f), wood, true, grp, "Crate").transform.localRotation = Quaternion.Euler(0, h % 40, 0);
            if (h % 3 == 0) Box(new Vector3(1.0f, 0.4f, 0.6f), new Vector3(0.8f, 0.8f, 0.8f), wood, true, grp, "Crate");
            AssetLib.ReplaceVisual(grp.gameObject, "Crates", 1.2f);
        }

        static void Machine(Vector3 b, int x, int r)
        {
            int h = Hash(x, r);
            var go = new GameObject("Machine");
            go.transform.SetParent(root, false);
            go.transform.position = b;
            go.transform.rotation = Quaternion.Euler(0, (h % 4) * 90f, 0);
            var t = go.transform;
            AssetLib.Block(t, new Vector3(0, 1.1f, 0), new Vector3(2.4f, 2.2f, 2.2f), rust, true, "Base");
            AssetLib.Cyl(t, new Vector3(0.5f, 2.6f, 0.3f), 1.0f, 1.0f, metal, false, "Tank");
            AssetLib.Block(t, new Vector3(-0.7f, 2.4f, -0.5f), new Vector3(0.15f, 0.6f, 0.15f), metal, false, "Pipe");
            AssetLib.Block(t, new Vector3(1.21f, 1.4f, 0.4f), new Vector3(0.02f, 0.5f, 0.7f), AssetLib.Solid(new Color(0.1f, 0.1f, 0.1f), 0.8f), false, "Panel");
            AssetLib.Block(t, new Vector3(1.22f, 1.55f, 0.6f), new Vector3(0.02f, 0.06f, 0.06f), AssetLib.Emissive(h % 2 == 0 ? new Color(1f, 0.1f, 0.05f) : new Color(1f, 0.6f, 0.1f), 2f), false, "Indicator");
            if (h % 3 == 0)
            {
                // half-finished robot on the machine
                var arm = AssetLib.Block(t, new Vector3(-0.2f, 2.5f, 0), new Vector3(0.18f, 0.9f, 0.18f), metal, false, "RobotArm");
                arm.transform.localRotation = Quaternion.Euler(0, 0, 35f);
                AssetLib.Block(t, new Vector3(-0.2f, 2.4f, 0.6f), new Vector3(0.4f, 0.35f, 0.4f), rust, false, "RobotHead");
                AssetLib.Block(t, new Vector3(-0.2f, 2.42f, 0.81f), new Vector3(0.12f, 0.06f, 0.02f), AssetLib.Solid(Color.black, 0.9f), false, "DeadEye");
            }
            AssetLib.ReplaceVisual(go, h % 3 == 0 ? "MachineWithRobot" : "Machine", 3.1f);
        }

        static void Conveyor(int f, int x, int r, Vector3 b)
        {
            bool alongX = L.At(f, x - 1, r) == 'k' || L.At(f, x + 1, r) == 'k';
            var size = new Vector3(1.6f, 0.9f, C); // local: belt runs along z, rotated for x-runs
            var cv = new GameObject("Conveyor").transform;
            cv.SetParent(root, false);
            cv.position = b;
            cv.rotation = Quaternion.Euler(0, alongX ? 90f : 0f, 0);
            Box(new Vector3(0, 0.45f, 0), size, AssetLib.Surface("Metal", new Color(0.3f, 0.3f, 0.3f), 0.3f, 0.6f), true, cv, "Frame");
            Box(new Vector3(0, 0.91f, 0), new Vector3(size.x * 0.98f, 0.02f, size.z * 0.8f), AssetLib.Solid(new Color(0.08f, 0.08f, 0.08f), 0.2f), false, cv, "Belt");
            int h = Hash(x, r);
            GameObject part = null;
            if (h % 3 == 0) (part = Box(new Vector3(0, 1.1f, 0), new Vector3(0.5f, 0.35f, 0.5f), rust, false, cv, "RobotPartOnBelt")).transform.localRotation = Quaternion.Euler(0, h % 90, 0);
            if (AssetLib.ReplaceVisual(cv.gameObject, "Conveyor", 0.95f))
            {
                // the belt model is stretched to run the whole cell, so neighbouring belts join up
                var m = cv.Find("Conveyor_Model");
                if (m != null && AssetLib.LocalBounds(cv, m.GetComponentsInChildren<Renderer>(), out var mb) && mb.size.z > 0.1f)
                {
                    m.localScale = Vector3.Scale(m.localScale, new Vector3(1f, 1f, C / mb.size.z));
                    AssetLib.LocalBounds(cv, m.GetComponentsInChildren<Renderer>(), out mb);
                    m.localPosition -= new Vector3(mb.center.x, 0, mb.center.z);
                }
                if (part != null)
                {
                    foreach (var pr in part.GetComponentsInChildren<Renderer>()) pr.enabled = true;
                    part.transform.localPosition = new Vector3(0, 1.12f, 0);
                    AssetLib.ReplaceVisualFit(part, "Item_RobotPart");
                }
            }
        }

        static void Truck(Vector3 b)
        {
            var go = new GameObject("Truck");
            go.transform.SetParent(root, false);
            go.transform.position = b;
            var t = go.transform;
            AssetLib.Block(t, new Vector3(0, 2.0f, 0), new Vector3(2.6f, 3.2f, 7f), AssetLib.Surface("Rust", new Color(0.6f, 0.65f, 0.7f), 0.3f, 0.5f), true, "Trailer");
            AssetLib.Block(t, new Vector3(0, 1.4f, 4.6f), new Vector3(2.4f, 2.4f, 2.2f), AssetLib.Solid(new Color(0.35f, 0.15f, 0.1f), 0.5f, 0.4f), true, "Cab");
            foreach (var wx in new[] { -1.2f, 1.2f }) foreach (var wz in new[] { -2.5f, 2.5f, 4.6f })
                AssetLib.Cyl(t, new Vector3(wx, 0.5f, wz), 1f, 0.4f, AssetLib.Solid(new Color(0.05f, 0.05f, 0.05f))).transform.localRotation = Quaternion.Euler(0, 0, 90);
            AssetLib.ReplaceVisual(go, "Truck", 3.6f);
        }

        // ------------------------------------------------------------------ navmesh, lights, reverb
        static void Bake()
        {
            var surf = L.gameObject.AddComponent<NavMeshSurface>();
            surf.collectObjects = CollectObjects.Children;
            surf.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surf.agentTypeID = 0;
            surf.BuildNavMesh();
            try
            {
                var st = NavMesh.CreateSettings();
                st.agentRadius = 0.28f;
                st.agentHeight = 0.8f;
                st.agentClimb = 0.4f;
                st.agentSlope = 45f;
                var s2 = L.gameObject.AddComponent<NavMeshSurface>();
                s2.collectObjects = CollectObjects.Children;
                s2.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                s2.agentTypeID = st.agentTypeID;
                s2.BuildNavMesh();
                L.CrawlerAgentType = st.agentTypeID;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Crawler navmesh failed, crawler uses the normal navmesh: " + e.Message);
                L.CrawlerAgentType = 0;
            }
        }

        static void Lamps()
        {
            var warm = new Color(1f, 0.88f, 0.7f);
            foreach (var reg in L.Regions)
            {
                if (reg.outdoor || reg.dark || reg.vent) continue;
                bool hall = reg.name == "Assembly Hall";
                bool any = false;
                foreach (var c in reg.cells)
                {
                    bool grid = hall ? (c.x % 4 == 1 && c.y % 4 == 1) : (c.x % 3 == 1 && c.y % 3 == 1);
                    if (!grid) continue;
                    if (L.At(reg.floor, c.x, c.y) == '/') continue;
                    float ceil = reg.floor == 0 ? CeilingY(0, c.x, c.y) : CeilingY(1, c.x, c.y);
                    bool flick = Hash(c.x, c.y, 9) % 10 < 3;
                    Vector3 p = P(reg.floor, c.x, c.y);
                    p.y = ceil;
                    // hall: big caged industrial lamps on long cables. Rooms: the same lamp on its chains,
                    // or a bare buzzing fluorescent tube for the flickering ones.
                    bool tube = !hall && flick;
                    float hang = hall ? 2.6f : tube ? 0.05f : 0.75f;
                    L.Lamps.Add(FlickerLight.Create(dyn, p, hang, flick, hall, tube ? new Color(0.85f, 0.95f, 1f) : warm, hall ? 3f : 1.8f, hall ? 15f : 9f,
                        tube ? "Lamp_Tube" : "Lamp_Hanging", tube ? 0.035f : 0.75f));
                    any = true;
                }
                if (!any && reg.cells.Count > 0)
                {
                    var c = reg.cells[reg.cells.Count / 2];
                    Vector3 p = P(reg.floor, c.x, c.y);
                    p.y = reg.floor == 0 ? CeilingY(0, c.x, c.y) : CeilingY(1, c.x, c.y);
                    L.Lamps.Add(FlickerLight.Create(dyn, p, 0.05f, true, false, new Color(0.85f, 0.95f, 1f), 1.6f, 8f, "Lamp_Tube", 0.035f));
                }
                if (hall)
                {
                    // red emergency lights until the power is back
                    foreach (var e in new[] { new Vector2Int(14, 18), new Vector2Int(29, 10), new Vector2Int(21, 14) })
                    {
                        Vector3 p = P(0, e.x, e.y);
                        p.y = 4.5f;
                        L.Lamps.Add(FlickerLight.Create(dyn, p, 0.5f, e.x == 21, false, new Color(1f, 0.12f, 0.08f), 2.2f, 12f, "Lamp_Cage", 0.3f));
                    }
                }
            }
            // outdoor lamp posts
            foreach (var pos in new[] { new Vector2Int(10, 30), new Vector2Int(21, 27), new Vector2Int(34, 31), new Vector2Int(5, 5), new Vector2Int(38, 7) })
            {
                Vector3 p = P(0, pos.x, pos.y);
                AssetLib.Cyl(dyn, p + Vector3.up * 3.3f, 0.15f, 6.6f, metal);
                AssetLib.Block(dyn, p + new Vector3(0.35f, 6.55f, 0), new Vector3(0.8f, 0.08f, 0.08f), metal, false, "Arm"); // arm the lamp hangs from
                p.y = 6.6f;
                p.x += 0.7f;
                L.Lamps.Add(FlickerLight.Create(dyn, p, 0.35f, pos.x != 21, false, new Color(1f, 0.6f, 0.25f), 3f, 16f, "Lamp_Cage", 0.35f));
            }
        }

        static void ReverbZones()
        {
            foreach (var reg in L.Regions)
            {
                AudioReverbPreset preset;
                switch (reg.name)
                {
                    case "Assembly Hall": preset = AudioReverbPreset.Hangar; break;
                    case "Furnace Room": preset = AudioReverbPreset.Cave; break;
                    case "Storage": preset = AudioReverbPreset.StoneCorridor; break;
                    case "Ventilation": preset = AudioReverbPreset.SewerPipe; break;
                    case "Lobby":
                    case "Offices":
                    case "Workshop": preset = AudioReverbPreset.Room; break;
                    default: continue;
                }
                var go = new GameObject("Reverb_" + reg.name);
                go.transform.SetParent(dyn, false);
                go.transform.position = reg.center + Vector3.up * 2f;
                var z = go.AddComponent<AudioReverbZone>();
                z.reverbPreset = preset;
                float ext = Mathf.Sqrt(reg.cells.Count) * C * 0.6f;
                z.minDistance = ext * 0.6f;
                z.maxDistance = ext + 4f;
            }
        }
    }
}
