# CHR_01 courier

Unrigged look-approval T-pose facing -Y, Z up. The soles and mesh origins are at ground level. The packed drawing is a hidden image empty. Toggle its eye in the Outliner to compare in front view.

Overall span × depth × height is 1.787 × 0.670 × 1.350 m. Belly width is 0.752 m. Eye centers are approximately 1.00 m above ground.

| Mesh | Triangles |
|---|---:|
| SK_Char_Courier_Body | 5584 |
| SK_Char_Courier_Eyes | 1464 |
| SK_Char_Courier_Shirt | 2297 |
| SK_Char_Courier_Shorts | 2688 |
| SK_Char_Courier_Cap | 2096 |
| SK_Char_Courier_Bag | 2368 |
| SK_Char_Courier_Shoes | 2016 |
| Total | 18513 |

Run from this folder in PowerShell with Blender 5.3.1. This overwrites the blend and four 1120 px previews. Keep Reference/courier-drawing.png in place for rebuilds.

~~~powershell
& "C:\Users\Le charlatant\Desktop\Steam\steamapps\common\Blender\blender.exe" --background --factory-startup --python-exit-code 1 --python build_courier.py
~~~

The shared UV atlas passed Blender's overlap check. The pose is more symmetrical than the sketch. Clothing, wrists and face use separate shells with hidden overlaps. The strap has a small raised edge at the shoulder. Check these contacts and joint deformation before animation.
