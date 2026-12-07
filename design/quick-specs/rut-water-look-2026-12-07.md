# Quick Design Spec: Water in the ruts looks like muddy slurry, not a black strip

**Type**: Tweak
**System**: Deforming mud (`MudField`), its water material (`M_MudWater`)
**GDD Reference**: `design/game-brief.md` (no GDD at workflow minimal); `design/quick-specs/mud-bearing-2026-12-07.md`
**Date**: 2026-12-07

## Change Summary

Play test of 2026-12-07: "the trails which left behind mud, the smooth black piece, that doesn't look good, make it more
muddish. find a way to make it look better, not just flat".

## Why it looked like that

A mud field shows its water wherever a rut is cut deeper than `WaterDepth` (0.13 m in the world). It is one flat quad
under the whole field, and its material `M_MudWater` was:
- almost black (0.05, 0.043, 0.035);
- no texture and no normal map;
- smoothness 0.93.

So every rut showed a flat black mirror with hard straight edges, and a white line where it caught the sky. Since mud
bears a tyre at 0.1–0.2 m, nearly every rut is deep enough to show it. The rut bottoms were also pressed nearly
smooth: the clods there were cut to 30 %, so nothing broke the water's surface.

## New Rules

1. **Slurry, not water.** `M_MudWater` is the bog mud under a wet film:
   - **Base:** the bog mud's own photo colour and normal maps at the same scale as the mud around it, tinted
     `SlurryTint`.
   - **Surface:** smoothness `SlurrySmoothness`, normal strength `SlurryNormal`.
   - **On top:** HDRP clear coat `SlurryCoat`, a glossy liquid film.

   The puddle reads as wet mud carrying the ground's own pattern, glossy without being a mirror.
2. **Lumps in the ruts.** Under a tyre the clods are pressed to `TreadClods` (was 0.3) of their full height, so a cut rut
   keeps torn lumps that stand through shallow water and break up its edge.
3. **One place sets the look.** The editor tool `MudLook` sets the material (menu Breaker ▸ Mud ▸ Mud water look, or
   batch `Breaker.EditorTools.MudLook.Apply`). The world builder uses it too, so a rebuilt world keeps the look.

## Tuning Knobs

| Knob | Where | Default | Range | Why |
|---|---|---|---|---|
| `SlurryTint` | `MudLook` | (0.40, 0.34, 0.27) | 0.25–0.6 | Darker and warmer than the dry mud's 0.62/0.56/0.50: wet mud darkens |
| `SlurrySmoothness` | `MudLook` | 0.35 | 0.2–0.6 | The mud under the film |
| `SlurryNormal` | `MudLook` | 0.6 | 0.2–1.2 | The liquid softens the mud's relief |
| `SlurryCoat` | `MudLook` | 1 | 0–1 | The glossy film on top |
| `TreadClods` | `MudField` | 0.5 | 0.2–1 | How rough a cut rut stays |

## Acceptance Criteria

- [ ] Behind a truck, the water in the ruts is brown mud with the ground's pattern and a gloss. It is not a black
      strip and not a white line.
- [ ] Clods stand through the water in places along a rut.
- [ ] Mud fields with no rut cut look as before; frame rate unchanged (one material, already drawn).
