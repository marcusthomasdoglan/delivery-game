# CHR_01 courier

Unrigged look-approval source in Blender 5.3.1. The saved pose faces -Y with Z up, arms extended, soles on the ground and all seven origins at (0, 0, 0). The hidden image empty contains the packed original drawing.

## Scale

V5 keeps the stout 3515dc5 silhouette, round head and smooth, noseless face. The centered, rolled oval mouth is about half its previous width and height. The v3 baseball cap sits about 19 mm lower at the band while the top button stays at the original height. Heavier upper lids, smaller highlights and a leftward glance give the courier a tired, deadpan adult expression.

Measurements from the saved T-pose in Blender axes follow.

| T-pose measurement | Meters |
|---|---:|
| Full X × Y × Z bounds including fingertips and visor | 1.710023 × 0.917159 × 1.350000 |
| Polo at widest belly ring, excluding arms and satchel | 0.962159 |
| Belly width using the v2 builder estimate (twice the maximum absolute X) | 0.963502 |
| Mouth width x height (X x Z) | 0.057116 x 0.027337 |
| Mean eye center above soles | 0.834225 |
| Viewer-left / viewer-right eye centers | 0.838564 / 0.829885 |

The torso alone exceeds the earlier 0.78 m player width. Review camera and collider fit before gameplay integration.

## Geometry

| SK_Char_Courier_ suffix | Triangles |
|---|---:|
| Body | 5,044 |
| Eyes | 2,400 |
| Shirt | 3,158 |
| Shorts | 768 |
| Cap | 3,396 |
| Bag | 4,384 |
| Shoes | 2,856 |
| **Total** | **22,006** |

Mostly quad rings with separate fitted pieces and hidden overlaps at clothing and limb joins. Test deformation and refine joint weights during rigging. Portrait and Reach are presentation selection groups. One shared UV atlas across all meshes passed Blender's UV overlap check. No textures were baked.

## Materials and previews

Matte warm tan skin has fine grain, faint under-eye shading and no cheek blush. Off-white work cloth, deeper mustard canvas, soft folds and faint wear at the hems and shoes give the uniform a lived-in look. The satchel, strap and shoes share a procedural leather grain. Stitching is geometry. Bake procedural surfaces before export to URP.

Cycles renders five 1120 × 1120 PNGs using Standard at -1.08 EV with warm key, cool fill and rim. Front, ThreeQuarter, Side and Back show the saved pose. After saving, the builder rotates the head, lowers the arms with blended shoulder rotations, turns the wrists and bends the forearms forward in memory for Hero. Hero uses a warmer side key, reduced fill and stronger blue rim for deeper shadows. The dark floor and studio lights are render-only.

## Rebuild

Run from this directory in PowerShell. This replaces the source and the five current previews. Previews/Draft stays untouched.

```powershell
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py
```
