using System;
using System.Collections.Generic;
using UnityEngine;

namespace S6D
{
    public enum GameState { Loading, Menu, Cutscene, Playing, Paused, Dead, Ending }
    public enum Difficulty { LittleScary = 0, Scary = 1, Nightmare = 2 }
    public enum ItemType { None, Flashlight, Battery, Food, Healthkit, PistolAmmo, RifleAmmo, Knife, Pistol, Rifle, AK47, Key, Fuse, RobotPart, Walkie, Backpack }
    public enum WeaponType { Fists = 0, Knife = 1, Pistol = 2, Rifle = 3, AK47 = 4 }
    public enum MonsterKind { Robot, Stalker, Chainsaw, Crawler }
    public enum EndingType { Good, PrettyGood, Bad, LostAllLives }

    [Serializable]
    public struct ItemStack
    {
        public ItemType type;
        public int count;
        public int keyId;
        public ItemStack(ItemType t, int c, int key = 0) { type = t; count = c; keyId = key; }
        public bool IsEmpty => type == ItemType.None || count <= 0;
        public static ItemStack Empty => new ItemStack(ItemType.None, 0);
    }

    public static class Items
    {
        public static string KeyName(int id)
        {
            switch (id)
            {
                case 1: return "Office Key";
                case 2: return "Locker Room Key";
                case 3: return "Loading Dock Key";
                default: return "Key #" + id;
            }
        }

        public static string Name(ItemType t, int keyId = 0)
        {
            switch (t)
            {
                case ItemType.Flashlight: return "Flashlight";
                case ItemType.Battery: return "Battery";
                case ItemType.Food: return "Canned Food";
                case ItemType.Healthkit: return "Healthkit";
                case ItemType.PistolAmmo: return "Pistol Ammo";
                case ItemType.RifleAmmo: return "Rifle Ammo";
                case ItemType.Knife: return "Knife";
                case ItemType.Pistol: return "Pistol";
                case ItemType.Rifle: return "Hunting Rifle";
                case ItemType.AK47: return "AK-47";
                case ItemType.Key: return KeyName(keyId);
                case ItemType.Fuse: return "Fuse";
                case ItemType.RobotPart: return "Robot Part";
                case ItemType.Walkie: return "Walkie-Talkie";
                case ItemType.Backpack: return "Backpack";
            }
            return "?";
        }

        public static int MaxStack(ItemType t)
        {
            switch (t)
            {
                case ItemType.Battery: return 3;
                case ItemType.Food: return 2;
                case ItemType.PistolAmmo: return 36;
                case ItemType.RifleAmmo: return 30;
                case ItemType.Fuse: return 2;
                case ItemType.RobotPart: return 4;
                default: return 1;
            }
        }

        public static string Description(ItemType t)
        {
            switch (t)
            {
                case ItemType.Flashlight: return "Very important. Uses batteries. [F] toggles.";
                case ItemType.Battery: return "Recharges the flashlight. Bo's robot can use it too.";
                case ItemType.Food: return "Restores hunger and a little health.";
                case ItemType.Healthkit: return "Restores a lot of health. Can help injured people.";
                case ItemType.PistolAmmo: return "9mm rounds for the pistol.";
                case ItemType.RifleAmmo: return "Rounds for the rifle and the AK-47.";
                case ItemType.Knife: return "Silent melee weapon. [2]";
                case ItemType.Pistol: return "Two shots kill an old robot. Loud! [3]";
                case ItemType.Rifle: return "Powerful but slow. Can kill the chainsaw robot. [4]";
                case ItemType.AK47: return "Automatic. Eats ammo fast. [5]";
                case ItemType.Key: return "Opens a locked door. You can only carry 3 keys.";
                case ItemType.Fuse: return "Goes into a fuse box.";
                case ItemType.RobotPart: return "Bo can build something with 3 of these.";
                case ItemType.Walkie: return "[T] calls Bo. [G] tells Bo to stick together / explore.";
            }
            return "";
        }

        public static bool IsWeapon(ItemType t) => t == ItemType.Knife || t == ItemType.Pistol || t == ItemType.Rifle || t == ItemType.AK47;

        public static WeaponType ToWeapon(ItemType t)
        {
            switch (t)
            {
                case ItemType.Knife: return WeaponType.Knife;
                case ItemType.Pistol: return WeaponType.Pistol;
                case ItemType.Rifle: return WeaponType.Rifle;
                case ItemType.AK47: return WeaponType.AK47;
            }
            return WeaponType.Fists;
        }

        public static ItemType FromWeapon(WeaponType w)
        {
            switch (w)
            {
                case WeaponType.Knife: return ItemType.Knife;
                case WeaponType.Pistol: return ItemType.Pistol;
                case WeaponType.Rifle: return ItemType.Rifle;
                case WeaponType.AK47: return ItemType.AK47;
            }
            return ItemType.None;
        }

        public static Color UIColor(ItemType t)
        {
            switch (t)
            {
                case ItemType.Healthkit: return new Color(0.85f, 0.25f, 0.25f);
                case ItemType.Food: return new Color(0.75f, 0.6f, 0.3f);
                case ItemType.Battery: return new Color(0.4f, 0.8f, 0.4f);
                case ItemType.Key: return new Color(0.95f, 0.8f, 0.3f);
                case ItemType.PistolAmmo:
                case ItemType.RifleAmmo: return new Color(0.8f, 0.7f, 0.5f);
                case ItemType.Fuse: return new Color(0.5f, 0.7f, 1f);
                case ItemType.RobotPart: return new Color(0.6f, 0.65f, 0.7f);
            }
            return new Color(0.7f, 0.7f, 0.7f);
        }
    }

    /// <summary>Difficulty ("läskighetsnivå") multipliers.</summary>
    public static class Diff
    {
        public static Difficulty Level = Difficulty.Scary;
        static float P(float easy, float normal, float hard) => Level == Difficulty.LittleScary ? easy : Level == Difficulty.Scary ? normal : hard;
        public static float MonsterSpeed => P(0.85f, 1f, 1.15f);
        public static float Hearing => P(0.75f, 1f, 1.3f);
        public static float Damage => P(0.6f, 1f, 1.4f);
        public static float BatteryDrain => P(0.7f, 1f, 1.35f);
        public static float SkillZoneDeg => P(75f, 55f, 38f);
        public static float JumpscareCooldown => P(90f, 45f, 25f);
        public static float Hunger => P(0.7f, 1f, 1.3f);
        public static float MashPower => P(0.16f, 0.12f, 0.09f);
        public static float BossHealth => P(1100f, 1600f, 2200f);
        public static string Name(Difficulty d) => d == Difficulty.LittleScary ? "A Little Scary" : d == Difficulty.Scary ? "Scary" : "NIGHTMARE";
    }

    public static class Settings
    {
        public static float Master = 1f, Music = 0.7f, Sensitivity = 1f, Fov = 70f;
        public static bool InvertY = false;

        public static void Load()
        {
            Master = PlayerPrefs.GetFloat("s6d_master", 1f);
            Music = PlayerPrefs.GetFloat("s6d_music", 0.7f);
            Sensitivity = PlayerPrefs.GetFloat("s6d_sens", 1f);
            Fov = PlayerPrefs.GetFloat("s6d_fov", 70f);
            InvertY = PlayerPrefs.GetInt("s6d_inv", 0) == 1;
            Diff.Level = (Difficulty)PlayerPrefs.GetInt("s6d_diff", 1);
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("s6d_master", Master);
            PlayerPrefs.SetFloat("s6d_music", Music);
            PlayerPrefs.SetFloat("s6d_sens", Sensitivity);
            PlayerPrefs.SetFloat("s6d_fov", Fov);
            PlayerPrefs.SetInt("s6d_inv", InvertY ? 1 : 0);
            PlayerPrefs.SetInt("s6d_diff", (int)Diff.Level);
            PlayerPrefs.Save();
        }
    }

    [Serializable] public class SurvivorSave { public string id; public int state; public float health; }
    [Serializable] public class DroppedSave { public ItemType type; public int count; public int keyId; public Vector3 pos; public bool sack; public List<ItemStack> contents = new List<ItemStack>(); }

    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int difficulty;
        public string savePoint;
        public float health = 100, hunger = 100, battery = 100;
        public int lives = 6;
        public int capacity = 10;
        public List<ItemStack> slots = new List<ItemStack>();
        public List<int> clips = new List<int>();
        public List<string> flags = new List<string>();
        public List<string> notes = new List<string>();
        public float cycleTime;
        public int day = 1;
        public bool boAlive = true;
        public bool boFollow = true;
        public bool robotBuilt, robotAlive;
        public float robotBattery;
        public float boHealth = 100;
        public List<SurvivorSave> survivors = new List<SurvivorSave>();
        public List<DroppedSave> dropped = new List<DroppedSave>();
        public float playTime;
        public int deaths;
        public int saves;
    }
}
