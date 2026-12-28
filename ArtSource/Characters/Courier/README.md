# CHR_01 courier

Unrigged look-approval source in Blender 5.3.1. The saved pose faces -Y with Z up, arms extended, soles on the ground and all eight origins at (0, 0, 0). The hidden image empty contains the packed original drawing.

## Scale

V6 lengthens the skull by 27.2% and narrows it by 16.1% from 4501967. The higher, smaller eyes leave longer cheeks and a defined jaw. Weary brows, heavy lids, a leftward glance and a cool stubble tint give the noseless face a tired expression. The fitted six-panel cap has a flatter crown. Shorter torso and legs preserve the overall height. Squarer shoulders, closer fingers and clearer workwear creases retain the stout silhouette.

Measurements use the saved T-pose in Blender axes. Eye sizes use the white meshes before lid occlusion.

| T-pose measurement | Value in meters unless noted |
|---|---:|
| Total height including button | 1.350000 |
| Full X x Y x Z bounds including fingertips and visor | 1.738918 x 0.897328 x 1.350000 |
| Widest horizontal polo belly ring | 0.961031 |
| Polo overall X span excluding sleeves and bag | 0.964683 |
| Head height from chin to skull, excluding cap | 0.778366 |
| Head width | 0.736732 |
| Head height / width (unitless) | 1.056512 |
| Mouth width x height (X x Z) | 0.056983 x 0.027554 |
| Mean eye center above soles | 0.924264 |
| Viewer-left / viewer-right eye centers | 0.927627 / 0.920901 |
| Eye width x height | 0.214764 x 0.146175 |

The torso alone exceeds the earlier 0.78 m player width. Review camera and collider fit before gameplay integration.

## Geometry

| SK_Char_Courier_ suffix | Triangles |
|---|---:|
| Body | 5,300 |
| Eyes | 2,120 |
| Brows | 280 |
| Shirt | 3,158 |
| Shorts | 768 |
| Cap | 3,108 |
| Bag | 4,384 |
| Shoes | 2,856 |
| **Total** | **21,974** |

Mostly quad rings with separate fitted pieces and hidden overlaps at clothing and limb joins. Test deformation and refine joint weights during rigging. Portrait and Reach are presentation selection groups. One shared UV atlas across all meshes passed Blender's UV overlap check. No textures were baked.

## Materials and previews

Matte warm tan skin has fine grain, faint under-eye shading and no cheek blush. Off-white work cloth, deeper mustard canvas, soft folds and faint wear at the hems and shoes give the uniform a lived-in look. The satchel, strap and shoes share a procedural leather grain. Stitching is geometry. Bake procedural surfaces before export to URP.

Cycles renders five 1120 × 1120 PNGs using Standard at -1.08 EV with warm key, cool fill and rim. Front, ThreeQuarter, Side and Back show the saved pose. After saving, the builder rotates the head, lowers the arms with blended shoulder rotations, turns the wrists and bends the forearms forward in memory for Hero. Hero uses a warmer side key, reduced fill and stronger blue rim for deeper shadows. The dark floor and studio lights are render-only.

## Rebuild

Run from this directory in PowerShell. This replaces the source and the five current previews. Previews/Draft stays untouched.

```powershell
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py
```
