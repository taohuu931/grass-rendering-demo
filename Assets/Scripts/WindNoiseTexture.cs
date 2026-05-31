using Unity.Collections;
using UnityEngine;

public class WindNoiseTexture : MonoBehaviour
{
    [Range(64, 512)]
    public int resolution = 256;

    [Range(0.1f, 50f)]
    public float noiseScale = 10f;

    public Texture2D NoiseTexture { get; private set; }

    void Awake()
    {
        NoiseTexture = new Texture2D(resolution, resolution, TextureFormat.RGFloat, false);
        NoiseTexture.filterMode = FilterMode.Bilinear;
        NoiseTexture.wrapMode = TextureWrapMode.Repeat;

        var rawData = NoiseTexture.GetRawTextureData<float>();

        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float u = (float)x / resolution * noiseScale;
                float v = (float)y / resolution * noiseScale;

                float r = Mathf.PerlinNoise(u + 0.5f, v + 0.5f);
                float g = Mathf.PerlinNoise(u + 100f, v + 100f);

                int idx = (y * resolution + x) * 2;
                rawData[idx]     = r;
                rawData[idx + 1] = g;
            }
        }

        NoiseTexture.Apply();
    }
}
