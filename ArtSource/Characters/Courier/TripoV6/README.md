# CHR_Courier_TripoV6 - Tripo v6 clay courier, Blender preview pass

Preview/inspection pass only. The model was not remodeled, decimated, remeshed, rigged or retextured.
The existing Blender couriers (LongHead, ShortHead, SimpleBlob) are untouched.

## Source
- Tripo HD v3.1 image-to-model (v3.1-20260211), textured + PBR, standard quality.
- Task 01a2be51-9d17-73da-8c78-7f4a1ba703d4, model 01a2be52-fa93-73b7-85f4-97c9e8ba3092, GLB export 01a2be53-73b3-7e22-b16b-e7876675dfd7.
- Input image: matte clay concept with bigger eyes and a low (negative) canthal tilt.
- courier-tripo-v6.glb sha256 181d0890b6b372872647e8ef297530d369377808d6ab6dea860cbb500a69e665
- Free-plan Tripo output: testing only. Shipping on Steam needs a paid Tripo plan.

## Blender setup
- Blender 5.3.1, script import_tripo_v6.py (run with --rotate-z 270 --eye-z 0.776 --chin-z 0.615).
- The imported GLB faced +X, so it was rotated 270 degrees around Z to face -Y (Blender front; Unity +Z forward on FBX export).
- Centered on X/Y by bounding-box center, soles at Z = 0, uniformly scaled to 1.350 m (soles to top of cap). Transforms applied.
- Textures: 3 x 2048x2048 maps (Color, NormalGL, ORM), packed in CHR_Courier_TripoV6.blend.
- Previews: EEVEE, AgX, dark-gray studio background, 3-point area lighting, 1024x1024, orthographic.

## Measurements (meters)
| Measurement | Value |
|---|---:|
| Triangles | 999,504 |
| Vertices | 516,846 |
| Height (soles to cap) | 1.350 |
| T-pose span (X, fingertip to fingertip) | 1.3186 |
| Depth (Y) | 0.577 |
| Widest X slice below the arms (Z 0.432), includes the hip bag | 0.654 |
| Belly/shorts width on the side without the bag, doubled (about) | 0.587 |
| Width at Z 0.54 (above the bag, roughly symmetric) | 0.561 |
| Eye height above soles (pupil centers, read from front.png) | about 0.776 |
| Chin height (bottom of the face above the collar, read from front.png) | about 0.615 |
| Head with cap, chin to cap top | about 0.735 (about 54% of height) |

Width slices every 5% of height are in stats.json / stats.txt.
