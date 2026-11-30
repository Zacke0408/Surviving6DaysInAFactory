using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace S6D.EditorTools
{
    /// <summary>
    /// Automatic import settings for animation files (e.g. from Mixamo) in Assets/Animationer/:
    ///  - Humanoid rig, so the animation works on ANY humanoid model (it doesn't matter which
    ///    Mixamo character it was downloaded with)
    ///  - no materials/textures, cameras or lights from the file - only the animation is used
    ///  - each clip is named after its file ("Zombie Attack" instead of "mixamo.com")
    ///  - idle/walk/run/crawl/grab clips loop; rotation and height are baked so the model stays
    ///    upright and on the floor, forward movement is left to the game (NavMesh)
    ///
    /// Animation-only files that end up in Resources/Models by mistake are moved to Assets/Animationer/
    /// (everything in Resources is packed into the game, and they are never loaded from there).
    /// Settings are applied once per file; after that you can change them by hand in the Inspector.
    /// </summary>
    public class S6DAnimationImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Animationer";
        const string Marker = "s6d-anim";

        static readonly string[] LoopWords = { "idle", "walk", "run", "sprint", "crawl", "crouch", "strangl", "breath", "jog" };
        static readonly string[] OneShotWords = { " to ", "getting up", "stand up", "taking", "grab rifle", "jump", "death", "dying", "die" };

        /// <summary>Names the game loads from Resources/Models - those files stay where they are.</summary>
        static readonly HashSet<string> ModelNames = new HashSet<string>
        {
            "Stalker", "ChainsawRobot", "Crawler", "Robot", "Bo", "Greta", "Omar", "Elsa", "Police", "Paramedic", "RobotFriend",
            "Locker", "Barrel", "Dumpster", "Bed", "Machine", "MachineWithRobot", "Conveyor", "Shelf", "Crates", "Workbench",
            "Truck", "Car", "PoliceCar", "Ambulance", "SaveDesk", "Flashlight",
        };

        bool Mine => assetPath.StartsWith(Folder + "/") && assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)
                     && ((ModelImporter)assetImporter).userData != Marker;

        void OnPreprocessModel()
        {
            if (!Mine) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.importAnimation = true;
        }

        void OnPreprocessAnimation()
        {
            if (!Mine) return;
            var mi = (ModelImporter)assetImporter;
            string file = Path.GetFileNameWithoutExtension(assetPath);
            string key = " " + file.ToLowerInvariant() + " ";
            bool loop = LoopWords.Any(key.Contains) && !OneShotWords.Any(key.Contains);
            var clips = mi.defaultClipAnimations;
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                c.name = clips.Length == 1 ? file : file + " " + c.takeName;
                c.loopTime = loop;
                c.lockRootRotation = true;       // bake rotation: stays facing forward
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;        // bake height: feet stay on the floor (death still falls down)
                c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = false;    // forward motion is root motion, which the game ignores
                clips[i] = c;
            }
            mi.clipAnimations = clips;
            mi.userData = Marker;
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            var toMove = new List<string>();
            foreach (var p in imported)
            {
                if (!p.StartsWith("Assets/Resources/Models/") || !p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (ModelNames.Contains(Path.GetFileNameWithoutExtension(p))) continue;
                if (Path.GetFileNameWithoutExtension(p).StartsWith("Weapon_") || Path.GetFileNameWithoutExtension(p).StartsWith("Item_")) continue;
                bool hasAnim = AssetDatabase.LoadAllAssetsAtPath(p).Any(a => a is AnimationClip c && !c.name.StartsWith("__preview__"));
                if (hasAnim) toMove.Add(p);
            }
            if (toMove.Count == 0) return;
            EditorApplication.delayCall += () =>
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Animationer");
                foreach (var p in toMove)
                {
                    string dst = AssetDatabase.GenerateUniqueAssetPath(Folder + "/" + Path.GetFileName(p));
                    string err = AssetDatabase.MoveAsset(p, dst);
                    if (!string.IsNullOrEmpty(err)) { Debug.LogWarning("Could not move " + p + ": " + err); continue; }
                    AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate); // apply the animation settings above
                    Debug.Log("Animation file moved out of Resources: " + dst);
                }
            };
        }
    }
}
