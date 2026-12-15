# 星穹圣坛 · 实时资产转换

游戏直接加载原生场景 res://asset/Environment/AstralSanctum/AstralSanctum.tscn，不需要安装 Blender。建模源文件修改后才需要重新转换。

在项目根目录执行，以下命令中的 blender / godot 是对应可执行文件。临时目录用于中转 GLB 和未压缩 HDR 文件，不要设在项目内。

```powershell
$stage = Join-Path $env:TEMP 'sanctum-godot-stage'
blender -b asset/Environment/AstralSanctum/AstralSanctum.blend --python-exit-code 8 -P tools/astral_sanctum/export_blender.py -- $stage
blender -b asset/Environment/AstralSanctum/AstralSanctum.blend --python-exit-code 8 -P tools/astral_sanctum/bake_court_radiance.py -- $stage
blender -b asset/Environment/AstralSanctum/AstralSanctum.blend --python-exit-code 8 -P tools/astral_sanctum/bake_court_floor.py -- $stage
godot --headless --path . --script tools/astral_sanctum/pack_native.gd -- $stage
godot --path . --windowed --resolution 1560x1000 --script tools/astral_sanctum/capture.gd -- (Join-Path $stage 'Godot.png')
```

石材、光束、云和水面在 Realtime/Materials 下编辑。地面接收面独用可见层 2；反射相机只排除这一层。雾团在运行时是分层透明片，不是 Cycles 的体积材质。

Static architecture stores contact visibility in COLOR_0.r. The HDR court panorama supplies ambient and specular lighting, while firmament handles the visible sky. The floor uses Cycles indirect lighting in court coordinates. The key projector, deep spotlights, and their direct illumination render in Godot. The reflection camera captures linear radiance for the main camera to tonemap.

CourtMarble.gdshader shades the five ivory slab variants; Mirror00..04 are stable import slots. The static diffuse bake covers Blender X from -42 to 42 and Y from -26 to 66. After rebaking just the floor illumination, pass `--floor-light-only` to `pack_native.gd` to replace its texture without repacking the meshes.

After changing only material colors, rebake court radiance and floor illumination, then pass `--court-lighting-only` to `pack_native.gd` to refresh both textures.

SacredMarble.gdshader uses solid colors with box-projected stone relief on the arches, columns, altar and loose stone. The Blender materials pack the same image. Its red channel is masonry height, its green channel is fine grain for the polished slabs, and its blue channel raises roughness inside pits. The floor's live planar reflection stays smooth.

Motion Strength defaults to 1 in the stage and battle and controls the stone drift, beam pulses, and eclipse currents. Editor animation updates render instances only; it does not enable planar reflections or write animated poses into the scene.

For masonry or layout revisions, pass `--reuse-sky-atlases` to both `export_blender.py` and `pack_native.gd` to keep the existing sky and planet maps while replacing geometry and court radiance.
For changes to the Blender eclipse material, use `--reuse-firmament` on both commands to rebake the planet and keep the sky map.

The battle and standalone runtime cameras use their own color-managed Cycles renders for the static scenery. Godot projects each image onto the original geometry, so moving objects and fighters still respect scene depth. The floor combines baked reflections of the masonry with a transparent planar capture of render layer 3, which contains moving scenery, light shafts and battle portraits. Only the marble slabs sample that capture. Editor inspection retains the native materials.

Battle.tscn uses `Realtime/battle_plate_cinema.res` at 2112 × 1375. It includes the distant city, grazing sun, eclipse fill, airborne dust and marble reflections from StageCamera. Moving scenery and actors render live. The pinnacles, altar meridian, sockets and crystal pendants belong to `ChoirCity.res`, not the moving `EclipseDial`. Rebuild from the project root using the stage directory above. Add `--study` to the Blender command for a low-sample preview instead of a production bake.

```powershell
godot --headless --path . --script tools/astral_sanctum/build_celestial_city.gd
godot --headless --path . --script tools/astral_sanctum/build_celestial_city.gd -- --export-city (Join-Path $stage 'ChoirCity.glb')
blender -b asset/Environment/AstralSanctum/AstralSanctum.blend --python-exit-code 8 -P tools/astral_sanctum/bake_battle_plate.py -- $stage --cinematic
godot --headless --path . --script tools/astral_sanctum/pack_native.gd -- $stage --cinema-plate-only
```

After replacing `SanctumGeometry.scn`, regenerate the battle-only depth mesh with `godot --headless --path . --script tools/astral_sanctum/build_battle_masonry.gd`. The tool batches static Nave, Cloisters and Orrery geometry in model coordinates. It preserves depth, but discards the material slots and vertex attributes already baked into the plate. The live beam, reflecting floor and city remain separate. Clear `battle_masonry` on the battle instance to compare against the unbatched geometry. The editor, standalone camera and non-cinematic plates do not use this batch.

### 动漫版战斗背景

`Battle.tscn` 的 `bg/SanctumViewport/AstralSanctum` 默认使用 `Realtime/battle_plate_anime.res`。在检查器中将 `Cycles Plate` 换回 `Realtime/battle_plate_cinema.res` 即可恢复电影版；两版均保留 `Baked City Lighting` 和 `Battle Masonry`。浮石与星球的分色由打包时写入底图的 `cel_shaded` 标记控制。运行战斗查看效果，编辑器自由视角仍使用模型原材质。

电影版底图或模型更新后，先按上面的步骤打包电影版，再执行以下命令。第一步需要有图形设备的 Godot，第二步使用 NumPy、OpenCV 和 Pillow。只改配色可复用同一机位的参考图，跳过第一步。

```powershell
godot --path . --script tools/astral_sanctum/capture_anime_guides.gd -- $stage
python tools/astral_sanctum/paint_anime_plate.py $stage
godot --headless --path . --script tools/astral_sanctum/pack_native.gd -- $stage --anime-plate-only
```

The older painted finish uses `battle_plate_painted.res` with `baked_city_lighting = false` and `plate_reflection_strength = 0.36`. The standalone scene keeps its own plate. The two principal piers use the intact aisle column profile, scaled to their original arch bearings; neither pair has finials. The frontal pair has no external buttresses or additional platform.

断柱使用同一套八角柱脚和内嵌竖槽。`ruined_piers.py` 对主殿四根断柱分别指定斜面方向和侧面缺损（长条剥落、对侧缺角、正面断槽、上下错层），侧廊、远景的断柱也使用这套切割；同名柱子重建时保持相同断口。第二跨不再附加旧扶壁。改动断口后需要同时重导几何、烘焙两套机位底图和地面光照，再重新生成战斗绘制层。

A battle bake also writes `front_pier_matte.png` and `pier_shadow.npz` in the staging directory. `python tools/astral_sanctum/paint_battle_plate.py <stage>` (NumPy, OpenCV and Pillow) uses those guides to apply the existing side light and matte floor to the new geometry. Pack the result with `pack_native.gd -- <stage> --painted-plate-only`. `--paint-guides-only` on the Blender battle bake refreshes the guides without re-rendering the clean plate.

Run `bake_battle_plate.py` on AstralSanctum.blend after changing the static scene or either camera. The default bake reads Battle.tscn. Pass `--standalone` to read HeroCamera from AstralSanctum.tscn and render extra vertical coverage for window resizing. Pack the corresponding render using `--battle-plate-only` or `--standalone-plate-only`.

`bake_stage_fields.py` (NumPy + Pillow) rebuilds the linear cloud and marble PNG lookups in `Realtime/Fields/`. Pass `--stone-relief-only` to rebuild just the marble PNG. Then run `godot --headless --path . --script tools/astral_sanctum/pack_native.gd -- --stone-relief-only` to pack its mipmapped game texture. The cloud atlas stores a periodic volume as 12 × 8 slices with one-pixel gutters. Sample both lookups as linear data. `Reflection FPS` on the battle instance limits only its planar mirror (0 = full rate), not input, UI, actors or the main camera.
