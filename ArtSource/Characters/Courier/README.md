# CHR_01 courier

Unrigged look-approval source in Blender 5.3.1. The saved pose faces -Y with Z up, arms extended, soles on the ground and all seven origins at (0, 0, 0). The hidden image empty contains the packed original drawing.

## Scale

The head, eyes, nose and cap were enlarged together by 2.34 across, 1.85 in depth and 2 vertically before fitting the chin into the shoulders and uniformly normalizing the character to 1.35 m. The barrel torso, hips and stance are wider, with thick short limbs, curved fingers, a two-point collar, a short button placket and a curved visor.

| T-pose measurement | Meters |
|---|---:|
| Full X × Y × Z bounds including fingertips and visor | 1.710023 × 0.860786 × 1.350000 |
| Polo at widest belly ring, excluding arms and satchel | 0.962411 |
| Mean eye center above soles | 0.834225 |
| Viewer-left / viewer-right eye centers | 0.838564 / 0.829885 |

The torso alone exceeds the earlier 0.78 m player width. Review camera and collider fit before gameplay integration.

## Geometry

| SK_Char_Courier_ suffix | Triangles |
|---|---:|
| Body | 5,164 |
| Eyes | 1,768 |
| Shirt | 3,158 |
| Shorts | 768 |
| Cap | 2,420 |
| Bag | 4,384 |
| Shoes | 2,856 |
| **Total** | **20,518** |

Mostly quad rings with separate fitted pieces and hidden overlaps at clothing and limb joins. Test deformation and refine joint weights during rigging. Portrait and Reach are presentation selection groups. One shared UV atlas across all meshes passed Blender's UV overlap check. No textures were baked.

## Materials and previews

Warm cream skin uses subtle subsurface scattering and a Warmth attribute for cheek and nose tint. Glossy eyes have small highlight meshes and a leftward gaze. Crossed procedural waves drive the white cloth and coarser mustard canvas bump. Fine noise and lower roughness distinguish the leather satchel, strap and shoes. Stitching is geometry. Bake procedural surfaces before export to URP.

Cycles renders five 1120 × 1120 PNGs using Standard at -1.08 EV with warm key, cool fill and rim. Front, ThreeQuarter, Side and Back show the saved pose. After saving, the builder rotates the head, lowers the arms with blended shoulder rotations, turns the wrists and bends the forearms forward in memory for Hero. The dark floor and studio lights are render-only.

## Rebuild

Run from this directory in PowerShell. This replaces the source and the five current previews. Previews/Draft stays untouched.

```powershell
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py
```
