using UnityEditor;
using UnityEngine;

namespace PinballRoguelite.Editor
{
    /// <summary>Applies one consistent Sprite policy to native V4 PSD layer exports.</summary>
    public sealed class V4LayerSpritePostprocessor : AssetPostprocessor
    {
        private const string LayerRoot = "Assets/Resources/UI/Battle/V4/Layers/";

        [InitializeOnLoadMethod]
        private static void ScheduleImportRepair()
        {
            EditorApplication.delayCall -= ReimportIncorrectLayerSprites;
            EditorApplication.delayCall += ReimportIncorrectLayerSprites;
        }

        [MenuItem("Pinball Roguelite/V4/Reimport PSD Layer Sprites")]
        private static void ReimportIncorrectLayerSprites()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { LayerRoot.TrimEnd('/') });
            int repaired = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || !NeedsRepair(importer)) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.filterMode = UnityEngine.FilterMode.Bilinear;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
                repaired++;
            }
            if (repaired > 0) Debug.Log($"V4 PSD layer sprites reimported: {repaired}");
        }

        private static bool NeedsRepair(TextureImporter importer)
        {
            return importer.textureType != TextureImporterType.Sprite ||
                   importer.spriteImportMode != SpriteImportMode.Single ||
                   importer.mipmapEnabled || !importer.alphaIsTransparency ||
                   importer.textureCompression != TextureImporterCompression.Uncompressed;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(LayerRoot) || !assetPath.EndsWith(".png")) return;
            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = UnityEngine.FilterMode.Bilinear;
            importer.maxTextureSize = 2048;
        }
    }
}
