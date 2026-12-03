using UnityEditor;

namespace Game.Unity.Editor
{
    /// <summary>
    /// 장수 초상 그림 가져오기 (2026-12-03 사용자: 1000명 모두 앱에): Resources/Art/portraits/ 아래 그림은 넣기만 하면
    /// 스프라이트 · 최대 256 · 밉맵 없음 · 압축(Android · iOS ASTC 6x6, 그 밖 기본 압축)으로 맞춘다. 원본을 크게 넣어도 앱 용량은 같다 (한 장 약 30KB).
    /// </summary>
    public sealed class PortraitImport : AssetPostprocessor
    {
        public const string Folder = "/Resources/Art/portraits/";
        public const int MaxSize = 256;

        private void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains(Folder)) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.maxTextureSize = MaxSize;
            ti.textureCompression = TextureImporterCompression.Compressed;
            foreach (var platform in new[] { "Android", "iPhone" })
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = platform, overridden = true, maxTextureSize = MaxSize,
                    format = TextureImporterFormat.ASTC_6x6, textureCompression = TextureImporterCompression.Compressed,
                });
        }
    }
}
