# CHR_01 courier

Unrigged look-approval source in Blender 5.3.1. The saved pose faces -Y with Z up, arms extended, soles on the ground and all seven origins at (0, 0, 0). The hidden image empty contains the packed original drawing.

## Scale

V4 restores the stout body, round loaf head, limbs, outfit and eyes from 3515dc5. The nose and its tint are gone. A small horizontal oval with a shallow rolled edge sits on the lower face as part of Body. The white baseball cap from 706a1c1 retains its six panel seams, button, band and curved visor. The button aligns with the old crown height.

Measurements from the saved T-pose in Blender axes follow.

| T-pose measurement | Meters |
|---|---:|
| Full X × Y × Z bounds including fingertips and visor | 1.710023 × 0.917159 × 1.350000 |
| Polo at widest belly ring, excluding arms and satchel | 0.961963 |
| Belly width using the v2 builder estimate (twice the maximum absolute X) | 0.962411 |
| Mouth width ? height (X ? Z) | 0.111693 ? 0.052071 |
| Mean eye center above soles | 0.834225 |
| Viewer-left / viewer-right eye centers | 0.838564 / 0.829885 |

The torso alone exceeds the earlier 0.78 m player width. Review camera and collider fit before gameplay integration.

## Geometry

| SK_Char_Courier_ suffix | Triangles |
|---|---:|
| Body | 5,044 |
| Eyes | 1,768 |
| Shirt | 3,158 |
| Shorts | 768 |
| Cap | 3,396 |
| Bag | 4,384 |
| Shoes | 2,856 |
| **Total** | **21,374** |

Mostly quad rings with separate fitted pieces and hidden overlaps at clothing and limb joins. Test deformation and refine joint weights during rigging. Portrait and Reach are presentation selection groups. One shared UV atlas across all meshes passed Blender's UV overlap check. No textures were baked.

## Materials and previews

Warm cream skin uses subtle subsurface scattering and a Warmth attribute for cheek tint only. Glossy eyes have small highlight meshes and a leftward gaze. Crossed procedural waves drive the white cloth and coarser mustard canvas bump. Fine noise and lower roughness distinguish the leather satchel, strap and shoes. Stitching is geometry. Bake procedural surfaces before export to URP.

Cycles renders five 1120 × 1120 PNGs using Standard at -1.08 EV with warm key, cool fill and rim. Front, ThreeQuarter, Side and Back show the saved pose. After saving, the builder rotates the head, lowers the arms with blended shoulder rotations, turns the wrists and bends the forearms forward in memory for Hero. The dark floor and studio lights are render-only.

## Rebuild

Run from this directory in PowerShell. This replaces the source and the five current previews. Previews/Draft stays untouched.

```powershell
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py
```
