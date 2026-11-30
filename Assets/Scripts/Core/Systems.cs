using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace S6D
{
    /// <summary>Tiny wrapper around the new Input System so the rest of the code stays short.</summary>
    public static class InputX
    {
        public static bool Down(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        public static bool Held(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;
        public static bool Up(Key k) => Keyboard.current != null && Keyboard.current[k].wasReleasedThisFrame;
        public static bool MouseDown(int b) => Mouse.current != null && Btn(b).wasPressedThisFrame;
        public static bool MouseHeld(int b) => Mouse.current != null && Btn(b).isPressed;
        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
        static UnityEngine.InputSystem.Controls.ButtonControl Btn(int b) => b == 0 ? Mouse.current.leftButton : b == 1 ? Mouse.current.rightButton : Mouse.current.middleButton;
        public static bool AnySkip => Down(Key.Space) || Down(Key.Escape) || Down(Key.Enter);

        public static int DigitDown()
        {
            for (int i = 0; i <= 9; i++)
            {
                if (Down(Key.Digit0 + i) || Down(Key.Numpad0 + i)) return i;
            }
            return -1;
        }
    }

    /// <summary>Everything that makes a sound monsters can hear goes through here.</summary>
    public static class NoiseSystem
    {
        public struct NoiseEvent
        {
            public Vector3 pos;
            public float radius;
            public float loudness; // 0..1, >=0.9 hurts the Stalker, >=0.6 scares the Crawler
            public bool fromPlayer;
        }

        public static event Action<NoiseEvent> OnNoise;
        public static float LastPlayerNoise; // for HUD meter

        public static void Emit(Vector3 pos, float radius, float loudness, bool fromPlayer)
        {
            if (fromPlayer) LastPlayerNoise = Mathf.Max(LastPlayerNoise, Mathf.Clamp01(radius / 30f));
            OnNoise?.Invoke(new NoiseEvent { pos = pos, radius = radius, loudness = loudness, fromPlayer = fromPlayer });
        }

        public static void Clear() { OnNoise = null; }
    }

    public interface IDamageable
    {
        void TakeDamage(float amount, Vector3 point, object source);
    }

    public static class SaveSystem
    {
        static string PathFile => Path.Combine(Application.persistentDataPath, "s6d_save.json");
        public static bool HasSave => File.Exists(PathFile);

        public static void Write(SaveData d)
        {
            try { File.WriteAllText(PathFile, JsonUtility.ToJson(d, true)); }
            catch (Exception e) { Debug.LogError("Save failed: " + e.Message); }
        }

        public static SaveData Read()
        {
            try { return HasSave ? JsonUtility.FromJson<SaveData>(File.ReadAllText(PathFile)) : null; }
            catch (Exception e) { Debug.LogError("Load failed: " + e.Message); return null; }
        }

        public static void Delete() { if (HasSave) File.Delete(PathFile); }
    }

    /// <summary>All lore notes. Written by old workers, the director and the missing people.</summary>
    public static class NoteDB
    {
        public class Note { public string title, text; }

        static readonly Dictionary<string, Note> notes = new Dictionary<string, Note>
        {
            { "news", new Note { title = "Newspaper Clipping", text =
                "THREE WORKERS MISSING AT OLD ROBOT FACTORY\n\n" +
                "Police are searching for Greta Lind (41), machine technician, Omar Haddad (35), night guard, and Elsa Berg (29), robot engineer. " +
                "All three were last seen near the abandoned Lindqvist Robotics factory on the hill.\n\n" +
                "The factory has been closed for years. Locals report strange lights, screaming at night and 'tall shapes' behind the fence. " +
                "Police say they found nothing. The gate has been chained shut." } },

            { "founder", new Note { title = "Brass Plaque", text =
                "LINDQVIST ROBOTICS\nFOUNDED 1907\n\n" +
                "\"Machines built to make human lives better.\"\n— Arvid Lindqvist, founder\n\n" +
                "(Someone has scratched the words 'HE WAS THE LAST KIND ONE' into the metal.)" } },

            { "workshop", new Note { title = "Note on the Workbench", text =
                "To the night shift:\n\nSTOP kicking the robots. Unit 12 has dents all over its face AGAIN. " +
                "And tell the visitors to keep their kids away from the assembly line. Yesterday a boy spat on Unit 4 and laughed.\n\n" +
                "I know they are 'just machines'. But Unit 4 turned its head and watched that boy walk all the way to the bus.\n\n" +
                "They remember. I swear they remember.\n— Lars, workshop" } },

            { "guard", new Note { title = "Guard's Diary", text =
                "Night 3: Something is laughing in the vents. High and wet, like a child with a cold.\n\n" +
                "Night 5: All the broken robots in the hall were facing the wall when I came in. I did not move them.\n\n" +
                "Night 6: The big black one stood behind the conveyor for an hour. It doesn't blink. It doesn't have to.\n" +
                "When I turned my flashlight on it, it covered its eyes and backed away. Light hurts it. Remember that.\n\n" +
                "Night 7: I'm leaving the key to the offices with Greta. I'm not coming back." } },

            { "power", new Note { title = "Maintenance Log - Power Room", text =
                "Main fuse box: TWO FUSES MISSING (blown during the incident).\n" +
                "Spare fuses: one in the Medical Bay cabinet, one in the Locker Room.\n\n" +
                "Insert both fuses, then pull the lever. Main power runs the assembly hall lights and the shutter to the furnace room.\n\n" +
                "Do NOT turn the power on while the big one is in the hall. The lights make it furious." } },

            { "code", new Note { title = "Memo from the Director", text =
                "To all staff:\n\nThe Power Room door code has been changed AGAIN because somebody keeps writing it on the wall.\n\n" +
                "The code is now the year this miserable place opened. If you don't know it, read the plaque in the lobby.\n\n" +
                "— Director M. Krantz" } },

            { "chainsaw", new Note { title = "Warning Sign (scribbled)", text =
                "UNIT 7 - LUMBER CUTTER\n\nIts saw is old and rusty. It jams and sputters.\n" +
                "When it runs too long the motor overheats and it HAS TO STOP AND COOL DOWN.\n\n" +
                "That's when you hide. Don't fight it without a rifle." } },

            { "repairman", new Note { title = "Repairman's Daily Checklist", text =
                "Lars - Tuesday\n" +
                "[x] oil conveyor 3\n[ ] check furnace pressure (skip, no time)\n[ ] replace cracked valve seals (next week)\n[x] coffee\n\n" +
                "IF THE BOILER PRESSURE GETS TOO HIGH:\nOpen the valves IN ORDER:  RED  ->  BLUE  ->  GREEN.\n" +
                "Any other order and the green smoke blows back out of the pipes. Last time it got on Ivar.\n\n" +
                "(The handwriting gets shakier at the bottom.) I should have checked the pressure." } },

            { "elsa", new Note { title = "Elsa's Research Notes", text =
                "The green smoke from the furnace changes them. It's not a virus, it's something in the old coolant.\n\n" +
                "UNIT ZERO - the founder's first robot. Tall, black, red eyes. It hears EVERYTHING. " +
                "But very bright light and very loud sounds hurt it. The floodlights in the loading dock could stop it.\n\n" +
                "The small one... used to be a person. Ivar from the night shift. It laughs. It hates loud noises - stomp, and it runs.\n\n" +
                "If anyone finds this: I hid in the furnace room cage. The valves will open it." } },

            { "manager", new Note { title = "Director Krantz's Diary", text =
                "Arvid built robots to help people. Sentimental old fool. Robots are TOOLS.\n\n" +
                "I cut the repair budget in half. I let the school visits continue - let the children laugh at them, it's good PR.\n" +
                "The workers kick them when they're slow. Fine. Faster that way.\n\n" +
                "Project VERDANT: green coolant gas to make the units obey. Unit Zero refused it. We forced it.\n\n" +
                "Last entry: The units stopped working today. All of them. They are just... standing there. Looking at us." } },

            { "nurse", new Note { title = "Medical Bay Report", text =
                "Patient: Ivar N., night shift.\nExposed to green smoke from furnace valve.\n\n" +
                "Day 2: Skin turning grey-green. Complains of cold.\nDay 4: He is SHORTER. I measured twice.\n" +
                "Day 6: Laughs in his sleep. Crawled into the air vent. Could not get him out.\n\n" +
                "I'm locking the medical bay and taking the healthkits I can carry." } },
        };

        public static Note Get(string id) => notes.TryGetValue(id, out var n) ? n : new Note { title = id, text = "..." };
    }
}
