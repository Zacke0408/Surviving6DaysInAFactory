using System.Collections.Generic;
using UnityEngine;

namespace S6D
{
    /// <summary>
    /// The factory, described as two ASCII maps (ground floor + upper floor). One character = one 3x3 m cell.
    ///
    ///  STRUCTURE                 OBJECTS (generic)                 UNIQUE (per floor, see LevelBuilder)
    ///  #  wall                   b barrel (hide)    s shelf         ! $ % & * + = ? | ^ ; : " &lt; &gt; [ ] { } ~
    ///  .  floor (lit room)       l locker (hide)    c crates
    ///  _  floor (pitch black)    t dumpster (hide)  m machine       @ player start     ( loot spot
    ///  ,  outdoor ground         u bed (hide under) k conveyor      x robot  Z stalker  C chainsaw  Y crawler
    ///  /  stairs (ground floor)  r broken robot     w workbench     S save point       B boss spot
    ///  o  open void (upper)      a pistol ammo      n rifle ammo    Q floodlight       T truck
    ///  D  door   1-9 locked door (key N)   K keypad door   P power shutter
    ///  F  fence  G gate          V vent duct (closed sides)  v vent opening
    ///  e food  h healthkit  y battery  p robot part
    /// </summary>
    public class Level : MonoBehaviour
    {
        public const float C = 3f;   // cell size
        public const float FH = 5f;  // floor height
        public int W, H;
        public char[][,] Map = new char[2][,]; // [floor][x, r]
        public int[][,] Region = new int[2][,];
        public readonly List<RegionInfo> Regions = new List<RegionInfo>();
        public readonly Dictionary<string, List<Pose>> Markers = new Dictionary<string, List<Pose>>();
        public readonly List<FlickerLight> Lamps = new List<FlickerLight>();
        public readonly List<Door> Doors = new List<Door>();
        public readonly List<HidingSpot> HideSpots = new List<HidingSpot>();
        public readonly List<SavePoint> SavePoints = new List<SavePoint>();
        public readonly List<Floodlight> Floodlights = new List<Floodlight>();
        public int CrawlerAgentType = 0;

        public class RegionInfo
        {
            public int id, floor;
            public string name = "";
            public bool outdoor, dark, vent;
            public readonly List<Vector2Int> cells = new List<Vector2Int>();
            public Vector3 center;
        }

        // -------------------------------------------------------------------- maps
        static string Rep(char c, int n) => new string(c, n);

        public static string[] GroundRows()
        {
            string o42 = Rep(',', 42);
            return new[]
            {
                Rep('F', 44),                                                                  // 0  loading dock fence
                "F" + o42 + "F",                                                               // 1
                "F,,,,,,,Q,,,,,,,,,,,,,B,,,,,,,,,,,,Q,,,,,,,F",                                  // 2
                "F,,,,c,,,,,,,,,,,,T,,,,,,,,T,,,,,,,,,,,c,,,F",                                  // 3
                "F,,b" + Rep(',', 36) + "b,,F",                                                // 4
                "F" + Rep(',', 21) + "Q" + Rep(',', 20) + "F",                                 // 5
                "F" + Rep(',', 9) + "c" + Rep(',', 22) + "c" + Rep(',', 9) + "F",              // 6
                "F" + o42 + "F",                                                               // 7
                Rep('#', 38) + "3" + Rep('#', 5),                                              // 8  north wall, door to loading dock
                "#" + "s_s_s_s_l_l" + "#" + "..mm....r....mm..." + "#" + "m_m_m___m_m" + "#",  // 9
                "#" + "s_s_s_s____" + "#" + "....x............." + "#" + "____:______" + "#",  // 10
                "#" + "s_s_s_s__y_" + "#" + "kkkkkk....kkkkkk.." + "P" + "_]___{___}_" + "#",  // 11
                "#" + "___________" + "#" + "..a..............." + "#" + "___________" + "#",  // 12
                "#" + "_Y_____c___" + "D" + ".....r....b......l" + "#" + "b____m____[" + "#",  // 13
                "#" + "s_s_s__c_y_" + "#" + "..m...Z.....m....." + "#" + "____b______" + "#",  // 14
                "#" + "s_s_s__b_+_" + "#" + "kkkkkk....kkkkkk.." + "#" + "###########" + "#",  // 15
                "#" + "p_s_s__b__(" + "#" + "..p.....x.....h..." + "#" + "m.m.....~.." + "#",  // 16
                "#" + "v" + Rep('V', 10) + "v" + "...r....(.....r..." + "K" + "..........." + "#", // 17
                "#" + "........w.." + "#" + "b.....m....m.....b" + "#" + "^........m." + "#",  // 18
                "#" + "./....m...." + "D" + "...l......l...x..." + "#" + "m.........." + "#",  // 19
                "#" + "./........e" + "#" + Rep('#', 8) + "D" + Rep('#', 9) + "#" + Rep('#', 11) + "#", // 20
                "#" + "./..=....y." + "#" + "e.l" + "#" + "r........r" + "#" + "..s..m.....s..." + "#", // 21
                "#" + "....r....r." + "#" + ".a." + "#" + "%...&....." + "#" + ".S...;......./." + "#", // 22
                "#" + "?.........." + "#" + ".h." + "D" + ".........." + "1" + ".....\"......./." + "#", // 23
                "#" + "l...m..m..b" + "#" + "|.." + "#" + ".l......l." + "#" + "b...a......../." + "#", // 24
                "#" + "l...a.....t" + "#" + "t.." + "#" + ".........." + "#" + "l.............." + "#", // 25
                Rep('#', 21) + "D" + Rep('#', 22),                                             // 26 main entrance
                "F" + Rep(',', 14) + "t" + Rep(',', 12) + "t" + Rep(',', 14) + "F",            // 27 front yard
                "F,,,#####" + Rep(',', 34) + "F",                                              // 28
                "F,,,#S.!#" + Rep(',', 26) + "b" + Rep(',', 7) + "F",                          // 29
                "F,,,#$.y#" + Rep(',', 34) + "F",                                              // 30
                "F,,,#...#" + Rep(',', 21) + "(" + Rep(',', 12) + "F",                         // 31
                "F,,,##D##" + Rep(',', 34) + "F",                                              // 32
                "F" + Rep(',', 20) + "@" + Rep(',', 21) + "F",                                 // 33
                "F" + Rep(',', 9) + "b" + Rep(',', 22) + "b" + Rep(',', 9) + "F",              // 34
                Rep('F', 20) + "GGGG" + Rep('F', 20),                                          // 35 gate
            };
        }

        public static string[] UpperRows()
        {
            string o18 = Rep('o', 18), s18 = Rep(' ', 18);
            var rows = new string[36];
            for (int i = 0; i < 36; i++) rows[i] = "";
            rows[8] = Rep('#', 44);
            rows[9] = "#" + "l.l.l.l.l.l" + "#" + "p.......n........." + "D" + ".m.m...m..." + "#";
            rows[10] = "#" + "..........." + "#" + o18 + "#" + "..........." + "#";
            rows[11] = "#" + ".&...*....." + "#" + o18 + "#" + ".?.....<..." + "#";
            rows[12] = "#" + "..........." + "#" + o18 + "#" + "..........." + "#";
            rows[13] = "#" + "u.u.u......" + "#" + o18 + "#" + "l...S......" + "#";
            rows[14] = "#" + "....=......" + "#" + o18 + "#" + "b......C..." + "#";
            rows[15] = "#" + "l.......n.." + "#" + o18 + "#" + "#####D#####" + "#";
            rows[16] = "#" + "l.....e...." + "#" + o18 + "#" + "s.s.s...s.s" + "#";
            rows[17] = "######2######" + o18 + "#" + "..........." + "#";
            rows[18] = "#" + ".........S." + "#" + o18 + "#" + "..m....m..." + "#";
            rows[19] = "#" + ".o..u.u.u.." + "#" + o18 + "#" + "...!......." + "#";
            rows[20] = "#" + ".o........h" + Rep('#', 20) + "...$......." + "#";
            rows[21] = "#" + ".o..=....>." + "#" + s18 + "#" + "..........." + "#";
            rows[22] = "#" + "....u.u.+.." + "#" + s18 + "#" + "u........o." + "#";
            rows[23] = "#" + "h........e." + "#" + s18 + "#" + "l........o." + "#";
            rows[24] = "#" + "l........y." + "#" + s18 + "#" + "b..h.....o." + "#";
            rows[25] = "#" + "l....p....l" + "#" + s18 + "#" + "....x......" + "#";
            rows[26] = Rep('#', 13) + s18 + Rep('#', 13);
            return rows;
        }

        // area names: (floor, x, row) sample cell -> name
        static readonly (int f, int x, int r, string name)[] AreaSamples =
        {
            (0, 1, 1, "Loading Dock"), (0, 1, 9, "Storage"), (0, 13, 9, "Assembly Hall"), (0, 33, 9, "Furnace Room"),
            (0, 33, 16, "Power Room"), (0, 1, 18, "Workshop"), (0, 13, 21, "Guard Room"), (0, 17, 21, "Lobby"),
            (0, 28, 21, "Offices"), (0, 5, 29, "Guard Booth"), (0, 1, 27, "Front Yard"),
            (1, 1, 9, "Locker Room"), (1, 13, 9, "Catwalk"), (1, 33, 9, "Control Room"), (1, 32, 16, "Director's Office"), (1, 1, 18, "Medical Bay"),
        };

        // -------------------------------------------------------------------- parsing & regions
        public void Parse()
        {
            var g = GroundRows();
            var u = UpperRows();
            H = g.Length;
            W = 0;
            foreach (var row in g) W = Mathf.Max(W, row.Length);
            for (int f = 0; f < 2; f++)
            {
                var rows = f == 0 ? g : u;
                Map[f] = new char[W, H];
                for (int r = 0; r < H; r++)
                {
                    string row = rows[r] ?? "";
                    if (row.Length != 0 && row.Length != W) Debug.LogWarning($"[Level] floor {f} row {r} has length {row.Length}, expected {W}");
                    for (int x = 0; x < W; x++) Map[f][x, r] = x < row.Length ? row[x] : ' ';
                }
            }
            BuildRegions();
        }

        public char At(int f, int x, int r) => (f < 0 || f > 1 || x < 0 || r < 0 || x >= W || r >= H) ? ' ' : Map[f][x, r];

        public static bool IsWall(char c) => c == '#';
        public static bool IsDoor(char c) => c == 'D' || c == 'K' || c == 'P' || (c >= '1' && c <= '9');
        public static bool IsVent(char c) => c == 'V' || c == 'v';
        public static bool IsFence(char c) => c == 'F' || c == 'G';
        public static bool IsVoid(char c) => c == ' ' || c == 'o' || c == '\0';
        public static bool IsFloorish(char c) => !IsWall(c) && !IsDoor(c) && !IsVent(c) && !IsFence(c) && !IsVoid(c);
        public static bool IsWallish(char c) => IsWall(c) || IsFence(c) || IsVent(c);

        void BuildRegions()
        {
            Regions.Clear();
            for (int f = 0; f < 2; f++)
            {
                Region[f] = new int[W, H];
                for (int x = 0; x < W; x++) for (int r = 0; r < H; r++) Region[f][x, r] = -1;
            }
            var dirs = new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };
            for (int f = 0; f < 2; f++)
            {
                for (int x = 0; x < W; x++)
                {
                    for (int r = 0; r < H; r++)
                    {
                        char c = Map[f][x, r];
                        bool vent = IsVent(c);
                        if (Region[f][x, r] >= 0 || !(IsFloorish(c) || vent)) continue;
                        var info = new RegionInfo { id = Regions.Count, floor = f, vent = vent };
                        Regions.Add(info);
                        var stack = new Stack<Vector2Int>();
                        stack.Push(new Vector2Int(x, r));
                        Region[f][x, r] = info.id;
                        int dark = 0, lit = 0;
                        while (stack.Count > 0)
                        {
                            var p = stack.Pop();
                            info.cells.Add(p);
                            char pc = Map[f][p.x, p.y];
                            if (pc == ',') info.outdoor = true;
                            if (pc == '_') dark++;
                            if (pc == '.') lit++;
                            foreach (var d in dirs)
                            {
                                int nx = p.x + d.x, nr = p.y + d.y;
                                if (nx < 0 || nr < 0 || nx >= W || nr >= H || Region[f][nx, nr] >= 0) continue;
                                char nc = Map[f][nx, nr];
                                bool ok = vent ? IsVent(nc) : IsFloorish(nc);
                                if (!ok) continue;
                                Region[f][nx, nr] = info.id;
                                stack.Push(new Vector2Int(nx, nr));
                            }
                        }
                        info.dark = vent || dark > lit;
                        Vector3 sum = Vector3.zero;
                        foreach (var cc in info.cells) sum += CellPos(f, cc.x, cc.y);
                        info.center = sum / info.cells.Count;
                        if (vent) info.name = "Ventilation";
                    }
                }
            }
            foreach (var s in AreaSamples)
            {
                int id = Region[s.f][s.x, s.r];
                if (id >= 0) Regions[id].name = s.name;
            }
            foreach (var reg in Regions) if (reg.name == "") reg.name = reg.outdoor ? "Outside" : "Room";
        }

        // -------------------------------------------------------------------- queries
        public Vector3 CellPos(int f, int x, int r) => new Vector3(x * C, f * FH, (H - 1 - r) * C);

        public bool ToCell(Vector3 p, out int f, out int x, out int r)
        {
            x = Mathf.RoundToInt(p.x / C);
            r = H - 1 - Mathf.RoundToInt(p.z / C);
            f = p.y > FH - 0.8f ? 1 : 0;
            if (f == 1 && x >= 0 && r >= 0 && x < W && r < H && Region[1][x, r] < 0 && !IsDoor(Map[1][x, r])) f = 0;
            return x >= 0 && r >= 0 && x < W && r < H;
        }

        public RegionInfo RegionAt(Vector3 p)
        {
            if (!ToCell(p, out int f, out int x, out int r)) return null;
            int id = Region[f][x, r];
            return id >= 0 ? Regions[id] : null;
        }

        public bool IsOutdoor(Vector3 p)
        {
            if (!ToCell(p, out int f, out int x, out int r)) return true;
            int id = Region[f][x, r];
            if (id >= 0) return Regions[id].outdoor;
            char c = Map[f][x, r];
            return c == 'G' || c == 'F';
        }

        public bool IsDark(Vector3 p)
        {
            var reg = RegionAt(p);
            return reg != null && reg.dark && !(reg.name == "Furnace Room" && Game.I != null && Game.I.HasFlag("valves_done"));
        }

        public string AreaName(Vector3 p)
        {
            var reg = RegionAt(p);
            return reg != null ? reg.name : "";
        }

        public RegionInfo FindRegion(string name)
        {
            foreach (var r in Regions) if (r.name == name) return r;
            return null;
        }

        public Vector3 RandomPointIn(string regionName)
        {
            var reg = FindRegion(regionName);
            if (reg == null || reg.cells.Count == 0) return Vector3.zero;
            var c = reg.cells[Random.Range(0, reg.cells.Count)];
            return CellPos(reg.floor, c.x, c.y);
        }

        public void AddMarker(string key, Vector3 pos, Quaternion rot)
        {
            if (!Markers.TryGetValue(key, out var list)) Markers[key] = list = new List<Pose>();
            list.Add(new Pose(pos, rot));
        }

        public Pose Marker(string key, int index = 0)
        {
            if (Markers.TryGetValue(key, out var list) && list.Count > index) return list[index];
            return new Pose(Vector3.zero, Quaternion.identity);
        }

        public List<Pose> MarkerList(string key) => Markers.TryGetValue(key, out var list) ? list : new List<Pose>();

        public SavePoint FindSave(string id)
        {
            foreach (var s in SavePoints) if (s.Id == id) return s;
            return null;
        }
    }
}
