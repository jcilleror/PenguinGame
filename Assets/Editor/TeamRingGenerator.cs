using System.IO;
using UnityEditor;
using UnityEngine;

public static class TeamRingGenerator
{
    // ---------- Ajustes ----------
    const string OutputPath = "Assets/Textures/TeamRing.png";
    const int Size = 512;               // 256 / 512 / 1024

    // Unidades normalizadas: 1.0 = mitad de la textura (borde)
    const float RingOuterRadius = 0.80f;
    const float RingThickness   = 0.07f;
    const float EdgeSoftness    = 1.5f; // suavizado del borde en píxeles

    static readonly bool AddMarker = true; // marcador frontal (arriba de la textura = +Z del jugador)
    static readonly bool MarkerOutward = true; // true: fuera del aro | false: dentro, apuntando al centro
    const float MarkerGap       = 0.025f;
    const float MarkerHeight    = 0.11f;
    const float MarkerWidth     = 0.15f;
    // -----------------------------

    [MenuItem("Tools/Hockey/Generar TeamRing.png")]
    public static void Generate()
    {
        float half = Size * 0.5f;
        float outer = RingOuterRadius * half;
        float thick = RingThickness * half;
        float mid = outer - thick * 0.5f;
        float halfThick = thick * 0.5f;

        // Triángulo del marcador (en píxeles, origen en el centro, Y hacia arriba)
        Vector2 a = default, b = default, c = default;
        if (AddMarker)
        {
            float gap = MarkerGap * half, h = MarkerHeight * half, w = MarkerWidth * half * 0.5f;
            if (MarkerOutward)
            {
                float baseY = outer + gap;
                a = new Vector2(-w, baseY); b = new Vector2(w, baseY); c = new Vector2(0, baseY + h);
            }
            else
            {
                float baseY = (outer - thick) - gap;
                a = new Vector2(-w, baseY); b = new Vector2(w, baseY); c = new Vector2(0, baseY - h);
            }
        }

        // RGB siempre blanco (también donde alfa = 0) para evitar halos oscuros al filtrar
        var pixels = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2(x + 0.5f - half, y + 0.5f - half);

                float d = Mathf.Abs(p.magnitude - mid) - halfThick;   // distancia con signo al aro
                if (AddMarker) d = Mathf.Min(d, SdTriangle(p, a, b, c));

                float t = Mathf.Clamp01(0.5f - d / EdgeSoftness);
                float alpha = t * t * (3f - 2f * t);                  // smoothstep

                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }

        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply();
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);

        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
        File.WriteAllBytes(OutputPath, png);
        AssetDatabase.ImportAsset(OutputPath, ImportAssetOptions.ForceUpdate);

        var imp = (TextureImporter)AssetImporter.GetAtPath(OutputPath);
        imp.textureType = TextureImporterType.Default;
        imp.alphaSource = TextureImporterAlphaSource.FromInput;
        imp.alphaIsTransparency = true;
        imp.sRGBTexture = true;
        imp.mipmapEnabled = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 8;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();

        var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(OutputPath);
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
        Debug.Log($"TeamRing generado en {OutputPath} ({Size}x{Size})");
    }

    // Distancia con signo a un triángulo (negativa dentro)
    static float SdTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
    {
        Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
        Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
        Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
        Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
        Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
        float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
        Vector2 d = Vector2.Min(Vector2.Min(
            new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
            new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
            new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
        return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
    }
}