# Echo 卡面 V3：双参考，局部统一画风

直接用 `SacredOnslaught.comfyui.json`（圣域冲击）或 `ResonantSlash.comfyui.json`（共振斩击）。`*.api.json` 留给 API。模板 `workflow.json` 是两者共用的参数来源，脚本会补上单卡动作。此版从已审核的整张底图开始，不调用底图生成服务。

## 在 ComfyUI 运行

拖入单卡的 `*.comfyui.json`，按下面的顺序给左侧三个 Load Image 选择文件。云端第一次需要分别上传；切换技能时保留 B，更换 A、C 和本卡提示词。先确认预览中的底图和蒙版匹配再 Queue。不要将 `*.check.png` 当输入。

| 节点 | 文件 | 职责 |
|---|---|---|
| A / 72 | `<技能ID>.plate.png` | 1120 × 800 的完整画面，含手势、光效和反射。既是采样起点，也是保留区像素来源。 |
| B / 74 | `Echo.identity.png` | 从 `EchoPortrait.png` 裁出的固定上身参考。只提供身份和服装，不能用 Spine 图集 `Echo.png`。 |
| C / 75 | `<技能ID>.style.png` | 同尺寸灰度蒙版。白色重绘、灰色过渡、黑色原样保留。使用红通道，不读透明度。 |

模型要求：Krea 2 Turbo FP8 Scaled、Qwen3-VL 4B FP8 Scaled（类型 `krea2`）、Qwen Image VAE、`krea2_identity_edit_v2_r128.safetensors`、`kazutake-hazano_k2_v1.safetensors`、`comfyui-krea2edit` 2.0 双参考节点。无须 Illustrious 或 Shockwave。若模型文件名不同，请在对应加载器中选择部署内的同一权重。

节点 79 把 A 放在 `aligned`、B 放在 `beside`，84/85 的图文输入顺序也为 A、B。两张卡共用同一份 `4x0style` 提示词、种子和模型。78 限制采样，114 把结果按 C 合回 A，最后 113 才缩到 980 × 700。黑区在合成时来自原图，最终缩放会重采样边缘。脸、羽饰、指尖、技能光轨和大块背景都在黑区，**底图脸画错了必须先修底图**。

起始值（尚未实机标定）：Identity 0.60，Kazutake 0.95，B 参考 1.15，A 参考 1.00，8 步、CFG 1、Euler / simple、去噪 0.34。不要叠加多次采样。先用这两张不同景别的图做对照，固定种子，只改一个量：

- 画风弱：先检查 `*.check.png` 的青绿色是否覆盖主要发束和衣褶，再对同一底图试 0.37。不能通过提高去噪改变黑区。
- 衣型跑偏：先回到 0.30，再考虑缩小袖口、领口附近的白区。出现多余饰物先看蒙版，避免参考图和底图的部件相互拼接。
- 同时检查 980 × 700 和 196 × 140：对照眼形、羽饰轮廓、红绳、手指、光弧起点和方向。以两张都通过的参数作为整组设置。

## 批量与扩卡

从项目根目录运行。准备阶段需要 Python 3.12 和 Pillow。默认写入 `asset/generated/echo_v3`；不会写入 `asset/CardPicture`。`--submit` 另外需要 `comfy-sdk`、`COMFY_BASE_URL` 和 `COMFY_API_KEY`。提交会上传三张输入图并产生云端费用。

```powershell
py -3.12 scripts/echo_v3/prepare.py
py -3.12 scripts/echo_v3/prepare.py --card SacredOnslaught --submit
```

不带 `--card` 会处理整份清单。提交后按工作流、输入文件和部署地址生成请求指纹；相同请求续查已有任务或跳过已完成图。新参数另存候选图，不要把再生成的候选图作为下一张卡的身份参考。手动调整 ComfyUI 后，批量运行前需要把同样的参数改回项目 `workflow.json`，输出目录中的 JSON 会被重新导出。

新增技能时，在 `cards.json` 按技能 ID 添加一项。`plate` 和 `mask` 相对清单目录。把底图作为图层参考，在另一层用黑白灰涂出可修改的发束、衣袖和裙摆，避开轮廓、脸和光效，向内羽化约 8 至 14 像素，导出 1120 × 800 不透明灰度 PNG。用 `Get-FileHash -Algorithm SHA256 <底图路径>` 填入 `plate_sha256`。换底图后先重新对齐蒙版，再更新摘要。`action` 只写本卡需要保留的动作、光源和效果。`*.check.png` 中的青绿色是可改范围，检查无误再提交。

底图制作可沿用上一次的整图方案。每次都引用同一张 Echo 原立绘，使用相同的底图风格指令，最后加该技能的镜头和动作。避免以角色名代替参考图。

```text
Use the provided Echo portrait for identity, not pose. One adult woman, pale violet eyes, long silver-white hair, angular black feather headpiece, charcoal and muted violet gown, detached sleeves, thin red cords. Full-bleed landscape 7:5. Fine cool ink and two broad cel values per fabric fold. Simple connected hair shapes, smooth blue-gray architectural planes, restrained ivory light. Show the complete gesture and its light effect together. Let the light touch the adjacent sleeve and ground. Keep face, fingers and the action's origin inside a 7% margin. No new accessories, armor, physical props, mottling, debris, sparks, text, signatures or frame.
```
