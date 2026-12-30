# Brilliant Scarf Revert（艳丽围巾回调）

[简体中文](README.md) | [English](README.en.md)

《杀戮尖塔 2》独立 Mod：把先古遗物 **艳丽围巾（Brilliant Scarf）** 回调到 v0.113.0 削弱之前的数值，并用三层独立兜底保证效果不会悄悄失效。

| | 官方 v0.113.0+（削弱后） | 本 Mod |
|---|---|---|
| 触发条件 | 每回合从手牌打出的第 **6** 张牌免费 | 每回合从手牌打出的第 **5** 张牌免费 |
| 遗物计数显示 | `x / 6` | `x / 5` |
| 遗物描述文本 | “第 6 张牌” | “第 5 张牌”（17 种语言全部同步） |

> 背景：官方在 Beta v0.113.0（2026-11-12）把诺奴佩普的艳丽围巾从“第 5 张牌”削弱为“第 6 张牌”，截至 v0.115.0 未回调。

## 直接使用

可直接订阅 [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3866333352)，或下载 GitHub Releases 里的 `BrilliantScarfRevert-1.2.0.zip`，也可自行构建后在 `dist/BrilliantScarfRevert/` 获取：

```
BrilliantScarfRevert/
├─ BrilliantScarfRevert.json   # mod 清单（622 B）
├─ BrilliantScarfRevert.dll    # 三层兜底补丁（Harmony，15.9 KB）
└─ BrilliantScarfRevert.pck    # 本地化文本覆盖（17 种语言，3.8 KB）
```

安装：把整个 `BrilliantScarfRevert` 文件夹放进

```
<Steam>\steamapps\common\Slay the Spire 2\mods\
```

然后从 Steam 的「Play with Mods」启动即可（**不需要** RitsuLib / BaseLib 等任何前置框架）。
卸载：删除 `mods\BrilliantScarfRevert\` 文件夹。

## 实现原理：三层独立兜底（v1.2.0）

反编译 `sts2.dll`（v0.115.0）后可以看到，艳丽围巾的所有逻辑都读取同一个动态变量 `DynamicVars.Cards`：

- `ShouldModifyCost`：`CardsPlayedThisTurn == DynamicVars.Cards.BaseValue - 1` 时把费用改 0；
- `ShowCounter` / `UpdateDisplay`：计数显示到 `DynamicVars.Cards.IntValue` 为止；
- 该变量来自 `BrilliantScarf.CanonicalVars` 中的 `new CardsVar(6)`。

v1.2.0 不再只靠一个补丁，而是三层**互相独立**安装、逐层校验的保护，任何一层装不上（例如游戏更新改了成员名）其余层仍能维持效果：

| 层 | 补丁目标 | 作用 | 兜住的失效场景 |
|---|---|---|---|
| 1. `CanonicalVars` | `BrilliantScarf.CanonicalVars` getter（按类型名动态解析，类被挪命名空间也能找到） | 把刚创建的 `CardsVar(6)` 原地改为 5 并复用实例 | 基础生效路径 |
| 2. `DynamicVarsGuard` | `RelicModel.DynamicVars` getter | 每次读取艳丽围巾的 `DynamicVars` 时，若 `Cards != 5` 就改回 5（自愈），首次验证/自愈会写日志 | ① 第 1 层失效（`CanonicalVars` 被改名/重构）；② 其他 Mod 把值改回 6 或覆盖了 `CanonicalVars`；③ 任何绕过 `CanonicalVars` 的代码路径 |
| 3. `LocalizationGuard` | `LocManager.SetLanguageInternal` | 等游戏把原版 + 所有 Mod 的本地化表合并完之后，核对 `relics` 表里的 `BRILLIANT_SCARF.description`，不是第 5 张的文案就改回来（内嵌 17 种语言文本） | ① 别的 Mod 在更晚的加载顺序覆盖了同一条描述；② PCK 没挂载成功；③ 文本仍显示“第 6 张” |

另外：

- 每个补丁单独 `try/catch` 安装，启动时在 `godot.log` 打出一行总结：`Active: 3/3 protection layers installed (CanonicalVars, DynamicVarsGuard, LocalizationGuard)`；哪层失败会明确写出层名与原因，不会静默失效。
- 第一次读取到艳丽围巾的 `DynamicVars` 时打印 `Runtime check passed: BrilliantScarf.DynamicVars.Cards = 5 (5th-card threshold is active).`；如果发生过自愈会打印 `Self-heal: ... Cards var was 6, restored to 5`。
- 描述文本只维护一份来源（`localization/<lang>/relics.json`），构建时同时生成 PCK 和内嵌表 `generated/Descriptions.g.cs`，不会两边不一致。
- 序数词只做 6→5 的最小改动（`6th→5th`、`sexta→quinta`、`여섯 번째→다섯 번째` 等）；阿拉伯语原文本来就是“第五”（الخامسة），保持不变。

## 内存与性能

| 项目 | 占用 / 行为 |
|---|---|
| 磁盘 | 3 个文件共约 20 KB（dll 15.9 KB + json 0.6 KB + pck 3.8 KB） |
| 补丁每次调用分配 | **0 字节**（第 1、2 层各实测 10,000 次调用 `GC.GetAllocatedBytesForCurrentThread()` 增量均为 0） |
| 新增常驻内存 | 约 2–3 KB（内嵌 17 条描述文本 + 缓存 `Type` 引用 + 3 个 Harmony 补丁；无缓存集合、无线程、无纹理/节点/场景资源、无逐帧钩子） |
| 执行频率 | 第 1 层仅在 `CanonicalVars` 被读时（每个 `RelicModel` 实例一次）；第 2 层在 `DynamicVars` 每次读取时做一次类型判断（非艳丽围巾直接返回）；第 3 层仅在语言加载/切换时 |
| 本地化 | PCK 路径下游戏只解析“当前语言 + 英文回退”2 个 JSON；内嵌表只是把同样的文本放进 DLL 作兜底 |

> 结论：这次“用内存换稳定”实际只多花了 KB 级内存，稳定性来自多层冗余与自愈，而不是靠缓存。

## 已验证内容（v1.2.0）

- `dotnet build` 0 警告 0 错误；产物只含 3 个文件，不夹带 `sts2.dll` / `0Harmony.dll`。
- 隔离测试（引用真实 `sts2.dll` 的 `CardsVar` / `DynamicVarSet` / `LocTable` 类型）17 项全部通过：
  - 第 1 层：`CardsVar(6)` 同一实例变为 `Base/Preview/Enchanted = 5`，幂等，10,000 次调用 0 字节分配；
  - 第 2 层：`Cards=6` 被自愈为 5（`IntValue=5`），已为 5 时不做任何事，缺 `Cards` 变量时不报错，10,000 次调用 0 字节分配；
  - 第 3 层：内嵌表 17 种语言与 `localization/*/relics.json` 完全一致；17 种语言的“第 6 张”文案都被纠正且幂等；中文 6→5 正确；未知语言不动；缺表/缺键不报错。
- 用 `--headless` 启动游戏 v0.115.0 实测（含你全部 34 个 Mod）：
  - `[BrilliantScarfRevert] Active: 3/3 protection layers installed (CanonicalVars, DynamicVarsGuard, LocalizationGuard). Brilliant Scarf threshold = 5.`
  - `Found loc table from mod: zhs relics.json. Merging with base loc table`
  - `[BrilliantScarfRevert] Localization verified for 'zhs': Brilliant Scarf description already shows the 5th-card text.`
  - 无与本 Mod 相关的报错。
- 第 2 层的 `Runtime check passed` / `Self-heal` 日志会在游戏里第一次读取到艳丽围巾的 `DynamicVars` 时出现（例如打开遗物图鉴或获得该遗物时），`--headless` 启动不打开图鉴所以那次日志里没有。

## 关于 2026-12-30 早晨启动闪退的排查（结论不变）

Windows 事件日志记录的 2 次 `SlayTheSpire2.exe` 崩溃（05:57:30 `ucrtbase.dll`、06:01:24 `coreclr.dll`，均为 0xc0000005）在死亡前都出现原生分配失败 `ERROR: Parameter "mem" is null. at: alloc_static (core/os/memory.cpp:111)`，分别发生在 `StatTheRelics` 加载 553 份 run history、`MoreFoolAnimations` 预解码塔罗贴图时；当时系统 7.85 GB 内存仅剩 0.77 GB、提交量 26.7 / 31.9 GB。属启动峰值 OOM，与本 Mod 无关。建议启动前关闭占内存的程序；若仍闪退，可临时禁用上述两个 Mod 验证。

## 目录结构

```
BrilliantScarfRevert/
├─ BrilliantScarfRevert.csproj   # net9.0 类库，引用游戏目录的 sts2.dll / 0Harmony.dll（Private=false）
├─ ModEntry.cs                   # [ModInitializer] 入口：逐层安装 3 个保护层并打印总结
├─ RelicValuePatches.cs          # 第 1、2 层：CanonicalVars 原地改值 + DynamicVars 读取时自愈
├─ LocalizationPatch.cs          # 第 3 层：语言表合并后核对/恢复描述文本
├─ generated/Descriptions.g.cs   # 由 build.py 从 localization/*/relics.json 生成的 17 语言内嵌表
├─ BrilliantScarfRevert.json     # mod 清单（id/has_dll/has_pck/min_game_version...）
├─ localization/<lang>/relics.json  # 17 种语言的描述覆盖（唯一文本来源）
├─ tools/build.py                # 一键构建：生成内嵌表 → dotnet build → 生成 PCK → 组装 dist + zip
└─ dist/                         # 构建产物
```

## 重新构建

需要 .NET 9 SDK 与 Python 3。脚本会依次尝试 `--dotnet`、环境变量 `DOTNET_EXE`、`../.tools/dotnet/dotnet.exe`、以及 `PATH` 中的 `dotnet`；游戏目录默认按 Steam Windows 路径查找，可用 `--sts2-dir` 覆盖：

```bash
python tools/build.py                              # 生成内嵌表 + 构建并生成 dist/
python tools/build.py --install                    # 构建并复制到游戏 mods/ 目录
python tools/build.py --sts2-dir "D:\Steam\steamapps\common\Slay the Spire 2"
python tools/build.py --dotnet "C:\path\to\dotnet.exe"
```

## 注意事项

- **版本要求**：`min_game_version` 设为 `0.113.0`（削弱首次出现的版本）。主分支 v0.111.x 没有这次削弱，游戏会直接禁用本 Mod，属预期行为。
- **游戏更新**：三层按成员名动态解析、分别安装；即便某层目标被重命名，其余层仍可维持效果，并在 `godot.log` 明确记录失败层。若三层全部失败（例如整个遗物被重做），日志会打 `Partially active: 0/3 ...`，此时需要更新 Mod。
- **联机**：Mod 声明了 `affects_gameplay: true`，联机时所有玩家需安装相同 Mod。
- **成就/统计**：与其他 Mod 一样，启用 Mod 后官方成就与统计上传会被禁用，存档与原版隔离。
- 如果同时使用其他会改艳丽围巾的平衡类 Mod（如 STS2-Balance-MOD 的 R13 开关），本 Mod 的第 2 层会在每次读取时把值拉回 5；两者同时启用时以本 Mod 为准，建议只保留一个。
