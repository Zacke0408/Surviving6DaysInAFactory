#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace S6D.EditorTools
{
    /// <summary>
    /// Runs automatically in the editor. Creates base material assets (so URP shaders and their
    /// keyword variants are included in builds), the Resources folders for downloaded assets,
    /// and makes sure the scene is in the build list.
    /// </summary>
    [InitializeOnLoad]
    static class S6DSetup
    {
        static S6DSetup() { EditorApplication.delayCall += Run; }

        [MenuItem("S6D/Run Project Setup")]
        static void Run()
        {
            Folder("Assets", "Resources");
            foreach (var sub in new[] { "Models", "Audio", "Textures", "UI" }) Folder("Assets/Resources", sub);

            Mat("S6D_Lit", "Universal Render Pipeline/Lit", m => { });
            Mat("S6D_LitEmissive", "Universal Render Pipeline/Lit", m => { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.red); });
            Mat("S6D_LitCutout", "Universal Render Pipeline/Lit", m => { m.SetFloat("_AlphaClip", 1); m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450; });
            Mat("S6D_LitNormal", "Universal Render Pipeline/Lit", m => { m.EnableKeyword("_NORMALMAP"); });
            Mat("S6D_Particle", "Universal Render Pipeline/Particles/Unlit", m =>
            {
                m.SetFloat("_Surface", 1); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
            });

            var scenes = EditorBuildSettings.scenes.ToList();
            const string scenePath = "Assets/Scenes/SampleScene.unity";
            if (File.Exists(scenePath) && !scenes.Any(s => s.path == scenePath))
            {
                scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }

        static void Folder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        static void Mat(string name, string shader, System.Action<Material> setup)
        {
            string path = "Assets/Resources/" + name + ".mat";
            if (File.Exists(path)) return;
            var sh = Shader.Find(shader);
            if (sh == null) return;
            var m = new Material(sh);
            setup(m);
            AssetDatabase.CreateAsset(m, path);
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
