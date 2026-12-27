# 基础·储物柜直达 CabinetBase（Survival Log MOD）

> 作者 Night · 抖音 166660371 · 免费分享 · 不改存档 / 不改游戏文件
> 版本以本仓 csproj 为准；适配游戏版本以仓库兼容说明为准。

## 一、这是干什么的

拆出自「更好的储物系统（CabinetEverywhere）」的核心储物直达与标签筛选底座：把家里各类储物柜、冰箱、材料架与工作台抽屉直接接入制作、烹饪、饲养、酿造、交易等 12 个常用界面，免去来回翻箱倒柜，同时支持按每个界面自由勾选官方标签筛选要显示的柜子。

## 二、功能清单

- **12 个界面储物直达**：
  - 制作/交易类（页签 + 自动取料）：工作台、无人机交易（含回应求助）、调度机队、粉碎机、温室工程台、饲养升级，并自动补挂工作台抽屉页签。
  - 烹饪/加工类（开页预注零首帧闪烁）：烹饪、饲养（禽舍/兽笼/鼠箱/鱼池）、老鼠笼、酿酒桶、颜料桶、口粮压制机；安装「全局物品栏」后老鼠笼 / 酿酒桶 / 颜料桶自动退让。
- **逐场景官方标签多选筛选**：
  - 100% 对齐游戏官方 34 项家具标签（食物 3 层细类 + 物资 19 项），搭配 Mod 管理中心多层级多选下拉实时生效。
  - **勾选标签**：该界面只显示包含所选标签的柜子（勾选「食物」同时含未打标签冰箱；勾选「材料」同时含材料架与工作台抽屉）。
  - **清空标签**：该界面立即恢复官方默认，不额外接入柜子。
- **交易 / 调度机队界面内实时筛选**：页脚挂载 14 项常用分类下拉（全部 / 食物 / 材料 / 药品 / 日用品 / 燃料 / 书刊 / 肥料 / 种子 / 防御耗材 / 战斗用品 / 工具 / 杂项 / 其他），在当前场景配置范围内同帧即时收窄。
- **内置性能与兼容护持**：工作台刷新帧尾合并、批量搬运通知合并防掉帧、BackpackUI 关页动作标记守卫、对外 `CabinetApi` 底座供扩容/排序/一键入库/全局物品栏等拆分套件包联动。

## 三、安全与还原

- 不改存档 / 不改游戏本体文件；关闭总开关或卸载 dll 后立即恢复官方行为。
- **从旧版「更好的储物系统（CabinetEverywhere）」升级**：
  1. 先装好所需新包（暂不进档）；
  2. 在「Mod 管理中心」停用或卸载旧版「更好的储物系统」；
  3. 重启游戏后再读档（旧版 cfg 会自动一次性只读迁移，若旧版改过柜子/背包高度请先装好扩容包再读档）。

## 四、安装与卸载

**前置**：Steam 正版《生存日志》（AppID 4164790）+ BepInEx 6（IL2CPP）注入链（套件基座）。
- 将 `SurvivalLog.CabinetBase.dll` 放入 `<游戏目录>\BepInEx\plugins\`，重启游戏。
- 卸载：删除 `SurvivalLog.CabinetBase.dll` 重启即可，对存档零残留。

## 五、配置说明

配置文件：`BepInEx\config\com.local.survivallog.cabinetbase.cfg`，首次启动游戏自动生成；推荐直接在游戏内「Mod 管理中心 → 基础·储物柜直达」用多层级下拉修改（全部立即生效）。

| 节.键 | 界面 | 默认值 | 说明 |
|---|---|---|---|
| `General.Enabled` | 总开关 | `true` | 关闭后撤销白名单注入并停止全部行为 |
| `Scene.Cooking` | 烹饪 | `1003,1013` | 食材 + 燃料 |
| `Scene.Husbandry` | 饲养（禽舍/兽笼/鼠箱/鱼池） | `1001,1034` | 食物 + 饲料 |
| `Scene.RatCage` | 老鼠笼 | `1001` | 食物 |
| `Scene.BrewPanel` | 酿酒桶 | `1001` | 食物 |
| `Scene.DyePanel` | 颜料桶 | `1001` | 食物 |
| `Scene.Compressor` | 口粮压制机 | `1001` | 食物 |
| `Scene.ToolTable` | 工作台 | `1012,1011,1013` | 材料 + 工具 + 燃料（同步收窄自动取料范围） |
| `Scene.Shredder` | 粉碎机 | `1012,1011` | 材料 + 工具 |
| `Scene.GreenhouseBuild` | 温室工程台 | `1012,1011` | 材料 + 工具 |
| `Scene.HusbandryUpgrade` | 饲养升级 | `1012,1011` | 材料 + 工具 |
| `Scene.Trade` | 无人机交易 | 全部官方标签 | 1001 + 19 项物资（清空回官方默认） |
| `Scene.DroneHub` | 调度机队 | 全部官方标签 | 1001 + 19 项物资（清空回官方默认） |

## 六、English

**CabinetBase** — Standalone core cabinet-access and tag-filtering foundation split from *CabinetEverywhere*. Connects home storage cabinets, fridges, material racks, and the workbench drawer directly to 12 crafting, cooking, husbandry, brewing, and trading screens.

**Features**
- Direct cabinet tabs & auto material pulling across 12 screens (ToolTable, TradeUI including rescue requests, DroneHub, Shredder, GreenhouseBuild, HusbandryUpgrade, Cooking, Husbandry, RatCage, BrewPanel, DyePanel, Compressor).
- Per-screen multi-select filtering aligned 100% with the 34 official furniture tags via ModCenter's hierarchical dropdown. Selecting tags shows only matching cabinets; clearing a scene restores official defaults.
- In-screen 14-category quick filter dropdown on TradeUI and DroneHub with instant single-frame updates.
- Built-in batch-move notification coalescing, workbench refresh coalescing, and reflection-based `CabinetApi` for companion split mods.

**Requirements / Install**
Survival Log (Steam AppID 4164790) + BepInEx 6 IL2CPP. Copy `SurvivalLog.CabinetBase.dll` to `BepInEx\plugins\` and restart the game. Does not modify save files or game assets.

**Credits**
By Night (Douyin 166660371). Free for personal use. Do NOT re-upload or redistribute anywhere without permission. See [LICENSE](LICENSE).
