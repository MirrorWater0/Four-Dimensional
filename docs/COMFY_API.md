# Comfy Cloud 卡面批处理

使用项目的 `krea2-identity-edit-v2` 部署时，直接调用 API，不需要打开浏览器或操作 ComfyUI。若缺少凭据，先做离线预览，提示操作者在本机配置密钥，不要改用浏览器、其他生图服务或历史聊天里的密钥。

## 连接与凭据

从项目根目录运行 PowerShell 7。以下地址来自本机旧批次的 `asset/generated/echo_comfy_attack_01/run.ps1`；部署迁移后按新的专用部署地址更新。不要填编辑器页面地址，也不要拼接 `/v1`。

```powershell
$env:COMFY_BASE_URL = 'https://dep-82031828-8aaa-4ee7-9d61-10b88da3abb4.run.comfy.app'
if (Test-Path 'tmp/echo-comfy-sdk/comfy_sdk') {
    $env:PYTHONPATH = (Resolve-Path 'tmp/echo-comfy-sdk').Path
}
py -3.12 -c "from comfy_sdk import Comfy; print('Comfy SDK OK')"
```

如果导入失败，在对应 Python 环境安装本项目用过的版本：`py -3.12 -m pip install comfy-sdk==0.7.0`。离线预览不需要 SDK 或密钥。

`COMFY_API_KEY` 是该部署所属工作区的 API 密钥。**密钥只在提交时由当前进程读取**。不要把真实值写进文档、命令行参数、工作流、仓库或聊天。已公开的密钥应撤销并更换。终端中设置的进程变量不会自动传给已启动的 Codex；请在设置变量的同一终端运行脚本。

## 本批次：8 张缺图

入口是 [generate_echo_comfy_cards.py](../scripts/generate_echo_comfy_cards.py)，使用「Krea2_Echo_人物保真与固定风格化」两遍流程，不是需要底图和蒙版的 Echo V3。第一遍使用角色立绘和每张卡的动作描述，第二遍对第一遍的潜变量做 Kazutake 风格化。

| 角色 | 参考图（相对 `asset/PlayerCharater/`） | 技能 ID |
|---|---|---|
| Echo | `Echo/EchoPortrait.png`，不要用 Spine 图集 `Echo.png` | `FinalResonance`、`HarmonicBarrier` |
| Kasiya | **`Kasiya/kasiya.png`（已确认 B 版：白色长裙、黑色束腰、红色腰带）**，不用 `KasiyaPortrait.png` 或选角图 | `BattleCommand`、`BloodforgedGuard`、`FractureRiposte`、`VulnerabilityMastery` |
| Nightingale | `Nightingale/NightingalePortrait.png` | `MoonveilRelay`、`NightwovenBarrier` |

### 1. 整理本地工作流并预览（不联网）

本机 `asset/generated/missing_cards_krea2/<角色>/<技能ID>.json` 是画布格式，包含 `nodes` 和 `links`。该目录不进 Git，换机器要带上这 8 份输入文件。SDK 需要按节点 ID 索引的 [API 模板](../scripts/echo_comfy_workflow.json)。以下命令只适用于这批与模板连线相同的工作流，按角色整理提示词，并同步画幅、两份 LoRA 强度和第二遍提示词。不会修改原工作流。

```powershell
$batch = 'asset/generated/missing_cards_krea2'
$out = "$batch/api"
$refs = @{
    Echo = 'EchoPortrait.png'
    Kasiya = 'kasiya.png'
    Nightingale = 'NightingalePortrait.png'
}
$jobs = [ordered]@{}
foreach ($who in 'Echo','Kasiya','Nightingale') {
    $ref = "asset/PlayerCharater/$who/$($refs[$who])"
    $cards = [ordered]@{}
    $dir = "$out/$who"
    $null = New-Item -ItemType Directory -Force -Path $dir
    $api = Get-Content -Raw -Encoding utf8 scripts/echo_comfy_workflow.json | ConvertFrom-Json -AsHashtable
    $files = @(Get-ChildItem -LiteralPath "$batch/$who" -Filter '*.json' -File | Sort-Object Name)
    if ($files.Count -ne $(if ($who -eq 'Kasiya') { 4 } else { 2 })) { throw "请核对 $who 的输入文件数量" }
    foreach ($file in $files) {
        $ui = Get-Content -LiteralPath $file.FullName -Raw -Encoding utf8 | ConvertFrom-Json
        $w = @{}
        foreach ($node in $ui.nodes) { $w[[int]$node.id] = $node.widgets_values }
        if ($w[72][0] -cne $refs[$who] -or ($w[82] -join 'x') -ne '1120x800x1') { throw "参考图或画幅错误：$file" }
        if ($cards.Count -and ($api['108'].inputs.text -cne $w[108][0] -or
            $api['71'].inputs.strength_model -ne $w[71][1] -or $api['107'].inputs.strength_model -ne $w[107][1])) {
            throw "角色组内参数不同，请拆批：$file"
        }
        $api['82'].inputs.width = 1120
        $api['82'].inputs.height = 800
        $api['71'].inputs.strength_model = $w[71][1]
        $api['107'].inputs.strength_model = $w[107][1]
        $api['108'].inputs.text = $w[108][0]
        $cards[$file.BaseName] = $w[84][0]
    }
    $api | ConvertTo-Json -Depth 32 | Set-Content -Encoding utf8 "$dir/workflow.api.json"
    @{ character_prompt = ''; cards = $cards } | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8 "$dir/cards.json"
    $jobs[$who] = @('scripts/generate_echo_comfy_cards.py', "$dir/cards.json", '--workflow', "$dir/workflow.api.json", '--reference', $ref, '--output', "$dir/raw")
    $jobArgs = $jobs[$who]
    py -3.12 @jobArgs
    if ($LASTEXITCODE -ne 0) { throw "$who 预览失败" }
}
```

确认提示词、立绘和技能 ID 对应，并检查 `asset/CardPicture/<角色>/` 与 `asset/CardPicture/` 根目录中是否已有同名 PNG、JPG、JPEG 或 WebP。批处理脚本只跳过输出目录内已有的 PNG，不会替你检查正式卡图。

### 2. 提交（上传立绘并消耗云端额度）

在同一个 PowerShell 会话继续。默认仅提交 Kasiya 的「战术号令」验证 B 版。要跑整批，把 `$all` 改成 `$true`。若换了终端，先重跑连接和预览段来恢复 `$jobs`。

```powershell
$all = $false
$promptForKey = [string]::IsNullOrWhiteSpace($env:COMFY_API_KEY)
if ($promptForKey) {
    $env:COMFY_API_KEY = Read-Host -MaskInput 'Comfy workspace API key'
}
try {
    $targets = if ($all) { $jobs.Keys } else { 'Kasiya' }
    foreach ($who in $targets) {
        $jobArgs = $jobs[$who]
        if (-not $all) { $jobArgs += @('--card', 'BattleCommand') }
        py -3.12 @jobArgs --submit
        if ($LASTEXITCODE -ne 0) { throw "$who 提交或下载失败，先检查任务回执" }
    }
} finally {
    if ($promptForKey) { Remove-Item Env:COMFY_API_KEY -ErrorAction SilentlyContinue }
}
```

### 3. 结果与续跑

- 第二遍成图从节点 `112` 下载到 `api/<角色>/raw/<技能ID>.png`，相对本批次目录。云端文件名前缀固定含 `Echo_`，请以本地角色目录和技能 ID 判断归属。
- 中断后保留 `*.comfy-job.json`，使用相同部署、输出路径、工作流、参考图和提示词重跑。脚本会按回执查询原任务。改参数重试时用新的输出目录，不要删除回执盲目重提。
- 单独检查人物、手部、技能效果和边缘，验收后将 `1120 × 800` 等比缩到 `980 × 700`，仅补入缺失的 `asset/CardPicture/<角色>/<技能ID>.png`。脚本不会自动缩图或替换正式资源。
