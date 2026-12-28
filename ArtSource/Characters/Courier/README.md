# CHR_01 courier v8 SimpleBlob

SimpleBlob is the default unrigged T-pose. The broad egg-shaped polo, stubby legs and smaller head follow the supplied Tripo v2 proportions. The cap, pointed collar, mitten hands and left satchel use plain matte color blocks. The face has half-lidded eyes and a tiny oval mouth. Hero alone relaxes the arms, refits the strap and tilts the head.

## Saved SimpleBlob measurements

Measured in Blender 5.3.1 from SK_Char_Courier_SimpleBlob.blend in meters. All origins are at the soles, Z up, facing -Y. The three height bands divide at the hem and chin so the concealed collar tuck counts only once.

| Measurement | Value |
|---|---:|
| Soles to cap | 1.350 |
| Chin to cap | 0.460 (34.07%) |
| Head width without cap | 0.440 |
| Torso from hem to chin (Z 0.310 to 0.890) | 0.580 (42.96%) |
| Full polo from hem to hidden neckline | 0.597 |
| Belly width x depth excluding sleeves | 0.812 x 0.766 |
| Soles to shirt hem | 0.310 (22.96%) |
| Eye height above soles (midpoint of white Z bounds) | 1.0708 |
| Mouth width x height (X x Z) | 0.0500 x 0.0133 |
| T-pose bounds (X x Y x Z) | 1.508 x 0.84361 x 1.350 |

| Object suffix | Triangles |
|---|---:|
| Body | 3,536 |
| Eyes | 1,136 |
| Brows | 568 |
| Cap | 1,032 |
| Shirt | 2,236 |
| Shorts | 948 |
| Shoes | 760 |
| Bag | 1,996 |
| **Total** | **12,212** |

Blender Select Overlap across all eight meshes in the shared UV atlas selected zero faces.

# CHR_01 courier v7

Both couriers use the same round belly, taller polo, deeper shorts and chunky calves. The shoulders and sleeves sit higher, with the v6 five-finger hands. The stitched strap follows the shoulder and wraps around the side to the satchel. Each head, face and cap scales as a unit. ShortHead keeps the wide v5 face and rounded crown. LongHead keeps the taller v6 face, weary brows, jaw tint and flatter cap.

## Saved T-pose measurements

Blender 5.3.1, meters, facing -Y with Z up. All mesh origins are at (0, 0, 0). Body height runs from the soles to the highest vertex of the two front collar panels. The chin extends slightly inside the collar. Eye height averages both sclera centers and eye size includes the portion under the lids. Belly width uses the widest horizontal polo ring.

| Measurement | ShortHead | LongHead |
|---|---:|---:|
| Total height including cap button | 1.350000 | 1.350000 |
| Sole Z | 0 | 0 |
| Body height and share | 0.713593 (52.86%) | 0.713593 (52.86%) |
| Earlier body height and share | v5 0.620516 (45.96%) | v6 0.542951 (40.22%) |
| Chin Z | 0.689328 | 0.689471 |
| Head height excluding cap | 0.549075 | 0.628769 |
| Head width | 0.787957 | 0.595137 |
| Head height / width | 0.697 | 1.057 |
| Belly width | 0.961031 | 0.961031 |
| Eye height above soles | 0.887362 | 1.006088 |
| Eye width x height (X x Z) | 0.250429 x 0.169182 | 0.173487 x 0.118082 |
| Mouth width x height (X x Z) | 0.051231 x 0.024521 | 0.046031 x 0.022259 |
| T-pose bounds (X x Y x Z) | 1.738918 x 0.822669 x 1.350000 | 1.738918 x 0.747421 x 1.350000 |

| Triangles by object suffix | ShortHead | LongHead |
|---|---:|---:|
| Body | 5,044 | 5,300 |
| Eyes | 2,400 | 2,120 |
| Brows | absent | 280 |
| Cap | 3,396 | 3,108 |
| Shirt | 3,158 | 3,158 |
| Shorts | 768 | 768 |
| Shoes | 2,856 | 2,856 |
| Bag | 4,512 | 4,512 |
| **Total** | **22,134** | **22,102** |

Each variant has one shared UV atlas. Blender selected zero overlapping faces on both. These are unrigged look models with concealed joins inside clothing. Portrait and Reach groups drive the preview pose. Bake procedural materials before URP export and check the 0.78 m gameplay collider against the wider belly.

## Rebuild

Run from this directory in PowerShell.

~~~powershell
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py -- --variant SimpleBlob
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py -- --variant LongHead
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' -b -t 6 -P .\build_courier.py -- --variant ShortHead
~~~

Omitting --variant builds SimpleBlob. Each build saves SK_Char_Courier_<variant>.blend and renders five 1120 x 1120 views in Previews/Refined_V8/ for SimpleBlob or Previews/Refined_<variant>/ for v7 using Cycles at 16 samples, Standard, -1.08 EV. Hero lowers the arms and tilts the head after saving. SimpleBlob also refreshes SK_Char_Courier.blend, Previews/ and Previews/Refined/. Append --draft after the variant for three quick views in Previews/Draft_V8/ or Previews/Draft_<variant>/ without saving the model or changing Previews/Draft/.
