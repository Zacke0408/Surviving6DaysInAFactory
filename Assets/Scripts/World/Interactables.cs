using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace S6D
{
    public abstract class Interactable : MonoBehaviour
    {
        public abstract string Prompt { get; }
        public virtual bool CanInteract => true;
        public abstract void Interact();
    }

    // ======================================================================= DOOR
    public enum DoorKind { Normal, Locked, Keypad, Power }

    public class Door : Interactable
    {
        public string Id;
        public DoorKind kind;
        public int keyId;
        Transform frame, leaf;
        NavMeshObstacle obstacle;
        bool open;
        float angle, target, scanT, bangT;
        Renderer keypadLight;

        public bool Locked => kind != DoorKind.Normal && !(Game.I != null && Game.I.HasFlag("unlocked:" + Id));
        public bool IsOpen => open;

        public static Door Create(Transform parent, Vector3 basePos, bool alongX, DoorKind kind, int keyId, string id)
        {
            var go = new GameObject("Door_" + id);
            go.transform.SetParent(parent, false);
            go.transform.position = basePos;
            go.transform.rotation = Quaternion.Euler(0, alongX ? 0 : 90, 0);
            var d = go.AddComponent<Door>();
            d.Id = id; d.kind = kind; d.keyId = keyId; d.frame = go.transform;
            if (kind == DoorKind.Power)
            {
                d.leaf = new GameObject("Shutter").transform;
                d.leaf.SetParent(go.transform, false);
                var sh = AssetLib.Block(d.leaf, new Vector3(0, 1.25f, 0), new Vector3(1.7f, 2.55f, 0.12f), AssetLib.Surface("Metal", new Color(0.55f, 0.5f, 0.35f), 0.3f, 0.6f), true, "ShutterPlate");
                for (int i = 0; i < 8; i++) AssetLib.Block(sh.transform, new Vector3(0, -1.1f + i * 0.3f, 0.07f), new Vector3(1.7f, 0.04f, 0.02f), AssetLib.Solid(new Color(0.2f, 0.2f, 0.18f)), false, "Rib");
                AssetLib.Block(d.leaf, new Vector3(0, 1.25f, 0.08f), new Vector3(0.8f, 0.2f, 0.01f), AssetLib.Solid(new Color(0.8f, 0.7f, 0.1f)), false, "Stripe");
            }
            else
            {
                d.leaf = new GameObject("Hinge").transform;
                d.leaf.SetParent(go.transform, false);
                d.leaf.localPosition = new Vector3(-0.78f, 0, 0);
                var mat = kind == DoorKind.Normal ? AssetLib.Surface("Wood", new Color(0.55f, 0.5f, 0.45f), 0.15f) : AssetLib.Surface("Rust", new Color(0.8f, 0.75f, 0.7f), 0.25f, 0.5f);
                var plate = AssetLib.Block(d.leaf, new Vector3(0.78f, 1.24f, 0), new Vector3(1.54f, 2.46f, 0.09f), mat, true, "Leaf");
                AssetLib.Block(plate.transform, new Vector3(0.6f, -0.15f, 0.08f), new Vector3(0.14f, 0.04f, 0.06f), AssetLib.Solid(new Color(0.6f, 0.6f, 0.6f), 0.7f, 1f), false, "Handle");
                AssetLib.Block(plate.transform, new Vector3(0.6f, -0.15f, -0.08f), new Vector3(0.14f, 0.04f, 0.06f), AssetLib.Solid(new Color(0.6f, 0.6f, 0.6f), 0.7f, 1f), false, "Handle2");
                if (kind == DoorKind.Locked)
                {
                    var tagCol = keyId == 1 ? new Color(0.9f, 0.7f, 0.2f) : keyId == 2 ? new Color(0.3f, 0.6f, 0.9f) : new Color(0.9f, 0.3f, 0.2f);
                    AssetLib.Block(plate.transform, new Vector3(0, 0.6f, 0.06f), new Vector3(0.3f, 0.2f, 0.02f), AssetLib.Solid(tagCol, 0.4f), false, "KeyTag");
                    AssetLib.Block(plate.transform, new Vector3(0, 0.6f, -0.06f), new Vector3(0.3f, 0.2f, 0.02f), AssetLib.Solid(tagCol, 0.4f), false, "KeyTag2");
                }
            }
            if (kind == DoorKind.Keypad)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    var pad = AssetLib.Block(go.transform, new Vector3(1.05f, 1.3f, s * 1.52f), new Vector3(0.25f, 0.35f, 0.05f), AssetLib.Solid(new Color(0.15f, 0.15f, 0.15f), 0.5f, 0.5f), false, "Keypad");
                    var led = AssetLib.Block(pad.transform, new Vector3(0, 0.12f, s * 0.03f), new Vector3(0.06f, 0.04f, 0.01f), AssetLib.EmissiveInstance(Color.red, 4f), false, "Led");
                    d.keypadLight = led.GetComponent<Renderer>();
                }
            }
            if (kind != DoorKind.Normal)
            {
                var obGo = new GameObject("NavBlock");
                obGo.transform.SetParent(go.transform, false);
                obGo.transform.localPosition = new Vector3(0, 1.2f, 0);
                d.obstacle = obGo.AddComponent<NavMeshObstacle>();
                d.obstacle.shape = NavMeshObstacleShape.Box;
                d.obstacle.size = new Vector3(1.8f, 2.4f, 0.6f);
                d.obstacle.carving = true;
            }
            return d;
        }

        void Start()
        {
            if (kind != DoorKind.Normal && !Locked) SetUnlockedVisuals();
            if (Game.I != null && Game.I.HasFlag("open:" + Id)) { open = true; target = angle = 100f; }
            if (kind == DoorKind.Power && !Locked) { open = true; target = angle = 1f; }
        }

        void SetUnlockedVisuals()
        {
            if (obstacle != null) obstacle.enabled = false;
            if (keypadLight != null) keypadLight.material.SetColor("_EmissionColor", Color.green * 4f);
        }

        public override string Prompt
        {
            get
            {
                if (Locked)
                {
                    switch (kind)
                    {
                        case DoorKind.Keypad: return "Enter door code";
                        case DoorKind.Power: return "Shutter - no power";
                        default:
                            return Game.I.Player.Inv.HasKey(keyId) ? "Unlock (" + Items.KeyName(keyId) + ")" : "Locked - needs " + Items.KeyName(keyId);
                    }
                }
                if (kind == DoorKind.Power) return "";
                return open ? "Close door" : "Open door";
            }
        }

        public override bool CanInteract => !(kind == DoorKind.Power && !Locked);

        public override void Interact()
        {
            var g = Game.I;
            if (Locked)
            {
                if (kind == DoorKind.Keypad) { g.Hud.OpenKeypad(this); return; }
                if (kind == DoorKind.Power) { g.Hud.Notify("The shutter needs power. Find the power room."); AudioManager.I.PlayAt("keypad_wrong", transform.position + Vector3.up, 0.5f); return; }
                if (g.Player.Inv.HasKey(keyId))
                {
                    g.Player.Inv.RemoveKey(keyId);
                    g.Hud.Notify("Used the " + Items.KeyName(keyId) + ".");
                    Unlock();
                    OpenFrom(g.Player.transform.position, false);
                }
                else
                {
                    AudioManager.I.PlayAt("door_open", transform.position + Vector3.up, 0.3f, 10f, 2f);
                    g.Hud.Notify("It's locked. You need the " + Items.KeyName(keyId) + ".");
                }
                return;
            }
            if (open) Close(); else OpenFrom(g.Player.transform.position, false);
        }

        public void Unlock()
        {
            Game.I.SetFlag("unlocked:" + Id);
            SetUnlockedVisuals();
            if (kind == DoorKind.Power)
            {
                open = true;
                AudioManager.I.PlayAt("power_on", transform.position + Vector3.up * 2f, 1f, 40f);
            }
            else AudioManager.I.PlayAt("keypad_ok", transform.position + Vector3.up, 0.8f);
        }

        public void OpenFrom(Vector3 opener, bool slam)
        {
            if (open || Locked) return;
            open = true;
            var local = frame.InverseTransformPoint(opener);
            target = local.z > 0 ? 100f : -100f;
            Game.I.SetFlag("open:" + Id);
            AudioManager.I.PlayAt(slam ? "door_slam" : "door_open", transform.position + Vector3.up * 1.2f, slam ? 1f : 0.7f, slam ? 45f : 18f);
            if (!slam) NoiseSystem.Emit(transform.position, 6f, 0.2f, false);
        }

        public void Close()
        {
            if (!open) return;
            open = false;
            target = 0f;
            Game.I.ClearFlag("open:" + Id);
            AudioManager.I.PlayAt("door_open", transform.position + Vector3.up * 1.2f, 0.6f, 18f, 0.8f);
            NoiseSystem.Emit(transform.position, 6f, 0.2f, true);
        }

        void Update()
        {
            if (kind == DoorKind.Power)
            {
                float y = open ? 2.45f : 0f;
                leaf.localPosition = Vector3.MoveTowards(leaf.localPosition, new Vector3(0, y, 0), Time.deltaTime * 0.8f);
                return;
            }
            angle = Mathf.MoveTowards(angle, target, Time.deltaTime * (Mathf.Abs(target) > 0 ? 260f : 200f));
            leaf.localRotation = Quaternion.Euler(0, angle, 0);
            if (Game.I == null || open || Locked) return;

            if (bangT > 0)
            {
                bangT -= Time.deltaTime;
                if (bangT <= 0) OpenFrom(bangerPos, true);
                return;
            }
            scanT -= Time.deltaTime;
            if (scanT > 0) return;
            scanT = 0.25f;
            Vector3 p = transform.position;
            foreach (var m in Game.I.Monsters)
            {
                if (m == null || !m.Active) continue;
                if ((m.transform.position - p).sqrMagnitude < 6.5f && m.WantsToMove)
                {
                    bangerPos = m.transform.position;
                    bangT = m.kind == MonsterKind.Robot ? 0.6f : 1.3f;
                    m.HoldFor(bangT + 0.2f);
                    m.rig.Attack();
                    AudioManager.I.PlayAt("bang", p + Vector3.up * 1.2f, 1f, 45f);
                    Game.I.Hud.ShakeCamera(0.15f, (Game.I.Player.transform.position - p).magnitude < 10f ? 0.3f : 0.1f);
                    return;
                }
            }
            foreach (var c in Game.I.Companions)
            {
                if (c == null || !c.Alive || !c.WantsToMove) continue;
                if ((c.transform.position - p).sqrMagnitude < 4f) { OpenFrom(c.transform.position, false); return; }
            }
        }

        Vector3 bangerPos;
    }

    // ======================================================================= PICKUP
    public class Pickup : Interactable
    {
        public ItemType type;
        public int count = 1, keyId;
        public string Id;
        public bool dynamicDrop;
        Transform glint;

        public static Pickup Spawn(ItemType t, int count, int keyId, Vector3 pos, string id, bool dynamicDrop = false)
        {
            var go = new GameObject("Pickup_" + t + (id != null ? "_" + id : ""));
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, Random.Range(0, 360f), 0);
            var p = go.AddComponent<Pickup>();
            p.type = t; p.count = count; p.keyId = keyId; p.Id = id; p.dynamicDrop = dynamicDrop;
            p.BuildVisual();
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.15f, 0);
            col.size = new Vector3(0.5f, 0.35f, 0.5f);
            col.isTrigger = false;
            go.layer = 2; // ignore raycast for bullets; interaction ray includes it explicitly
            return p;
        }

        void BuildVisual()
        {
            var t = transform;
            Material Dark(float r, float g, float b) => AssetLib.Solid(new Color(r, g, b), 0.4f, 0.4f);
            switch (type)
            {
                case ItemType.Flashlight:
                    AssetLib.Cyl(t, new Vector3(0, 0.05f, 0), 0.06f, 0.25f, Dark(0.15f, 0.15f, 0.15f)).transform.localRotation = Quaternion.Euler(90, 0, 0);
                    break;
                case ItemType.Battery:
                    AssetLib.Cyl(t, new Vector3(0, 0.06f, 0), 0.05f, 0.12f, AssetLib.Solid(new Color(0.2f, 0.6f, 0.25f), 0.5f));
                    AssetLib.Cyl(t, new Vector3(0.07f, 0.06f, 0), 0.05f, 0.12f, AssetLib.Solid(new Color(0.2f, 0.6f, 0.25f), 0.5f));
                    break;
                case ItemType.Food:
                    AssetLib.Cyl(t, new Vector3(0, 0.07f, 0), 0.12f, 0.14f, AssetLib.Solid(new Color(0.7f, 0.55f, 0.25f), 0.6f, 0.7f));
                    break;
                case ItemType.Healthkit:
                    AssetLib.Block(t, new Vector3(0, 0.08f, 0), new Vector3(0.35f, 0.16f, 0.25f), AssetLib.Solid(new Color(0.85f, 0.85f, 0.82f), 0.4f), false);
                    AssetLib.Block(t, new Vector3(0, 0.165f, 0), new Vector3(0.18f, 0.01f, 0.05f), AssetLib.Solid(new Color(0.8f, 0.1f, 0.1f)), false);
                    AssetLib.Block(t, new Vector3(0, 0.165f, 0), new Vector3(0.05f, 0.01f, 0.18f), AssetLib.Solid(new Color(0.8f, 0.1f, 0.1f)), false);
                    break;
                case ItemType.PistolAmmo:
                case ItemType.RifleAmmo:
                    AssetLib.Block(t, new Vector3(0, 0.05f, 0), new Vector3(0.2f, 0.1f, 0.12f), AssetLib.Solid(type == ItemType.PistolAmmo ? new Color(0.5f, 0.4f, 0.2f) : new Color(0.3f, 0.35f, 0.2f), 0.3f), false);
                    break;
                case ItemType.Knife:
                    AssetLib.Block(t, new Vector3(0, 0.02f, 0), new Vector3(0.03f, 0.02f, 0.3f), AssetLib.Solid(new Color(0.75f, 0.75f, 0.78f), 0.8f, 1f), false);
                    break;
                case ItemType.Pistol:
                    AssetLib.Block(t, new Vector3(0, 0.04f, 0), new Vector3(0.05f, 0.06f, 0.22f), Dark(0.1f, 0.1f, 0.1f), false);
                    AssetLib.Block(t, new Vector3(0, 0.0f, -0.07f), new Vector3(0.045f, 0.1f, 0.05f), Dark(0.1f, 0.1f, 0.1f), false);
                    break;
                case ItemType.Rifle:
                case ItemType.AK47:
                    AssetLib.Block(t, new Vector3(0, 0.05f, 0), new Vector3(0.06f, 0.08f, 1.0f), type == ItemType.Rifle ? AssetLib.Surface("Wood", Color.white) : Dark(0.12f, 0.1f, 0.08f), false);
                    if (type == ItemType.AK47) AssetLib.Block(t, new Vector3(0, -0.02f, 0.1f), new Vector3(0.05f, 0.18f, 0.08f), Dark(0.1f, 0.1f, 0.1f), false);
                    break;
                case ItemType.Key:
                    AssetLib.Block(t, new Vector3(0, 0.02f, 0), new Vector3(0.03f, 0.01f, 0.12f), AssetLib.Solid(new Color(0.85f, 0.7f, 0.3f), 0.7f, 1f), false);
                    AssetLib.Block(t, new Vector3(0, 0.02f, -0.07f), new Vector3(0.06f, 0.012f, 0.05f), AssetLib.Solid(new Color(0.85f, 0.7f, 0.3f), 0.7f, 1f), false);
                    break;
                case ItemType.Fuse:
                    AssetLib.Cyl(t, new Vector3(0, 0.04f, 0), 0.06f, 0.16f, AssetLib.Solid(new Color(0.85f, 0.85f, 0.8f), 0.6f)).transform.localRotation = Quaternion.Euler(90, 0, 0);
                    break;
                case ItemType.RobotPart:
                    AssetLib.Block(t, new Vector3(0, 0.08f, 0), new Vector3(0.22f, 0.16f, 0.18f), AssetLib.Surface("Rust", Color.white, 0.3f, 0.5f), false);
                    AssetLib.Cyl(t, new Vector3(0.13f, 0.08f, 0), 0.1f, 0.08f, AssetLib.Solid(new Color(0.4f, 0.4f, 0.42f), 0.6f, 0.9f)).transform.localRotation = Quaternion.Euler(0, 0, 90);
                    break;
                case ItemType.Backpack:
                    AssetLib.Block(t, new Vector3(0, 0.2f, 0), new Vector3(0.4f, 0.4f, 0.25f), AssetLib.Surface("Cloth", new Color(0.3f, 0.35f, 0.25f)), false);
                    break;
                default:
                    AssetLib.Block(t, new Vector3(0, 0.1f, 0), Vector3.one * 0.2f, AssetLib.Solid(Color.gray), false);
                    break;
            }
            AssetLib.ReplaceVisual(gameObject, "Item_" + type, type == ItemType.Rifle || type == ItemType.AK47 ? 0.25f : 0.2f);
            glint = AssetLib.Ball(t, new Vector3(0, 0.3f, 0), 0.03f, AssetLib.Emissive(new Color(1f, 0.95f, 0.8f), 3f), "Glint").transform;
        }

        void Start()
        {
            if (!dynamicDrop && Id != null && Game.I != null && Game.I.HasFlag("picked:" + Id)) Destroy(gameObject);
            if (dynamicDrop && Game.I != null) Game.I.Dropped.Add(this);
        }

        void OnDestroy() { if (Game.I != null) Game.I.Dropped.Remove(this); }

        void Update()
        {
            if (glint != null)
            {
                float k = Mathf.Max(0, Mathf.Sin(Time.time * 2.2f + transform.position.x));
                glint.localScale = Vector3.one * (0.01f + k * k * 0.05f);
            }
        }

        public override string Prompt => "Pick up " + Items.Name(type, keyId) + (count > 1 ? " (" + count + ")" : "");

        public override void Interact()
        {
            var g = Game.I;
            if (type == ItemType.Backpack)
            {
                g.Player.Inv.Capacity = 20;
                g.Hud.Notify("Backpack! You can now carry 20 items.");
                Picked();
                return;
            }
            if (type == ItemType.Key && g.Player.Inv.KeyCount >= 3)
            {
                g.Hud.Notify("You can only carry 3 keys at a time.");
                return;
            }
            int left = g.Player.Inv.Add(new ItemStack(type, count, keyId));
            if (left == count)
            {
                g.Hud.Notify("Your inventory is full. Drop something first [Tab].");
                return;
            }
            g.Hud.Notify("Picked up " + Items.Name(type, keyId) + (count - left > 1 ? " x" + (count - left) : ""));
            if (Items.IsWeapon(type)) g.Player.Weapons.OnPickedUpWeapon(type);
            if (type == ItemType.Flashlight) g.Hud.Notify("[F] turns the flashlight on and off. Watch the battery!");
            if (left > 0) { count = left; AudioManager.I.Play2D("pickup", 0.6f); return; }
            Picked();
        }

        void Picked()
        {
            AudioManager.I.Play2D("pickup", 0.6f);
            if (!dynamicDrop && Id != null) Game.I.SetFlag("picked:" + Id);
            Destroy(gameObject);
        }
    }

    // ======================================================================= NOTE
    public class NoteObject : Interactable
    {
        public string noteId;

        public static NoteObject Spawn(Transform parent, string noteId, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("Note_" + noteId);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var n = go.AddComponent<NoteObject>();
            n.noteId = noteId;
            AssetLib.Block(go.transform, new Vector3(0, 0.45f, 0), new Vector3(0.7f, 0.9f, 0.5f), AssetLib.Surface("Wood", new Color(0.6f, 0.55f, 0.5f)), true, "Stand");
            var paper = AssetLib.Block(go.transform, new Vector3(0, 0.905f, 0), new Vector3(0.21f, 0.005f, 0.29f), AssetLib.Emissive(new Color(0.95f, 0.92f, 0.8f), 0.15f), false, "Paper");
            paper.transform.localRotation = Quaternion.Euler(0, 15f, 0);
            return n;
        }

        public override string Prompt => "Read: " + NoteDB.Get(noteId).title;
        public override void Interact() { Game.I.ReadNote(noteId); }
    }

    // ======================================================================= HIDING SPOT
    public enum HideKind { Locker, Barrel, Dumpster, Bed }

    public class HidingSpot : Interactable
    {
        public HideKind kind;
        public string Id;
        public Transform view, exit;

        public static HidingSpot Create(HideKind kind, Transform parent, Vector3 pos, Quaternion rot, string id)
        {
            var go = new GameObject("Hide_" + kind + "_" + id);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var h = go.AddComponent<HidingSpot>();
            h.kind = kind; h.Id = id;
            var t = go.transform;
            float viewY = 1.55f, exitZ = 1.1f, viewZ = 0f;
            switch (kind)
            {
                case HideKind.Locker:
                {
                    var m = AssetLib.Surface("Rust", new Color(0.55f, 0.62f, 0.6f), 0.3f, 0.5f);
                    AssetLib.Block(t, new Vector3(0, 1.05f, -0.4f), new Vector3(0.9f, 2.1f, 0.65f), m, true, "Locker");
                    for (int i = 0; i < 5; i++) AssetLib.Block(t, new Vector3(0, 1.55f + i * 0.06f, -0.07f), new Vector3(0.5f, 0.02f, 0.01f), AssetLib.Solid(Color.black), false, "Slit");
                    viewZ = -0.3f;
                    break;
                }
                case HideKind.Barrel:
                {
                    var m = AssetLib.Surface("Rust", new Color(0.7f, 0.45f, 0.3f), 0.3f, 0.4f);
                    AssetLib.Cyl(t, new Vector3(0, 0.65f, 0), 0.95f, 1.3f, m, true, "Barrel");
                    AssetLib.Cyl(t, new Vector3(0.05f, 1.33f, -0.08f), 0.97f, 0.05f, m, false, "Lid").transform.localRotation = Quaternion.Euler(-12f, 0, 0);
                    viewY = 1.1f; exitZ = 1.0f; viewZ = 0.1f;
                    break;
                }
                case HideKind.Dumpster:
                {
                    var m = AssetLib.Surface("Metal", new Color(0.25f, 0.38f, 0.28f), 0.3f, 0.5f);
                    AssetLib.Block(t, new Vector3(0, 0.7f, -0.2f), new Vector3(1.9f, 1.4f, 1.2f), m, true, "Dumpster");
                    AssetLib.Block(t, new Vector3(0, 1.45f, -0.2f), new Vector3(1.95f, 0.06f, 1.25f), m, false, "Lid").transform.localRotation = Quaternion.Euler(-8f, 0, 0);
                    viewY = 1.15f; exitZ = 1.3f; viewZ = 0.2f;
                    break;
                }
                case HideKind.Bed:
                {
                    var m = AssetLib.Solid(new Color(0.6f, 0.62f, 0.6f), 0.5f, 0.7f);
                    AssetLib.Block(t, new Vector3(0, 0.55f, 0), new Vector3(1.0f, 0.12f, 2.0f), m, false, "Frame");
                    AssetLib.Block(t, new Vector3(0, 0.68f, 0), new Vector3(0.95f, 0.15f, 1.9f), AssetLib.Surface("Cloth", new Color(0.7f, 0.72f, 0.75f)), false, "Mattress");
                    foreach (var lx in new[] { -0.45f, 0.45f }) foreach (var lz in new[] { -0.9f, 0.9f })
                        AssetLib.Block(t, new Vector3(lx, 0.25f, lz), new Vector3(0.05f, 0.5f, 0.05f), m, false, "Leg");
                    var c = go.AddComponent<BoxCollider>();
                    c.center = new Vector3(0, 0.6f, 0); c.size = new Vector3(1.0f, 0.3f, 2.0f);
                    viewY = 0.22f; exitZ = 1.0f; viewZ = 0.2f;
                    break;
                }
            }
            AssetLib.ReplaceVisual(go, kind.ToString(), kind == HideKind.Locker ? 2.1f : kind == HideKind.Barrel ? 1.3f : kind == HideKind.Dumpster ? 1.45f : 0.8f);
            h.view = new GameObject("View").transform;
            h.view.SetParent(t, false);
            h.view.localPosition = new Vector3(0, viewY, viewZ);
            h.exit = new GameObject("Exit").transform;
            h.exit.SetParent(t, false);
            h.exit.localPosition = new Vector3(0, 0.1f, exitZ);
            return h;
        }

        public override string Prompt
        {
            get
            {
                switch (kind)
                {
                    case HideKind.Locker: return "Hide in locker";
                    case HideKind.Barrel: return "Hide in barrel";
                    case HideKind.Dumpster: return "Hide in dumpster";
                    default: return "Hide under bed";
                }
            }
        }

        public override bool CanInteract => !Game.I.Player.IsHidden;
        public override void Interact() { Game.I.Player.EnterHide(this); }
    }

    // ======================================================================= SAVE POINT
    public class SavePoint : Interactable
    {
        public string Id;
        public string AreaName;

        public static SavePoint Create(Transform parent, Vector3 pos, Quaternion rot, string id, string area)
        {
            var go = new GameObject("SavePoint_" + id);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var s = go.AddComponent<SavePoint>();
            s.Id = id; s.AreaName = area;
            var t = go.transform;
            AssetLib.Block(t, new Vector3(0, 0.45f, 0), new Vector3(1.2f, 0.9f, 0.7f), AssetLib.Surface("Wood", new Color(0.5f, 0.45f, 0.4f)), true, "Desk");
            AssetLib.Block(t, new Vector3(0, 1.1f, -0.05f), new Vector3(0.45f, 0.4f, 0.35f), AssetLib.Solid(new Color(0.2f, 0.2f, 0.18f), 0.5f), false, "Radio");
            AssetLib.Block(t, new Vector3(0, 1.12f, 0.13f), new Vector3(0.3f, 0.2f, 0.01f), AssetLib.Emissive(new Color(0.2f, 1f, 0.35f), 2f), false, "Screen");
            AssetLib.ReplaceVisual(go, "SaveDesk", 1.35f);
            var lg = new GameObject("SaveLight");
            lg.transform.SetParent(t, false);
            lg.transform.localPosition = new Vector3(0, 1.6f, 0.4f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(0.5f, 1f, 0.6f); l.range = 6f; l.intensity = 1.6f; l.shadows = LightShadows.None;
            return s;
        }

        public override string Prompt => "Save game (safe room)";
        public override void Interact()
        {
            Game.I.Hud.Confirm("Save your progress here?", () => Game.I.SaveAt(this));
        }

        public Vector3 SpawnPos => transform.position + transform.forward * 1.4f + Vector3.up * 0.1f;
    }

    // ======================================================================= FUSE BOX
    public class FuseBox : Interactable
    {
        Renderer[] slots = new Renderer[2];
        Transform lever;
        Renderer lamp;

        public static FuseBox Create(Transform parent, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject("FuseBox");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var f = go.AddComponent<FuseBox>();
            var t = go.transform;
            AssetLib.Block(t, new Vector3(0, 1.4f, -1.2f), new Vector3(1.4f, 1.6f, 0.5f), AssetLib.Surface("Metal", new Color(0.4f, 0.45f, 0.42f), 0.4f, 0.6f), true, "Cabinet");
            for (int i = 0; i < 2; i++)
            {
                var s = AssetLib.Block(t, new Vector3(-0.3f + i * 0.3f, 1.5f, -0.93f), new Vector3(0.12f, 0.3f, 0.05f), AssetLib.Solid(new Color(0.1f, 0.1f, 0.1f)), false, "Slot");
                f.slots[i] = s.GetComponent<Renderer>();
            }
            f.lever = new GameObject("Lever").transform;
            f.lever.SetParent(t, false);
            f.lever.localPosition = new Vector3(0.45f, 1.4f, -0.9f);
            AssetLib.Block(f.lever, new Vector3(0, 0.2f, 0), new Vector3(0.06f, 0.4f, 0.06f), AssetLib.Solid(new Color(0.7f, 0.1f, 0.1f), 0.5f), false, "Handle");
            f.lever.localRotation = Quaternion.Euler(160f, 0, 0);
            f.lamp = AssetLib.Block(t, new Vector3(0, 2.05f, -0.93f), new Vector3(0.15f, 0.15f, 0.05f), AssetLib.EmissiveInstance(Color.red, 3f), false, "Lamp").GetComponent<Renderer>();
            return f;
        }

        int Inserted => (Game.I.HasFlag("fuse_1") ? 1 : 0) + (Game.I.HasFlag("fuse_2") ? 1 : 0);

        void Update()
        {
            if (Game.I == null) return;
            int n = Inserted;
            for (int i = 0; i < 2; i++) slots[i].sharedMaterial = i < n ? AssetLib.Solid(new Color(0.85f, 0.85f, 0.8f), 0.6f) : AssetLib.Solid(new Color(0.1f, 0.1f, 0.1f));
            bool on = Game.I.HasFlag("power");
            lever.localRotation = Quaternion.Slerp(lever.localRotation, Quaternion.Euler(on ? 20f : 160f, 0, 0), Time.deltaTime * 6f);
            lamp.material.SetColor("_EmissionColor", (on ? Color.green : Color.red) * 3f);
        }

        public override string Prompt
        {
            get
            {
                if (Game.I.HasFlag("power")) return "Power is on";
                int n = Inserted;
                if (n < 2) return Game.I.Player.Inv.Count(ItemType.Fuse) > 0 ? "Insert fuse (" + n + "/2)" : "Fuse box - missing fuses (" + n + "/2)";
                return "Pull the power lever";
            }
        }

        public override void Interact()
        {
            var g = Game.I;
            if (g.HasFlag("power")) return;
            int n = Inserted;
            if (n < 2)
            {
                if (g.Player.Inv.Remove(ItemType.Fuse, 1))
                {
                    g.SetFlag(n == 0 ? "fuse_1" : "fuse_2");
                    AudioManager.I.PlayAt("reload", transform.position + Vector3.up * 1.5f, 1f);
                    g.Hud.Notify("Fuse inserted (" + (n + 1) + "/2)");
                }
                else g.Hud.Notify("Two fuses are missing. Check the Medical Bay and the Locker Room.");
                return;
            }
            g.PowerOn();
        }
    }

    // ======================================================================= VALVES (furnace puzzle)
    public class Valve : Interactable
    {
        public int colorIndex; // 0 red, 1 blue, 2 green
        Transform wheel;
        float spin;
        static readonly string[] names = { "RED", "BLUE", "GREEN" };
        static readonly Color[] cols = { new Color(0.8f, 0.1f, 0.1f), new Color(0.15f, 0.3f, 0.9f), new Color(0.1f, 0.75f, 0.2f) };
        public static readonly List<int> Sequence = new List<int>();

        public static Valve Create(Transform parent, Vector3 pos, Quaternion rot, int color)
        {
            var go = new GameObject("Valve_" + names[color]);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            var v = go.AddComponent<Valve>();
            v.colorIndex = color;
            var t = go.transform;
            AssetLib.Cyl(t, new Vector3(0, 2.5f, -0.6f), 0.35f, 5f, AssetLib.Surface("Rust", Color.white, 0.3f, 0.5f), true, "Pipe");
            AssetLib.Cyl(t, new Vector3(0, 1.3f, -0.6f), 0.5f, 0.4f, AssetLib.Surface("Rust", new Color(0.8f, 0.8f, 0.8f), 0.3f, 0.5f), false, "Housing");
            v.wheel = new GameObject("Wheel").transform;
            v.wheel.SetParent(t, false);
            v.wheel.localPosition = new Vector3(0, 1.3f, -0.25f);
            var mat = AssetLib.Solid(cols[color], 0.4f, 0.5f);
            for (int i = 0; i < 4; i++)
            {
                var spoke = AssetLib.Block(v.wheel, Vector3.zero, new Vector3(0.6f, 0.05f, 0.05f), mat, false, "Spoke");
                spoke.transform.localRotation = Quaternion.Euler(0, 0, i * 45f);
            }
            AssetLib.Cyl(v.wheel, Vector3.zero, 0.12f, 0.08f, mat).transform.localRotation = Quaternion.Euler(90, 0, 0);
            return v;
        }

        void Update()
        {
            if (spin > 0)
            {
                spin -= Time.deltaTime;
                wheel.Rotate(0, 0, 360f * Time.deltaTime, Space.Self);
            }
        }

        public override string Prompt => Game.I.HasFlag("valves_done") ? "" : "Turn the " + names[colorIndex] + " valve";
        public override bool CanInteract => !Game.I.HasFlag("valves_done");

        public override void Interact()
        {
            var g = Game.I;
            spin = 1f;
            AudioManager.I.PlayAt("valve", transform.position + Vector3.up * 1.3f, 1f, 25f);
            int expected = Sequence.Count;
            if (colorIndex != expected)
            {
                Sequence.Clear();
                AudioManager.I.PlayAt("steam", transform.position + Vector3.up * 2f, 1f, 50f);
                NoiseSystem.Emit(transform.position, 35f, 0.85f, true);
                GreenSmoke.Burst(transform.position + Vector3.up * 2f);
                g.Hud.Notify("Green smoke blows out of the pipes! The pressure reset. That was LOUD...");
                g.Player.Stats.AddStress(30f);
                return;
            }
            Sequence.Add(colorIndex);
            g.Hud.Notify(names[colorIndex] + " valve opened (" + Sequence.Count + "/3)");
            if (Sequence.Count == 3)
            {
                Sequence.Clear();
                g.SetFlag("valves_done");
                AudioManager.I.PlayAt("machine_rumble", transform.position, 1f, 40f);
                AudioManager.I.PlayAt("power_on", transform.position, 1f, 40f);
                g.Hud.Notify("The furnace machine starts! Something is lifting in the back of the room...");
            }
        }
    }

    public static class GreenSmoke
    {
        public static void Burst(Vector3 pos)
        {
            var go = new GameObject("GreenSmoke");
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 2f;
            main.loop = false;
            main.startLifetime = 4f;
            main.startSpeed = 2.5f;
            main.startSize = 2.5f;
            main.startColor = new Color(0.3f, 0.9f, 0.3f, 0.35f);
            main.maxParticles = 200;
            var em = ps.emission;
            em.rateOverTime = 70f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 35f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0.4f, 0), new GradientAlphaKey(0f, 1) });
            col.color = grad;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = AssetLib.Particle(new Color(0.4f, 1f, 0.4f, 0.5f));
            ps.Play();
            Object.Destroy(go, 7f);
        }
    }

    // ======================================================================= CAGE (Elsa)
    public class Cage : Interactable
    {
        Transform bars;

        public override string Prompt => Game.I.HasFlag("valves_done") ? "" : "Elsa is locked in the cage";
        public override bool CanInteract => !Game.I.HasFlag("valves_done");
        public override void Interact()
        {
            Game.I.Hud.Subtitle("Elsa", "Get me out! The furnace valves open this cage - but the ORDER matters. Lars wrote it down in the control room!", 5f);
        }

        public static Cage Create(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Cage");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var c = go.AddComponent<Cage>();
            c.bars = new GameObject("Bars").transform;
            c.bars.SetParent(go.transform, false);
            var m = AssetLib.Solid(new Color(0.25f, 0.24f, 0.22f), 0.4f, 0.8f);
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f;
                AssetLib.Block(c.bars, new Vector3(Mathf.Cos(a) * 1.1f, 1.2f, Mathf.Sin(a) * 1.1f), new Vector3(0.06f, 2.4f, 0.06f), m, false, "Bar");
            }
            AssetLib.Cyl(c.bars, new Vector3(0, 2.45f, 0), 2.3f, 0.1f, m);
            var col = c.bars.gameObject.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 1.2f, 0); col.radius = 1.15f; col.height = 2.6f;
            AssetLib.Block(go.transform, new Vector3(0, 6f, 0), new Vector3(0.04f, 7f, 0.04f), m, false, "Chain");
            return c;
        }

        void Update()
        {
            if (Game.I == null) return;
            if (Game.I.HasFlag("valves_done"))
                bars.localPosition = Vector3.MoveTowards(bars.localPosition, new Vector3(0, 2.8f, 0), Time.deltaTime * 0.6f);
        }
    }

    // ======================================================================= FLOODLIGHT (boss weakness)
    public class Floodlight : Interactable
    {
        Light spot;
        Renderer lens;
        System.Collections.Generic.List<Material> glow;
        float onT, coolT;

        void Glow(Color c)
        {
            if (lens != null) lens.material.SetColor("_EmissionColor", c);
            if (glow != null) foreach (var m in glow) m.SetColor("_EmissionColor", c);
        }
        Transform head;

        public static Floodlight Create(Transform parent, Vector3 pos, Vector3 aimAt)
        {
            var go = new GameObject("Floodlight");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var f = go.AddComponent<Floodlight>();
            var m = AssetLib.Surface("Metal", new Color(0.5f, 0.5f, 0.5f), 0.4f, 0.7f);
            AssetLib.Cyl(go.transform, new Vector3(0, 3f, 0), 0.25f, 6f, m, true, "Pole");
            AssetLib.Block(go.transform, new Vector3(0, 0.6f, 0.4f), new Vector3(0.5f, 0.7f, 0.3f), AssetLib.Solid(new Color(0.7f, 0.6f, 0.1f), 0.4f), true, "SwitchBox");
            f.head = new GameObject("Head").transform;
            f.head.SetParent(go.transform, false);
            f.head.localPosition = new Vector3(0, 6.2f, 0);
            f.head.LookAt(aimAt + Vector3.up * 1f);
            var holder = new GameObject("Model").transform;
            holder.SetParent(f.head, false);
            holder.localPosition = new Vector3(0, 0.5f, 0);
            f.glow = AssetLib.LampModel("Lamp_Flood", holder, 1.0f, true);
            if (f.glow == null)
            {
                Destroy(holder.gameObject);
                AssetLib.Block(f.head, Vector3.zero, new Vector3(1.4f, 1f, 0.5f), m, false, "Housing");
                f.lens = AssetLib.Block(f.head, new Vector3(0, 0, 0.26f), new Vector3(1.2f, 0.85f, 0.02f), AssetLib.EmissiveInstance(new Color(1f, 0.95f, 0.85f), 0f), false, "Lens").GetComponent<Renderer>();
            }
            var lg = new GameObject("Spot");
            lg.transform.SetParent(f.head, false);
            lg.transform.localPosition = new Vector3(0, 0, 0.4f);
            f.spot = lg.AddComponent<Light>();
            f.spot.type = LightType.Spot;
            f.spot.range = 40f;
            f.spot.spotAngle = 50f;
            f.spot.intensity = 12f;
            f.spot.color = new Color(1f, 0.96f, 0.88f);
            f.spot.shadows = LightShadows.None;
            f.spot.enabled = false;
            return f;
        }

        public bool IsOn => onT > 0;

        void Update()
        {
            float dt = Time.deltaTime;
            if (onT > 0)
            {
                onT -= dt;
                spot.enabled = true;
                spot.intensity = 12f * (onT < 2f ? (Mathf.Sin(Time.time * 40f) > 0 ? 1f : 0.2f) : 1f);
                Glow(Color.white * 6f);
                if (Game.I != null && Game.I.Boss != null)
                {
                    var b = Game.I.Boss;
                    Vector3 to = b.transform.position + Vector3.up - spot.transform.position;
                    if (to.magnitude < 40f && Vector3.Angle(spot.transform.forward, to) < 26f) b.OnFloodlight(dt);
                }
                if (onT <= 0) coolT = 18f;
            }
            else
            {
                spot.enabled = false;
                Glow(coolT > 0 ? new Color(0.6f, 0.15f, 0f) : Color.black);
                coolT -= dt;
            }
        }

        public override string Prompt
        {
            get
            {
                if (!Game.I.HasFlag("boss_started")) return "Floodlight (no reason to turn it on now)";
                if (onT > 0) return "Floodlight is ON";
                if (coolT > 0) return "Floodlight is cooling down (" + Mathf.CeilToInt(coolT) + ")";
                return "Turn ON the floodlight";
            }
        }

        public override bool CanInteract => Game.I.HasFlag("boss_started") && onT <= 0 && coolT <= 0;

        public override void Interact()
        {
            onT = 12f;
            AudioManager.I.PlayAt("power_on", transform.position + Vector3.up * 6f, 1f, 60f);
            NoiseSystem.Emit(transform.position, 30f, 0.5f, true);
            Game.I.Hud.Notify("FLOODLIGHT ON! Lure the monster into the light!");
        }
    }

    // ======================================================================= GATE
    public class Gate : Interactable
    {
        public Transform leafL, leafR;
        public bool opening;

        public override string Prompt => "Gate";
        public override void Interact()
        {
            AudioManager.I.PlayAt("gate", transform.position, 0.5f, 30f);
            Game.I.Hud.Notify("Locked with heavy chains. There's no way out... yet.");
        }

        void Update()
        {
            if (!opening) return;
            if (leafL != null) leafL.localRotation = Quaternion.RotateTowards(leafL.localRotation, Quaternion.Euler(0, -100f, 0), Time.deltaTime * 30f);
            if (leafR != null) leafR.localRotation = Quaternion.RotateTowards(leafR.localRotation, Quaternion.Euler(0, 100f, 0), Time.deltaTime * 30f);
        }
    }

    // ======================================================================= LOOT SACK (your items after death)
    public class LootSack : Interactable
    {
        public List<ItemStack> contents = new List<ItemStack>();

        public static LootSack Spawn(Vector3 pos, List<ItemStack> items)
        {
            var go = new GameObject("LootSack");
            go.transform.position = pos;
            var s = go.AddComponent<LootSack>();
            s.contents = new List<ItemStack>(items);
            AssetLib.Ball(go.transform, new Vector3(0, 0.3f, 0), 0.7f, AssetLib.Surface("Cloth", new Color(0.35f, 0.3f, 0.22f)), "Sack");
            AssetLib.Ball(go.transform, new Vector3(0, 0.8f, 0), 0.08f, AssetLib.Emissive(new Color(1f, 0.6f, 0.2f), 4f), "Glint");
            var c = go.AddComponent<SphereCollider>();
            c.center = new Vector3(0, 0.3f, 0); c.radius = 0.4f;
            go.layer = 2;
            return s;
        }

        void Start() { if (Game.I != null) Game.I.Sacks.Add(this); }
        void OnDestroy() { if (Game.I != null) Game.I.Sacks.Remove(this); }

        public override string Prompt => "Take back your things (" + contents.Count + ")";

        public override void Interact()
        {
            var inv = Game.I.Player.Inv;
            var left = new List<ItemStack>();
            foreach (var st in contents)
            {
                if (st.type == ItemType.Key && inv.KeyCount >= 3) { left.Add(st); continue; }
                int l = inv.Add(st);
                if (l > 0) left.Add(new ItemStack(st.type, l, st.keyId));
                else if (Items.IsWeapon(st.type)) Game.I.Player.Weapons.OnPickedUpWeapon(st.type);
            }
            contents = left;
            AudioManager.I.Play2D("pickup", 0.7f);
            if (contents.Count == 0) { Game.I.Hud.Notify("You got your things back."); Destroy(gameObject); }
            else Game.I.Hud.Notify("Not everything fit. Some items are still in the sack.");
        }
    }

    // ======================================================================= BROKEN ROBOT DECOR (creepy twitches)
    public class BrokenRobot : MonoBehaviour
    {
        public Rig rig;
        float t;

        void Update()
        {
            if (Game.I == null || Game.I.Player == null) return;
            t -= Time.deltaTime;
            if (t > 0) return;
            t = Random.Range(3f, 9f);
            float d = (Game.I.Player.transform.position - transform.position).magnitude;
            if (d < 6f && Random.value < 0.35f)
            {
                rig.Twitch();
                AudioManager.I.PlayAt("servo", transform.position + Vector3.up, 0.5f, 12f, Random.Range(0.7f, 1.2f));
            }
        }
    }
}
