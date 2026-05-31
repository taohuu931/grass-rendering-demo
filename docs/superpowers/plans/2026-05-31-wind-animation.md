# Grass Wind Animation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add procedural wind animation to grass blades by sampling a pre-generated noise texture in the compute shader to modulate per-blade rotation over time.

**Architecture:** A new standalone `WindNoiseTexture` component generates a 256x256 two-channel noise texture on startup. `GrassCS.compute` samples this texture in `CSMain`, using R channel for wind strength and G channel as phase offset in a `sin(_Time * speed + phase)` formula, then adds the result to each blade's `rotation` field. The vertex shader (`BezierCruver.shader`) requires no changes since it already reads `blade.rotation`.

**Tech Stack:** Unity 2022.3 LTS, URP 14.0.12, HLSL compute shader

---

## File Structure

| Action | File | Responsibility |
|--------|------|----------------|
| Create | `Assets/Scripts/WindNoiseTexture.cs` | Generate 256x256 RGFloat noise texture with PerlinNoise |
| Modify | `Assets/Scripts/Grass.cs` | Reference WindNoiseTexture, pass texture/params to compute shader |
| Modify | `Assets/Scripts/GrassCS.compute` | Sample noise texture, apply wind-driven rotation |

---

### Task 1: Create WindNoiseTexture component

**Files:**
- Create: `Assets/Scripts/WindNoiseTexture.cs`

- [ ] **Step 1: Write the component**

```csharp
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
```

- [ ] **Step 2: Verify compilation**

Open Unity Editor. Verify no compilation errors appear in the Console after the script is created.

- [ ] **Step 3: Add component to scene**

In the SampleScene, add `WindNoiseTexture` component to the same GameObject that has the `Glass` component. Set `resolution = 256`, `noiseScale = 10`.

- [ ] **Step 4: Commit**

```bash
git add Assets/Scripts/WindNoiseTexture.cs Assets/Scripts/WindNoiseTexture.cs.meta
git commit -m "feat: add WindNoiseTexture component for procedural noise generation"
```

---

### Task 2: Modify Grass.cs to wire up wind noise

**Files:**
- Modify: `Assets/Scripts/Grass.cs`

- [ ] **Step 1: Add wind-related fields and property IDs**

Add the following fields after the existing `densityMap` field (around line 46):

```csharp
[Header("Wind")]
[Range(0f, 2f)]
public float windStrength = 0.3f;

[Range(0.1f, 5f)]
public float windSpeed = 1.5f;

[SerializeField]
private WindNoiseTexture windNoise;
```

Add the following ShaderPropertyIDs to the `static readonly int` block (after `densityAOStrengthID` around line 72):

```csharp
windNoiseID = Shader.PropertyToID("_WindNoise"),
windSpeedID = Shader.PropertyToID("_WindSpeed"),
windStrengthID = Shader.PropertyToID("_WindStrength"),
```

- [ ] **Step 2: Set wind parameters in DispatchComputeShader**

Add the following block inside `DispatchComputeShader()` before the `int threadGroups` line (around line 267):

```csharp
if (windNoise != null && windNoise.NoiseTexture != null)
{
    computeShader.SetTexture(0, windNoiseID, windNoise.NoiseTexture);
}
computeShader.SetFloat(windSpeedID, windSpeed);
computeShader.SetFloat(windStrengthID, windStrength);
```

- [ ] **Step 3: Verify compilation**

Open Unity Editor. Verify no compilation errors.

- [ ] **Step 4: Commit**

```bash
git add Assets/Scripts/Grass.cs
git commit -m "feat: wire wind noise texture and params to compute shader"
```

---

### Task 3: Modify GrassCS.compute to apply wind rotation

**Files:**
- Modify: `Assets/Scripts/GrassCS.compute`

- [ ] **Step 1: Add wind parameters and noise texture**

Add the following after the `_EnableCulling` declaration (around line 38):

```hlsl
Texture2D<float2> _WindNoise;
SamplerState sampler_WindNoise;
float _WindSpeed;
float _WindStrength;
#define TWO_PI 6.28318530718
```

- [ ] **Step 2: Apply wind rotation in CSMain**

In CSMain, replace the line:
```hlsl
float rotation = (rotHash * 2.0 - 1.0) * _RotationJitterStrength;
```

with:
```hlsl
float rotation = (rotHash * 2.0 - 1.0) * _RotationJitterStrength;

float2 noiseUV = (float2)id.xy / _Resolution;
float2 windNoise = _WindNoise.SampleLevel(sampler_WindNoise, noiseUV, 0);
float windAngle = windNoise.r * sin(_Time.y * _WindSpeed + windNoise.g * TWO_PI) * _WindStrength;
rotation += windAngle;
```

- [ ] **Step 3: Verify compilation**

Open Unity Editor. Enter Play mode and visually verify that grass blades have animated rotation that varies across the field. Adjust `windSpeed` and `windStrength` in the Inspector to confirm they work.

- [ ] **Step 4: Commit**

```bash
git add Assets/Scripts/GrassCS.compute
git commit -m "feat: apply wind-driven rotation sampling noise texture in compute shader"
```

---
