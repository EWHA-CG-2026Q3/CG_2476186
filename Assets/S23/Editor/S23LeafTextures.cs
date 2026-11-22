using System.IO;
using UnityEditor;
using UnityEngine;

// 나뭇잎 PBR 텍스처 세트(Base Color + Normal + Occlusion)를 코드로 그려 PNG로 저장.
// 수업에서는 aitextured.com에서 만들어 받았지만, 같은 세 장을 직접 계산해 만듦.
//  - Base Color: 잎 모양(바깥은 투명), 가운데 잎맥과 옆 잎맥은 밝은 연두
//  - Normal    : 잎맥을 볼록하게 한 높이 지도의 기울기로 계산
//  - Occlusion : 잎맥 옆 골과 가장자리를 조금 어둡게
public static class S23LeafTextures
{
    public const string Folder = "Assets/S23/Textures";
    public const string BaseColorPath = Folder + "/S23_Leaf_BaseColor.png";
    public const string NormalPath = Folder + "/S23_Leaf_Normal.png";
    public const string OcclusionPath = Folder + "/S23_Leaf_Occlusion.png";
    const int Size = 512;

    [MenuItem("CG/S23 나뭇잎 텍스처 만들기")]
    public static void Generate()
    {
        Directory.CreateDirectory(Folder);
        var height = new float[Size, Size];
        var baseColor = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        var ao = new Texture2D(Size, Size, TextureFormat.RGBA32, false);

        Color dark = new Color(0.2f, 0.48f, 0.15f);
        Color light = new Color(0.46f, 0.72f, 0.26f);
        Color vein = new Color(0.72f, 0.86f, 0.46f);

        for (int py = 0; py < Size; py++)
        {
            float v = (py + 0.5f) / Size;              // 잎 밑(0) → 잎 끝(1)
            float halfWidth = HalfWidth(v);
            for (int px = 0; px < Size; px++)
            {
                float x = (px + 0.5f) / Size * 2f - 1f; // 왼쪽 가장자리(-1) → 오른쪽(1)
                float ax = Mathf.Abs(x);
                float edge = halfWidth - ax;             // 잎 안쪽이면 양수
                float alpha = Mathf.Clamp01(edge * Size * 0.5f + 0.5f);

                float across = halfWidth > 0.001f ? Mathf.Clamp01(ax / halfWidth) : 1f;
                float midrib = Mathf.Clamp01(1f - ax / 0.03f) * (v < 0.97f ? 1f : 0f);
                // 옆 잎맥: 가운데에서 끝쪽으로 비스듬히 뻗음
                float w = v - 0.32f * ax;
                float f = Mathf.Abs(Mathf.Repeat(w * 9f, 1f) - 0.5f) * 2f;   // 잎맥 위 = 1
                float lateral = Mathf.SmoothStep(0f, 1f, (f - 0.86f) / 0.14f) * Mathf.Clamp01((0.95f - across) * 4f) * Mathf.Clamp01((v - 0.06f) * 10f);
                float veinMask = Mathf.Max(midrib, lateral * 0.8f);

                float noise = Mathf.PerlinNoise(px * 0.035f, py * 0.035f) * 0.5f + Mathf.PerlinNoise(px * 0.12f, py * 0.12f) * 0.5f;
                Color leaf = Color.Lerp(dark, light, across * 0.55f + noise * 0.35f + v * 0.15f);
                leaf = Color.Lerp(leaf, vein, veinMask * 0.85f);
                leaf.a = alpha;
                baseColor.SetPixel(px, py, leaf);

                // 높이: 잎 가운데가 살짝 볼록 + 잎맥이 도드라짐
                height[px, py] = alpha > 0f ? (0.35f * (1f - across * across) + 0.5f * midrib + 0.3f * lateral) : 0f;

                float groove = Mathf.SmoothStep(0f, 1f, (f - 0.6f) / 0.25f) * (1f - lateral);
                float occ = 1f - 0.25f * groove - 0.2f * across * across;
                ao.SetPixel(px, py, new Color(occ, occ, occ, 1f));
            }
        }

        var normal = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        const float strength = 6f;
        for (int py = 0; py < Size; py++)
        {
            for (int px = 0; px < Size; px++)
            {
                float dx = height[Mathf.Min(px + 1, Size - 1), py] - height[Mathf.Max(px - 1, 0), py];
                float dy = height[px, Mathf.Min(py + 1, Size - 1)] - height[px, Mathf.Max(py - 1, 0)];
                Vector3 n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                normal.SetPixel(px, py, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
        }

        Save(baseColor, BaseColorPath);
        Save(normal, NormalPath);
        Save(ao, OcclusionPath);

        Import(BaseColorPath, TextureImporterType.Default, true, true);
        Import(NormalPath, TextureImporterType.NormalMap, false, false);
        Import(OcclusionPath, TextureImporterType.Default, false, false);
        Debug.Log("[S23] 나뭇잎 텍스처 세 장 저장");
    }

    // 잎 밑에서 끝까지의 반폭: 밑은 잎자루처럼 좁고, 가운데가 넓고, 끝은 뾰족함
    static float HalfWidth(float v)
    {
        if (v < 0.04f) return 0.05f;
        float t = (v - 0.04f) / 0.96f;
        return Mathf.Max(0.05f * (1f - t * 4f), 0.92f * Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.8f) * (1f - 0.35f * t));
    }

    static void Save(Texture2D tex, string path)
    {
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    static void Import(string path, TextureImporterType type, bool sRGB, bool alpha)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = type;
        importer.sRGBTexture = sRGB;
        importer.alphaIsTransparency = alpha;
        importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.SaveAndReimport();
    }
}
