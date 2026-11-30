using UnityEditor;

namespace S6D.EditorTools
{
    /// <summary>
    /// Import settings for Assets/Resources/Textures:
    ///  - "<Name>_Normal" becomes a Normal map automatically
    ///  - max 2048 px, mipmaps, anisotropic filtering so floors stay sharp at grazing angles
    /// </summary>
    public class S6DTextureImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            if (ti.userData == "s6d-tex") return; // only the first time - later changes in the Inspector are kept
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            if (name.EndsWith("_Normal")) ti.textureType = TextureImporterType.NormalMap;
            ti.maxTextureSize = 2048;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.wrapMode = UnityEngine.TextureWrapMode.Repeat;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (name == "ChainLink")
            {
                // see-through fence: keep the wire visible far away instead of fading into nothing
                ti.alphaIsTransparency = true;
                ti.mipMapsPreserveCoverage = true;
                ti.alphaTestReferenceValue = 0.5f;
            }
            ti.userData = "s6d-tex";
        }
    }
}
