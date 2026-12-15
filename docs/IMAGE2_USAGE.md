# 项目生图指南：Okinto Image 2.5

指定使用 ComfyUI / Krea 2 时，按 [Comfy Cloud API 卡面批处理](COMFY_API.md) 直接调用专用部署，无需操作浏览器。该批次的 Kasiya 使用已确认的 B 版 `asset/PlayerCharater/Kasiya/kasiya.png`。

## 默认入口

从项目根目录用 PowerShell 7 运行 [tools/openai_image_generate.ps1](../tools/openai_image_generate.ps1)。本页指的是项目配置的第三方服务，模型名以服务端提供的 ID 为准。

- Base URL：`https://api.okinto.com/v1`。默认模型：`gpt-image-2.5`。需要复现旧任务时显式传 `-Model gpt-image-2`。
- 带参考图：`POST /v1/images/edits`。脚本会实际上传 `-ReferenceImage` 指定的文件，单图字段为 `image`，多图为 `image[]`。
- 不带参考图：`POST /v1/images/generations`。仅适合无角色身份要求的图。
- 参考图会上传至 Okinto，仅使用允许发送的素材。不要把项目路径当作提示词里的图片附件。ComfyUI 工作流是独立入口，按对应章节运行。

## 配置与试跑

在当前 PowerShell 会话中输入 **Okinto** 的密钥，不要使用其他服务的密钥。脚本优先读取进程变量 `OPENAI_API_KEY`，再读取 `-EnvFile`（默认 `C:\tmp\openai.env` 中的同名变量），最后读取 `-KeyFile`（默认 `C:\tmp\key.txt`）。密钥文件只放仓库外。不要把密钥写进文档、脚本、命令参数或提交记录。

```powershell
$job = @{
    ReferenceImage = @('asset/UI/CharacterSelect/EchoHero.png', 'asset/PlayerCharater/Echo/EchoPortrait.png')
    Prompt = 'Edit image 1. Keep its delicate pencil lines, pale watercolor on white and waist-up crop. Image 2 alone defines the new character design: long white hair, purple eyes, black and violet gown with draped sleeves and an angular dark hair ornament. Leave clear space above the ornament. No text or UI.'
    Size = '1536x1024'
    Quality = 'high'
    OutputFormat = 'png'
    OutputName = 'Echo_Select'
}
# 不读密钥、不联网、不计费。检查模型、端点、尺寸、参考图路径。
& ./tools/openai_image_generate.ps1 @job -DryRun
```

确认参数及费用后，在同一终端运行下段。默认候选图输出到 `asset/generated/openai/`，文件名含时间戳。需要明确指定单张新文件时加 `-OutputPath`，不要指向已有正式图。

即使只请求一张，服务也可能返回多张结果，甚至包含参考图。`-OutputPath` 只在返回单张时生效；返回多张时按 `-OutputDir` 保存带编号的文件。先核对脚本结果中的 `savedFiles` 和图片内容，避免因预期位置没有文件而重复提交。

```powershell
$previousKey = $env:OPENAI_API_KEY
try {
    $env:OPENAI_API_KEY = Read-Host 'Okinto API key' -MaskInput
    if ([string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY)) { throw '未输入密钥' }
    & ./tools/openai_image_generate.ps1 @job
} finally {
    $env:OPENAI_API_KEY = $previousKey
    Remove-Variable previousKey
}
```

遇到 401/403 时检查密钥归属和模型权限。若模型不可用，先核对该账户的 `GET /v1/models`，不要自行换模型。超时后先核对服务端任务或账单，避免重复扣费。

## 选人页插画

不要用 `{角色}Portrait.png` 规则推断现行立绘。先查看下表文件和战斗场景中实际显示的贴图，避免把旧头像、地图图标或 Spine 拆件当作身份参考。以下路径相对于 `asset/PlayerCharater/`。

| 角色 | 现行身份图 | 核对特征 |
| --- | --- | --- |
| Echo | `Echo/EchoPortrait.png` | 白发紫瞳、暗色尖形发饰、黑紫礼服和垂袖 |
| Kasiya | `Kasiya/kasiya.png` | 银白长发、金瞳、白裙、黑色束腰、红色腰带；不是黑肩甲和红胸宝石版 |
| Mariya | `Mariya/Mariya.png` | 浅薄荷绿长发、青绿冠饰、白绿分层裙装、垂袖、青绿宝珠法杖；不是蓝发白色吊带裙版 |
| Nightingale | `Nightingale/NightingalePortrait.png` | 金棕双马尾、黑发结、红瞳、黑裙和红缎带 |

1. 使用两张参考图：图 1 是 `asset/UI/CharacterSelect/{角色}Hero.png` 原选人插画，只参考细线、淡彩、纸感和构图；图 2 是上表现行立绘或保留完整头饰和腰部的上半身裁切。以图 2 为人物及服装的唯一依据，明确排除图 1 中已废弃的设计。
2. 每人单独生成 `1536x1024` 横向白纸底半身像。脸靠近水平中心，眼睛约在上方三分之一处。头饰上方留白，腰带不被截断。不要绿幕、硬阴影、强饱和度、立体塑料质感或画面内 UI。
3. 对照身份图检查发色、衣装、配件，再检查原尺寸和名单头像的构图。保留原稿，不覆盖战斗立绘、Spine 图集或画风参考。用纸白蒙版分离背景，保留白发、浅色布料和轮廓内的高光，在深色底检查边缘。透明成图保存到 `asset/UI/CharacterSelect/{角色}Select.png`，大图和缩略图共用。

夜莺：`NightingaleHero.png` 只截取头部作表情和画风参考，不沿用旧图的上身结构。以 `NightingalePortrait.png` 核对服装，重绘时让肩线、胸廓、黑色挂颈裙和红缎带的透视一致。

示例：

```powershell
$job.ReferenceImage = @('asset/UI/CharacterSelect/MariyaHero.png', 'asset/PlayerCharater/Mariya/Mariya.png')
$job.Prompt = 'Edit image 1. Keep its airy watercolor, fine pencil lines, paper grain and waist-up framing on white. Use ONLY image 2 for the new character design: pale mint hair, teal diadem, layered white and deep teal dress, draped sleeves and teal orb staff. No blue hair or sundress. No text or UI.'
$job.OutputName = 'Mariya_Select'
& ./tools/openai_image_generate.ps1 @job -DryRun
```

## 给 Codex 的简短说明

```text
遵循 docs/IMAGE2_USAGE.md，使用项目脚本和 Okinto gpt-image-2.5。先看当前项目立绘，实际传入 -ReferenceImage，核对候选图后再接入项目；不要记录密钥。
```

## 纯文本生成图片

> 注意：角色、敌人、Boss 立绘禁止只用纯文本裸生成。必须先查看项目内已有角色/敌人参考图，再上传参考图并在提示词里明确说明参考图用途，否则画风、服饰和元素很容易跑偏。

适合纯文本生成的场景：

- 无角色身份的通用技能特效、UI 背景、抽象 VFX。
- 无色卡图或只需要项目卡图风格参考的概念图。

项目资产输出流程：

1. 通过项目脚本生成候选图。
2. 在本地查看输出文件，检查尺寸、画风和构图。
3. 复制到项目目标路径，例如 `asset/CardPicture/Colorless/SomeSkill.jpg`。
4. 必要时本地缩放/裁剪到项目常用卡图规格 `980x700`。
5. 确认 Godot 可加载的正式图已经落在项目目录内。

## 参考图生成/编辑

先查看本地图片，用 `-ReferenceImage` 传入图片路径，并在提示词中标注每张图的用途。多图时在 PowerShell 里传入路径数组。

```text
先查看：asset/PlayerCharater/Kasiya/kasiya.png
再生成：asset/CardPicture/Kasiya/SomeSkill.jpg

提示词必须写：
Use the viewed Kasiya portrait as the character identity and outfit reference.
Keep the same character identity, outfit, palette, and allowed elements.
Use skill-themed VFX only for new elements.
Background tone should follow Kasiya's character colors: white, gold, and pale holy light.
No text, no watermark, no logo, no card frame.
```

如果是多张参考图，逐张说明用途，例如：

```text
Image 1 is the character identity reference.
Image 2 is only an action/composition/effect reference.
Image 2 is not an element whitelist.
```

## 敌人/Boss 立绘硬规则

敌人、Boss、角色立绘必须使用项目内参考图，不允许只用纯文本生成。默认先查看多张项目内已有立绘作为风格参考，再将参考图传给项目脚本。

默认参考图选择：

```text
从 asset/EnemyCharater/ 中随机挑选 3 到 5 张已有敌人/Boss 立绘作为 image[] 参考图。
暂时不要使用 asset/EnemyCharater/War.png 作为参考图，除非用户明确要求参考 War。
不要使用当前失败稿或待重生成目标图作为参考图。
```

随机参考图要在提示词里逐张标注角色，例如 `Image 1 Evil: style reference only`。新增敌人立绘时，提示词必须明确写：

```text
Use the provided images only as style references for this game's enemy portrait look.
Do not copy their identities, silhouettes, exact weapons, or armor.
Create a new enemy standing portrait.
Pale anime sketch with clean thin line art.
Simple watercolor shading with slightly cleaner color blocks.
Very low surface texture density. Use broad clean color masses and large readable shapes.
Use flat anime color blocking with only soft simple shadow bands.
Avoid dense cracks, scale-like panels, vein-like lines, muscle-fiber strokes, sinew texture, tiny shard patterns, noisy armor seams, faceted polygon brushwork, and over-fragmented surface details.
Complexity should come from the outer silhouette and a few major forms, not from many small internal texture lines or painterly surface strokes.
Perfectly flat solid #00ff00 chroma-key background for local background removal.
The background must be one uniform green color with no shadow, gradient, texture, floor plane, or lighting variation.
Do not use #00ff00 or green rim light anywhere in the enemy itself.
Raw game enemy portrait only, not a finished card template.
No text, no watermark, no logo, no UI frame, no card border.
```

Boss 立绘可以比普通小怪复杂，但不要靠表面碎纹堆复杂度。Boss 提示词建议追加：

```text
Boss complexity through silhouette, posture, and 3 to 5 major armor/body masses.
Keep surfaces smooth, matte, and graphic.
Use large shell-like plates, smooth cloth-like shadows, or simple shadow blocks instead of cracked armor texture.
Use at most 1 or 2 intentional seam lines on each major form.
No dense fracture texture, no many tiny plates, no scale-like surface pattern, no vein webbing, no muscle striations, no sinew lines, no noisy polygon shards, no painterly scratch strokes.
Avoid prompt words that cause texture overload, such as fractured, shattered, cracked, torn, exposed muscle, sinew, scales, crystal facets, or broken armor, unless the user explicitly wants that look.
At small game size, the boss should read as clean large shapes first and details second.
```

普通小怪默认要低复杂度，不要画成 Boss 或精英怪。提示词里优先追加：

```text
Normal enemy complexity, not boss complexity.
Use a simple readable silhouette with only a few large shapes.
Low detail density, low ornament density, fewer internal lines.
No ornate armor, no layered bone armor, no many spikes, no many cloth strips.
Avoid heroic or cinematic presentation.
```

低复杂度不等于没有怪异感。现有小怪通常靠清晰怪异剪影成立：尖刺、触须、虫形、漂浮体、异形肢体或非人比例。避免生成普通披斗篷人形。需要追加：

```text
Keep an uncanny monster silhouette.
Use 1 or 2 strong weird shape motifs such as tendrils, floating body, insect-like curve, blade-like limbs, or asymmetric spikes.
The weirdness should come from the outer silhouette, not dense internal decoration.
Do not make it a plain hooded human or a simple robe figure.
```

立绘输出流程：

1. 通过项目脚本生成支持尺寸的源图。
2. 将绿幕源图保存在候选目录中。
3. 本地用绿幕抠图, 只移除接近 `#00ff00` 的背景色, 不要按白色或边缘亮色抠图。
4. 本地缩放/裁剪成项目默认立绘规格 `2500x2500`。
5. 最终保存到 `asset/EnemyCharater/{EnemyName}.png`。
6. 不要覆盖已有正式图，除非明确要求替换。

## 项目内常用路径

- Kasiya 立绘：`asset/PlayerCharater/Kasiya/kasiya.png`
- Mariya 立绘：`asset/PlayerCharater/Mariya/Mariya.png`
- 卡图目录：`asset/CardPicture/{CharacterName}/`
- 临时/生成目录：`asset/generated/`
- 技能卡图加载规则：`SkillCard` 会优先按角色子目录查找 `asset/CardPicture/{CharacterName}/{SkillId}.jpg`，也兼容 `.png/.jpeg/.webp`；找不到时再回退旧的平铺路径 `asset/CardPicture/{SkillId}.jpg` 等同名资源。
- 新卡图默认保存为 `.jpg`。只有确实需要透明通道时，才保存为 `.png`。

例子：`AbsouluteDefense` 技能会自动尝试加载：

```text
asset/CardPicture/Kasiya/AbsouluteDefense.jpg
asset/CardPicture/Kasiya/AbsouluteDefense.png
asset/CardPicture/KasiyaAbsouluteDefense.jpg
asset/CardPicture/KasiyaAbsouluteDefense.png
```

注意这里项目代码里的类名拼写是 `AbsouluteDefense`，不是 `AbsoluteDefense`。

## 提示词建议

角色卡图建议明确写：

```text
Use the provided image as the only visual reference.
Keep the same character identity, outfit, palette, and simple pale anime rendering.
Raw game skill artwork only, not a finished card template.
Bright white background with a subtle tone matching the character's own color family, controlled negative space.
Background tone should preferably follow the character's belonging color: Kasiya white/gold, Mariya pale mint/teal, Nightingale black/red with pale contrast, Echo white/purple/dark blue, Colorless neutral white/pale blue.
No text, no watermark, no logo.
```

背景留白：

尽量不要留大块空白背景。画面主体（角色、特效、氛围元素）应占满卡图的可读区域，避免人物过小、四周大面积纯白空档。可以有留白衬托主体，但不要让空白背景成为画面主视觉。

提示词可追加：

```text
Avoid large empty blank background areas.
Fill the composition with the character, skill VFX, atmosphere, or other meaningful visual elements.
Do not leave the subject tiny with excessive white space around it.
Controlled negative space is fine; blank backgrounds dominating the card are not.
```

当前推荐风格提示词：

```text
Pale anime sketch with clean thin line art.
Simple watercolor shading with slightly cleaner color blocks.
Keep a light sketch feeling, but avoid messy stray lines, broken scratch lines, noisy crosshatching, and over-fragmented hair lines.
Keep surface texture sparse: broad clean color blocks, low crack density, low seam density, no muscle-fiber strokes, no faceted polygon brushwork, and no tiny repeated patterns.
Use flat bright white background, controlled negative space, and moderate visible color.
Do not default to simple half-body composition.
Do not over-polish: no glossy rendering, no commercial poster finish, no dense gradients, no hyper-detailed effects.
```

如果画面乱线太多，追加：

```text
Use cleaner continuous contour lines.
Reduce stray construction lines and broken line fragments.
Keep color fills simple and readable with only light watercolor texture.
```

技能卡图生成时，必须额外写明构图平衡规则，不要把“角色半身像”当成默认解：

```text
Composition balance rule:
Across a batch of skill cards, balance the compositions across these buckets:
upper-body composition, top-down composition, low-angle composition, hand close-up, foot close-up, effect-dominant composition, object-dominant composition.
Do not default every skill card to upper-body framing.
For a batch of 6 to 8 skill cards, cover at least 4 or 5 different composition buckets, and use upper-body composition at most 2 times unless explicitly requested.
If one card already uses a strong upper-body portrait, prefer a different composition bucket for the next cards.
If the character constraints do not allow a physical object, replace object-dominant composition with a symbolic-focus or VFX-focus composition explicitly allowed by the prompt.
```

构图桶说明：

- `上半身构图`：角色胸像、肩部、半身，适合表达表情、姿态、静态护持。
- `俯视构图`：从上向下看角色或特效场，适合范围技、场域技、地面扩散类技能。
- `仰视构图`：从下向上看角色或冲击波，适合压迫感、爆发、抬升、结界展开。
- `手部特写`：重点放在手势、指尖、施法动作、接触点，适合精密、防反、引导、抽取。
- `脚部特写`：重点放在踏步、位移、起跳、后撤、落点，适合移动、防御步法、站姿调整。
- `特效主体构图`：角色可以很小甚至只露局部，真正主体是波纹、斩痕、屏障、冲击环、雾幕等特效。
- `物品主体构图`：只有当提示词明确允许、且角色设定里确实能出现某个实体物件时才使用；否则不要为了凑构图强行发明道具。

批量生成同一角色的一组技能卡图时，建议先分配构图桶，再写每张提示词。例如 7 张卡图不要做成 7 张上半身，至少应覆盖：

- `上半身构图`
- `俯视构图`
- `仰视构图`
- `手部特写`
- `脚部特写`
- `特效主体构图`
- `物品主体构图` 或其替代的 `符号主体 / VFX 主体构图`

严格元素规则：

```text
Only draw elements explicitly visible in the character reference image or explicitly requested in this prompt.
Never invent extra weapons, armor, shields, wings, horns, halos, jewelry, UI frames, card borders, corner ornaments, stars, sparkles, or background props.
Any extra skill-themed element must be intangible VFX only: translucent light, mist, aura, abstract lines, energy arcs, glyphs, silhouettes, or symbolic shadows.
Extra elements must never become physical equipment, costume parts, held props, body parts, or solid objects attached to the character.
If an old skill image is provided as an action or element reference, use only the requested pose/composition/effect idea from it.
Do not copy any old-card element that conflicts with the character element constraints.
Do not add symbolic objects just because the skill name suggests them unless the prompt explicitly allows them.
```

如果要使用旧卡面做参考，建议给每张输入图标明角色：

```text
Image 1 is the character identity reference.
Image 2 is only an action/composition/effect reference for the existing skill image.
Image 2 is not a style reference and not an element whitelist.
```

## 角色元素限制提示词

生成任何角色技能图时，把对应角色的限制段落复制进提示词。这里的 `Allowed` 是可以出现的元素；`Forbidden` 是即使技能名容易联想到也不要自动添加的元素。

Kasiya：

```text
Kasiya element constraints:
Allowed: long silver-white hair, golden eyes, ivory gown, fitted black waist corset, red waist sash, narrow upper-arm bands, long sword and pale white-gold light as in the reference. No black pauldrons or red chest gem.
Forbidden: shield, physical shield, buckler, barrier held as a shield, extra weapons, staff, wings, halo, crown, helmet, heavy armor, jewelry not visible in the reference, card frame, border, UI ornaments.
For defense skills, use abstract light planes, crystal facets, guard stance, or white/gold energy arcs instead of a shield. These effects must stay translucent and intangible, not held equipment.
```

Mariya：

```text
Mariya element constraints:
Allowed: pale mint hair, teal eyes, small green diadem, white and deep teal layered dress with gold trim, detached draped sleeves, teal sash, ornate staff with a teal orb, soft healing light.
Forbidden: blue hair, blue ribbons, plain sundress, heavy armor, shields, additional weapons, wings, halo, new jewelry, card frame, border, UI ornaments.
Match the reference's layered sleeves and staff exactly.
Holy/healing symbols may appear only as translucent VFX behind or around her, never as physical accessories attached to her body or outfit.
```

Nightingale：

```text
Nightingale element constraints:
Allowed: blonde twin-tail hair, black hair bows, red eyes, black sleeveless dress, bare arms, red ribbon accent, white blade-like light effects, shadow veil or moonlike arcs when explicitly requested.
Forbidden: shield, staff, armor, wings, halo, crown, extra costume layers, gloves unless visible in the reference, musical notes unless the skill explicitly requests song/music, card frame, border, UI ornaments.
Keep the silhouette light and assassin-like. Do not add fantasy armor or holy equipment.
Shadow, moon, or song elements may appear only as translucent VFX, not as physical props, clothing, wings, or accessories.
```

Echo：

```text
Echo element constraints:
Allowed: long white hair, purple eyes, black and violet formal dress, dark angular hair ornament and draped purple sleeves with fine red accents from the reference, pale sound-wave or resonance effects when explicitly requested.
Forbidden: shield, staff, heavy armor, wings, halo, crown, ornate jewelry, extra weapons unless explicitly requested, animal-like ears or horns beyond the reference's dark angular shapes, card frame, border, UI ornaments.
Keep the dark blue shapes abstract and angular. Do not turn them into armor, wings, or creatures.
Sound, resonance, void, or echo elements may appear only as translucent VFX, not as physical equipment, body parts, or solid attached objects.
```

## Echo 攻击技能提示词草案

### Echo V3 · 完整底图与双参考局部风格化

当前黑紫礼服版 Echo 使用 `asset/PlayerCharater/Echo/EchoPortrait.png`，以原立绘为准，不沿用旧版白衣造型。见 [V3 工作流与批处理说明](../scripts/echo_v3/README.md)。从项目根目录运行 `py -3.12 scripts/echo_v3/prepare.py`，离线导出「圣域冲击」和「共振斩击」的工作流、底图、共用身份参考、灰度蒙版与检查图。下方两种旧流程仅供独立试验，不接在 V3 后面。

### 圣域冲击 · Shockwave 局部重绘

先用 Krea 2 输出无特效的 `1120 × 800` 底图，在底图上确定手势、服装、镜头和柔光。随后把底图拖进使用 Illustrious XL 的 Shockwave 工作流，在最后一次采样里生成冲击波及周边受光。重绘后用软蒙版合回底图，再导出 `980 × 700`，让蒙版外的脸、发饰和服装继续使用 Krea 底图的像素。

1. 可用 `py -3.12 scripts/echo_attack_card_art.py --plate-workflow` 准备 Krea 底图 API 工作流。使用下面批量示例的底图提交命令，加 `--card SacredOnslaught` 即可单独生成圣域冲击底图。
2. 在 ComfyUI 打开 `scripts/echo_shockwave_inpaint_comfyui.json`。在两个 **Load Image** 节点加载同一张底图，右键第二个节点打开 **Mask Editor**，用 **Mask Pen** 涂出掌心前方、预计的波前、靠近波源的袖口和波纹下方的一小块地面。留出脸、头饰和手指轮廓。蒙版覆盖哪些地方，哪些地方才能出现相应的受光或倒影。
3. 选择已安装的 **Illustrious XL checkpoint**，然后在 **Lora Loader** 选 Civitai 的 **Shockwave | DND**（版本 `2198962`，触发词 `shockwave`）。本地分别放在 `models/checkpoints` 与 `models/loras`。云端需要所选部署同时提供这两个权重。模板中的模型文件名需要按实际安装文件选择。
4. 默认 LoRA 强度 `0.75`、去噪 `0.59`。如果只是能量形状太弱，保持同一个种子先调去噪。想减少衣袖或手部变化，先收紧蒙版，或降低去噪。柔化边界的范围可以在 **Image Blur** 节点调整。

### ComfyUI 人物底图与特效合成

`SacredOnslaught` 和 `ResonantSlash` 可使用两阶段 Krea 工作流生成人物底图，再本地叠加透明共鸣特效。第一遍确定姿势和留白，第二遍统一柔光淡彩。攻击轨迹、亮芯和余光由合成脚本绘制。导出为 `980 × 700` PNG。

在项目根目录运行以下命令。提交底图前配置 `COMFY_API_KEY` 和指向 Echo 自定义部署的 `COMFY_BASE_URL`。Python 环境需要 `Pillow` 和 `comfy-sdk`。

```powershell
$batch = 'asset/generated/echo_comfy_attack_v2'
py -3.12 scripts/echo_attack_card_art.py --prepare
py -3.12 scripts/generate_echo_comfy_cards.py scripts/echo_comfy_attack_cards.json --workflow "$batch/workflow.json" --output "$batch/plates" --reference asset/PlayerCharater/Echo/EchoPortrait.png --submit
py -3.12 scripts/echo_attack_card_art.py --plates "$batch/plates"
```

若底图里的手偏离预定位置，给最后一条命令加上 `--card SacredOnslaught --offset 12 -8`，可将单张特效右移 12 像素、上移 8 像素。本地重合成无需重新提交底图。

### 整张生成的提示词

这组提示词用于解决 Echo 攻击卡图同质化问题。每张图都要有明确构图差异，不必每张都画完整人物；如果人物不是重点，可以只画局部、背影、剪影，甚至只画技能特效。通用风格和 Echo 元素限制仍然要一起使用。
这一组必须遵守上面的构图平衡规则，不要连续多张都落成上半身正面或侧面出招图。

通用前缀：

```text
Use the provided Echo portrait only for identity and palette.
Raw game skill artwork only, not a finished card template.
Follow Echo element constraints exactly.
Pale anime sketch, thin rough line art, simple watercolor shading, flat bright white background, large empty space, moderate visible color.
Do not make every image a same half-body portrait. Prioritize visual distinction between skills.
No card frame, no border, no UI ornaments, no text, no watermark, no logo.
```

SacredOnslaught：

```text
Skill: Sacred Onslaught.
Composition: wide horizontal impact composition, Echo placed small on the left third or shown only as a pale silhouette behind the effect.
Action: a broad sanctuary-like resonance wave surges from left to right, sweeping across multiple invisible targets.
Main visual: layered white-purple shock arcs, a faint holy circular pressure front, and small translucent block-like light plates forming near Echo.
Do not use a close-up portrait. Do not center Echo's face. The attack wave is the subject.
Keep all plates and arcs as intangible VFX, not physical shields or equipment.
```

ResonantSlash：

```text
Skill: Resonant Slash.
Composition: diagonal crossing layout with large empty corners; Echo may be shown from behind or cropped at shoulder level.
Action: two sequential resonance slashes cross in an X shape at different depths, suggesting a double hit.
Main visual: one pale violet slash in the foreground and one thinner delayed echo-slash behind it, with subtle sound-wave ripples along the cut path.
Avoid frontal half-body pose. Avoid many random blades. Exactly two main slash trails.
All slash trails are translucent energy VFX, not held weapons.
```

EchoPuncture：

```text
Skill: Echo Puncture.
Composition: extreme horizontal negative-space composition; the focal point is a thin piercing beam crossing the card.
Action: Echo's hand, eye, or shoulder can be barely visible at one edge while a narrow purple-white beam pierces forward.
Main visual: one sharp central beam plus one faint offset echo beam, like a delayed after-puncture.
The image may omit most of Echo's body. Make it minimal, precise, and fast.
Avoid broad slashes, circular explosions, or centered portrait composition.
```

Extract：

```text
Skill: Extract.
Composition: quiet close-up or abstract non-character composition; Echo's face can be small, off-center, or partially hidden.
Action: a thin violet thread pulls energy inward from an unseen weakened target toward Echo.
Main visual: delicate energy thread, faint empty silhouette or negative-space mark at the far end, and a small glow near Echo's chest or fingertips.
Mood: quiet, surgical, draining, not explosive.
Avoid big attack arcs. Avoid showing a full enemy. Avoid making it look like a slash skill.
The energy thread is intangible VFX only.
```

BladeOfSlaughter：

```text
Skill: Blade of Slaughter.
Composition: dramatic close crop with Echo's eye or profile on one side and a single dark violet crescent energy blade dominating the opposite side.
Action: a decisive execution-like cut passes through the foreground.
Main visual: one dark purple crescent slash with a pale inner edge, and a faint resonance mark behind it to imply a conditional follow-up.
Mood: severe and focused, more dangerous than Resonant Slash.
Avoid multiple crisscross slashes. Avoid wide resonance rings. The crescent is VFX, not a physical weapon.
```

DisasterImpact：

```text
Skill: Disaster Impact.
Composition: mostly effect-focused, top-down or low-angle burst composition; Echo can be a small silhouette above or behind the impact.
Action: a compressed disaster pulse erupts outward from a single point.
Main visual: pale purple pressure rings, fractured abstract VFX lines, and a central impact bloom. The fracture lines should look like energy stress, not physical debris.
Mood: unstable and catastrophic but still clean and readable.
Avoid portrait-first composition. Avoid solid rocks, broken glass, or physical fragments.
```

## Echo 生存技能提示词草案

这组用于 Echo 生存卡图。整体原则：优先局部或半身构图，不要全身小人、远景大场面或多人群像。每张要用不同防御语汇表达：墙、偏转、调律、护佑、失谐、位移、护幕。所有防御元素都必须是虚的特效，不能变成实体盾、实体护甲或角色携带装备。
这一组也必须遵守上面的构图平衡规则：虽然可以用近景，但不能把所有卡都画成同一种上半身角度。

通用前缀：

```text
Use the provided Echo portrait only for identity and palette.
Raw game skill artwork only, not a finished card template.
Follow Echo element constraints exactly.
Pale anime sketch, thin rough line art, simple watercolor shading, flat bright white background, moderate visible color.
Prefer close-up, cropped bust, shoulder crop, hand crop, side profile, or half-body composition.
Fill the card with character crop plus foreground VFX. Avoid distant full-body framing, tiny character, large empty blank areas, or group shots.
Do not make every image a same half-body portrait. Prioritize visual distinction between survival skills.
All defensive objects must be intangible VFX only: translucent sound waves, resonance rings, mist, aura, abstract lines, or symbolic shadows.
No physical shield, no armor, no extra equipment, no card frame, no border, no UI ornaments, no text, no watermark, no logo.
```

SoundBarrier：

```text
Skill: Sound Barrier.
Composition: cropped half-body or shoulder crop; Echo stands close behind the foreground sound wall.
Action: a translucent vertical sound wall rises close to the camera, partly covering Echo's body.
Main visual: stacked pale purple-white waveform bands and thin resonance rings crossing the foreground.
The sound wall is transparent VFX, not a physical shield or glass wall.
Avoid distant full-body framing. Avoid attack slashes.
```

SonicDeflection：

```text
Skill: Sonic Deflection.
Composition: cropped bust or hand crop with a diagonal incoming-force line bending away near the foreground.
Action: a sound ripple redirects the attack aside.
Main visual: one thin hostile streak curving away, a small deflection ripple, and Echo's focused face or hand near the edge.
Mood: precise, reactive, evasive.
Avoid full-body pose, large barrier walls, impact explosions, and making the deflection line into a weapon.
```

TuningStance：

```text
Skill: Tuning Stance.
Composition: centered upper-body composition with strong symmetry.
Action: Echo holds a quiet tuning posture inside balanced resonance rings, like tuning an instrument before battle.
Main visual: two or three thin circular sound rings around the torso and a faint horizontal waveform crossing behind her shoulders.
Mood: prepared, balanced, quiet.
Avoid full-body framing, attack beams, slashes, or chaotic energy. Keep the pose simple and iconic.
```

ResonantWard：

```text
Skill: Resonant Ward.
Composition: intimate protective close-up or shoulder crop, with the ward symbol occupying the open side of the card.
Action: a small resonance ward forms beside Echo, protecting her from debuffs.
Main visual: a compact pale sigil made of concentric rings and soft purple sound marks.
Mood: gentle protection, clean and minimal.
The ward is a floating translucent glyph, not a shield, armor plate, halo, or physical object.
```

DissonantField：

```text
Skill: Dissonant Field.
Composition: cropped side profile or waist-up composition, with the warped sound field filling the foreground.
Action: uneven resonance waves distort the space immediately around Echo and weaken unseen enemies.
Main visual: offset waveform bands, slightly broken purple rings, and a subtle visual imbalance around the torso and face.
Mood: uncomfortable, suppressive, but still clean.
Avoid distant full-body framing, physical debris, enemies, explosions, and attack slashes.
```

RelayShift：

```text
Skill: Relay Shift.
Composition: dynamic half-body crop with one solid Echo and one partial afterimage cropped at the edge.
Action: Echo shifts backward while a pale resonance trail links the previous and next positions.
Main visual: one translucent afterimage fragment, a curved relay line, and a small energy handoff pulse near the shoulder or hand.
Mood: agile repositioning, supportive movement.
Do not draw extra characters. The afterimage is only partial VFX, not a separate full-body person.
```

ResonanceShelter / Shelter：

```text
Skill: Resonance Shelter.
Composition: close bust or shoulder crop, with a soft resonance veil passing in front of Echo like a curtain.
Action: a soft resonance canopy folds around Echo, suggesting broad protection and card refresh without showing other allies.
Main visual: a thin translucent veil or curtain of pale purple sound waves, with a few gentle circular ripples near the foreground.
Mood: soft cover, safe space, quiet recovery.
Avoid full-body framing, other characters, solid dome, physical tent, shield, roof, or armor. The shelter must be mist-like VFX.
```

## Echo 特殊技能提示词草案

这组用于 Echo 特殊卡图。整体原则：比攻击卡更概念化、比生存卡更高能，但仍然保持干净、克制、可读。优先用“共鸣层叠、重复释放、相位分裂、虚无化、回响复制”这些语汇，不要画成普通斩击卡，也不要变成实体装备或召唤物。
这一组同样必须遵守上面的构图平衡规则，优先把“特效主体、俯视、仰视、局部特写”分散开，而不是重复半身像。

通用前缀：

```text
Use the provided Echo portrait only for identity and palette.
Raw game skill artwork only, not a finished card template.
Follow Echo element constraints exactly.
Pale anime sketch, thin rough line art, simple watercolor shading, flat bright white background, moderate visible color.
Special-skill images may be more abstract than attack or survival cards, but must stay clean and readable at small card size.
Prefer close crop, half-body, side profile, silhouette layering, or effect-dominant composition instead of a standard centered portrait.
All extra shapes must be intangible VFX only: resonance rings, waveform layers, phase afterimages, void haze, symbolic shadows, translucent glyphs, or purple-white energy planes.
Do not add physical shields, armor, staffs, creatures, floating machines, card frame, border, UI ornaments, text, watermark, or logo.
```

EchonicResonance：

```text
Skill: Echonic Resonance.
Composition: strong forward-facing or three-quarter half-body composition with layered resonance bands expanding outward from Echo.
Action: Echo releases a first resonance strike, then feeds more energy into the same wave again and again, making the attack intensify in stacked pulses.
Main visual: one central purple-white resonance lane with several nested delayed pulse layers, each slightly larger or brighter than the last, plus subtle sound-wave rings around the torso or hand.
Mood: escalating, deliberate, accumulating force.
Show clear repeated amplification, not many unrelated projectiles.
Avoid wide battlefield scene, enemy figures, or messy explosion clutter.
```

SonicBoom：

```text
Skill: Sonic Boom.
Composition: broad effect-dominant composition, with Echo small or partially cropped near one edge while the blast fills most of the card.
Action: a violent sound burst detonates outward and hits multiple targets at once in repeated shock pulses.
Main visual: one large circular shock front and two thinner follow-up shock rings echoing behind it, with compressed white-purple pressure lines radiating across the frame.
Mood: loud, sudden, overwhelming, but still clean.
The repeating hits should read as layered sonic pressure, not fire, lightning, or debris.
Avoid centered portrait pose or solid physical explosion fragments.
```

PhaseEcho：

```text
Skill: Phase Echo.
Composition: layered split-image composition with one main Echo and one or two offset phase silhouettes overlapping at different depths.
Action: Echo shifts through multiple phases at once, releasing a broad destructive wave while part of herself seems to fall out of sync.
Main visual: translucent offset afterimages, warped purple-white phase seams, and a broad unstable resonance wash spreading across the card.
Mood: unstable, costly, high-output, self-straining.
The afterimages are phase VFX only, not separate characters or clones.
Avoid neat symmetry, grounded props, or normal slash composition.
```

ReverbChain：

```text
Skill: Reverb Chain.
Composition: long flowing diagonal or S-curve composition that suggests chained repeats across time.
Action: one attack impulse repeats again and again as a linked resonance phrase, as if Echo is continuing a combo through accumulated allied rhythm.
Main visual: several connected purple-white strike marks or pulse nodes arranged along one continuous path, each one smaller or later than the previous, like a musical reverb chain.
Mood: rhythmic, continuous, clever, accumulative.
Make the repeated pattern readable as a chain, not random scattered hits.
Avoid full enemy group, literal music instruments, or dense overlapping slashes.
```

VoidForm：

```text
Skill: Void Form.
Composition: iconic upper-body or close bust transformation image, with Echo partially dissolving into pale void haze.
Action: Echo enters a quiet void state, becoming harder to affect and less physically anchored.
Main visual: black-violet fabric and white hair fading into soft negative-space mist, dark blue angular shapes widening around her like abstract void planes, and thin purple resonance traces fading into silence.
Mood: cold, detached, untouchable, quiet power.
Keep the void effect airy and abstract, not monstrous, not cosmic horror, not black armor.
Avoid extra body parts, wings, horns, or creature silhouettes.
```

EchoForm：

```text
Skill: Echo Form.
Composition: close or half-body composition with one clear Echo and one faint mirrored echo-offset overlapping behind or beside her.
Action: Echo enters a state where her next actions can repeat, so the image should suggest duplication, replay, and delayed follow-through.
Main visual: one main figure plus one translucent echo layer with slightly shifted pose timing, connected by thin resonance arcs and circular replay ripples.
Mood: elegant, uncanny, precise repetition.
The echo layer must remain translucent VFX, not a solid clone or second person.
Avoid chaotic motion blur, crowding, or turning the card into an attack scene.
```

如果是某个角色已经有明确服装特征，提示词里要直接钉死，避免模型自己补设定。比如 Mariya 当前设定是：

```text
Keep Mariya's layered white and teal dress, detached draped sleeves and teal diadem.
No blue hair, blue ribbon or plain white sundress.
```

如果要避免手崩，明确写：

```text
Hand correctness is top priority.
Avoid visible detailed hands whenever possible.
Use a simple closed gloved grip.
No open palms, no spread fingers, no extra fingers, no twisted wrists.
Hide the off-hand behind sleeve, hair, body, or composition.
```

如果是修现有图里的手，不要泛泛地说“修好手”，而是按局部编辑写法明确限制修改范围：

```text
Edit the first image.
Change only the hand and wrist near the effect. Keep everything else the same.
Replace the current hand with a simpler side-view gesture.
Show exactly one natural hand with five fingers only.
No extra fingertips, no overlapping finger confusion, no twisted wrist.
```

如果不是要藏手，而是要真的把可见手画对，最好不要让模型自由发挥“复杂施法手势”，而是把手势压成单手、单方向、单轮廓：

```text
Hand correctness is top priority.
Show exactly one clearly readable hand.
The other hand must be fully hidden.
Use a simple side-view or three-quarter-view hand only, never a front-facing palm toward the camera.
Show one natural hand with five fingers only.
Keep the fingers together in one clean silhouette, with the thumb clearly separated.
No finger spread, no extra fingertips, no overlapping finger confusion.
The wrist must continue naturally from the forearm with one clear bend direction only.
No twisted wrist, no reversed elbow direction, no broken forearm-to-hand connection.
If the pose becomes ambiguous, simplify the hand gesture instead of adding more finger detail.
```

更稳一点的防御/施法可见手写法可以直接钉死成这类低风险动作：

```text
Use a simple single-hand guarding gesture.
Visible hand pose: side-view hand, fingers together and slightly bent, thumb separated, palm facing sideways rather than forward.
Only one row of fingertips visible.
The hand should read as one clean silhouette first, finger details second.
```

祈祷手、双手合十这类高风险姿势，尽量压成单一轮廓：

```text
Replace the current hands with two palms pressed flat together vertically.
Fingers straight and aligned into one clean silhouette.
Only one row of fingertips visible.
No interlocked fingers, no overlapping finger confusion.
```

如果要避免画面太乱，明确写：

```text
No random fragments, no broken glass debris, no sparks, no noisy scratch lines.
No dense cracks, no scale-like panels, no tiny shard texture, no vein webbing, no muscle striations, no sinew texture, no repeated surface pattern.
Prefer smooth readable planes, flat color blocking, and a few large accent lines.
Use only subtle light arcs or a faint aura.
Keep the picture clean and readable at small card size.
```

## 输出规格

角色、敌人、Boss 立绘默认使用：

```text
2500x2500
```

现有 `asset/CardPicture/{CharacterName}` 里的多数卡图是：

```text
980x700
```

生成时可以先用：

```text
1024x768
```

再裁剪/缩放到 `980x700`。

## 安全注意

- 只通过上文的进程变量或仓库外密钥文件配置凭据。
- 只将验收过的图片纳入正式资源，不将 API 返回值、鉴权头或临时下载链接写进项目。
- 卡图先保存为新文件，例如 `SomeSkill_v2.jpg`，确认后再覆盖正式文件；需要透明通道的图再使用 `.png`。
- 覆盖 Godot 正在使用的图片时可能失败，先关闭占用或保存成新文件。
- 多个候选先确定最终版本，再复制或缩放到正式路径。

## 当前卡图分组

当前项目内建议按角色拆目录：

```text
asset/CardPicture/Kasiya/
asset/CardPicture/Mariya/
asset/CardPicture/Nightingale/
asset/CardPicture/Echo/
```

新图默认直接输出到对应角色目录，不再往 `asset/CardPicture/` 根目录堆文件。
