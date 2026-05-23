# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Unity 2022.3 LTS project (URP 14.0.12) exploring GPU-driven rendering techniques. Built from the URP blank template.

## Build & Run

Open the project in Unity 2022.3 LTS. There are no CLI build commands — all building and testing happens inside the Unity Editor. The test framework package (`com.unity.test-framework`) is installed but no tests exist yet.

## Architecture: GPU-Driven Grass Rendering

The core feature is a GPU-instanced grass system using `DrawMeshInstancedIndirect`. The pipeline has three stages:

1. **Mesh Generation** (`GrassBladeMesh.BuildMesh`) — Procedurally creates a single grass blade mesh (segmented triangle strip with taper). Colors encode vertex metadata: R channel = height parameter `t`, G channel = left/right side.

2. **Position Scattering** (`GlassCS.compute` + `Glass` C#) — A compute shader writes blade positions into an `AppendStructuredBuffer<GrassBlade>` on a grid. Uses `HashFloat2` for pseudo-random jitter offsets. The C# side dispatches the compute shader each frame and copies the append-buffer count into an indirect args buffer via `ComputeBuffer.CopyCount`.

3. **Instanced Rendering** (`BezierCruver.shader` + `Graphics.DrawMeshInstancedIndirect`) — The vertex shader reads per-instance blade positions from `_GrassBlades` structured buffer. It reconstructs each vertex's world position using bezier curve math (for bending/tilt), then applies PBR lighting in the fragment shader with double-sided normal handling.

### Key Files

| File | Role |
|------|------|
| `Assets/Scripts/RenderGlass.cs` | Entry point — orchestrates buffer management, compute dispatch, and indirect draw calls |
| `Assets/Scripts/GrassBladeMesh.cs` | Procedural grass blade mesh factory |
| `Assets/Scripts/Computer Shaders/GlassCS.compute` | GPU scatter of blade positions with hash-based jitter |
| `Assets/BerzierCurver/BezierCurver.hlsl` | HLSL bezier curve library (`BezierEvaluate`, `BezierTangent`, `GrassBezierPosition`) |
| `Assets/BerzierCurver/BezierCruver.shader` | URP grass shader — vertex displacement via bezier curves, PBR shading |
| `Assets/BerzierCurver/BezierCurver.cs` | C# bezier utility with editor Gizmo preview |

### Buffer Lifecycle Pattern

`RenderGlass.cs` uses a cached-params pattern to detect when parameters change and only rebuilds expensive resources (mesh, compute buffers) on actual changes. `segments`/`tipSharpness` trigger mesh rebuild; `resolution` triggers buffer rebuild. Parameters are synced to the material every frame regardless.

### Shader Property Names

The shader's `_TipJitterStrength` property has a typo in the HLSL variable name (`_TipJitterStength` vs `_TipJitterStrength`). The C# script also has `grassSapcing` (missing 'a') in variable names — these are intentional and must stay consistent.
