# Battlefield3D — 项目进度与交接文档 (`HANDOFF.md`)

> **最后更新时间**：2026-12-10
> **引擎版本**：Unity 6 (`6000.6.12f1`)，离线环境，未安装 `com.unity.ugui`，全工程 UI 均基于内置 `UnityEngine.UIElements`（UI Toolkit）+ 纯自绘 `VisualElement` + `UiKit`。
> **双端编译校验状态**：Runtime（Android + Desktop）与 Editor 全量 Roslyn 编译通过（`RUNTIME_EXIT=0 | EDITOR_EXIT=0`）。
> **必读架构红线**：请先阅读根目录 [AGENTS.md](file:///g:/2.battlefield3d/AGENTS.md)。

---

## 1. 当前核心玩法与已完成功能

本项目已完成从早期吃鸡原型到 **「双端同步 · 5 关爆破铁门取钥 · 四形态共享能量动作射击」** 的全面重构：

### 1.1 主地图闯关大厅与角色选择（[MainMenuController.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/UI/MainMenuController.cs)）
- **真实 109 栋建筑主地图**（[TownMainMap.png](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Resources/Textures/TownMainMap.png)）：由 `Assets/Data/town_layout.json` 精准渲染，按实际主干道与街区划出 **5 个可点击关卡分区**：
  - 第 1 关 · 南侧院落（默认解锁）
  - 第 2 关 · 西侧民宅
  - 第 3 关 · 中心街区
  - 第 4 关 · 东侧仓库
  - 第 5 关 · 北侧教堂高地
- **持久化关卡解锁**（[GameSettingsManager.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Core/GameSettingsManager.cs)）：每关拿到黄金钥匙后永久写入 `BF_MaxUnlockedStage`（`PlayerPrefs`），后续关卡即使阵亡重试也**无需重打已通过的关卡**。
- **极简流程**：已移除旧假匹配、4 人小队栏、右下角旧地图卡片与大厅人称切换按钮；左下角仅保留玩家昵称设置，点地图区域高亮 → 点右下角 **开始行动** → 弹出 **选择出战角色**（当前为 **试用角色** + 2 个预留干员槽位）→ 点 **确认出击** 直接开打。
- **默认第一人称**：进入局内默认 FPP 第一人称视角，电脑端按 `V` 随时切换第三人称。

### 1.2 爆破铁门 → 守卫拆弹攻防 → 夺取黄金钥匙（[VaultObjective.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Match/VaultObjective.cs)、[StageCampaignManager.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Match/StageCampaignManager.cs)）
- 每关在固定广场生成一座带**冲天金色信标光柱**的 3D 装甲铁门保险库（内部悬浮旋转 **3D 黄金钥匙**），右上角圆形小地图同步显示**亮金色目标信标点**（超距贴边指方向），彻底杜绝找不到最后一个敌人。
- 靠近铁门（`<= 3.8m`）弹出橙色 **`安装炸弹（炸开铁门）`** 按钮（PC 按 `F` 或点按，手机直接点按）。
- 安装 C4 后进入 **25 秒倒计时**，本关全部存活守卫立即通过 `BotAIController.SetPriorityObjective` 全速冲向铁门拆弹（若安包前场上守卫 `< 4` 人会自动增援 3 名拆弹守卫）。
- 守卫靠近炸弹（`<= 2.9m`）开始 **4.5 秒拆弹**，顶部亮起红色拆弹警报条；击退/击杀中断拆弹，若被拆完则炸弹失效需重新安装。
- 倒计时归零炸开铁门（震伤门口 7.5m 内敌军），走入铁门自动拾取黄金钥匙 → 永久解锁并推进下一关，集齐 5 关即宣告行动胜利。

### 1.3 四形态共享能量武器 & 蜂医自疗（[CombatFormController.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Weapons/CombatFormController.cs)、[ActionSkillHud.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/UI/ActionSkillHud.cs)）
- 右下角王者荣耀风格弧形布局：普攻大圆 + 3 个技能小圆（一技能 `[Q]` 切换 **近战刀 / 突击步枪 / 压制炮筒 / 远程狙击** 四形态；二、三技能为试用角色预留空圆圈）+ 右手拇指区 **蜂医自疗血包键 `[E]`**。
- 四形态共享 **1500 点能量**（近战 `0` / 突击 `1` / 远程 `10` / 压制 `25`），地图刷新可吸收 [EnergyOrb.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Loot/EnergyOrb.cs) 能量球与 [MedSupplyStation.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Loot/MedSupplyStation.cs) 医疗补给装置，敌人阵亡亦掉落能量球。

### 1.4 双端同步操控与 UI 封装
- **单代码库双端同步**：PC 桌面端纯键鼠且完全隐藏触屏按键；Android 真机自动启用 [MobileTouchOverlay.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/UI/MobileTouchOverlay.cs)（左半屏大号浮动摇杆 + 右半屏划屏转视角 + 开镜/跳跃/视角/地图/暂停）。
- **公共 UI 封装**（[UiKit.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/UI/UiKit.cs)）：统一封装 `UiDocumentHandle`（自动管理 `UIDocument`、`ScaleWithScreenSize 1280×720`、`PanelTextSettings`、SDF 字体与销毁）及 `UiKit` 控件工厂。
- **已清理的废弃旧吃鸡代码**（共删除 ~3,160 行，经 GUID 审计零 Missing Script）：已删除 `InventorySystem.cs`、`AirdropPlaneController.cs`、`BotAirdrop.cs`、`WorldLootSpawner.cs`、`WorldLootItem.cs` 与根目录空 `TownMapGenerator.cs`；同时移除了局内大地图的 `车` 字载具标记与局内二次 `开始游戏` 弹窗。

---

## 2. 安卓真机环境与快速打包配置（已全部配通）

- **已连测试手机**：红米 `2510DRK44C`（`adb` 序列号 `769b4ea8`，纯 64 位 `arm64-v8a`，不支持 32 位 Mono，必须使用 **IL2CPP + ARM64**）。
- **本机已配齐的完整安卓工具链**（大体积工具已全部装在 G 盘避免占 C 盘）：
  - Unity Android Build Support：`C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Data\PlaybackEngines\AndroidPlayer`
  - **JDK 17 (`17.0.21.1` 64-Bit)**：`G:\2.battlefield3d\tools\jdk-17`
  - **Android SDK**（含 `cmdline-tools 21.0`、`cmake 3.22.1`、`platform-tools`、`build-tools 36.0.0`）：`C:\Users\26320\AppData\Local\Android\Sdk`
  - **Android NDK r27c (`27.2.12479018`)**：`G:\2.battlefield3d\tools\android-ndk-r27c`
  - **防 IL2CPP 裁剪物理组件**：已创建 [link.xml](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/link.xml) 保留 `UnityEngine.PhysicsModule`。
- **快速迭代打包方式**：
  1. 在 Unity 菜单点一次 **`Tools → Prepare Android Build Settings`**（[AndroidBuildHelper.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Editor/AndroidBuildHelper.cs) 会自动配好 `ARM64 + IL2CPP OptimizeSize + Development Build`）；
  2. 首次打一次 **`Build And Run`** 建立开发底包后，后续只改 C# 脚本时直接点 **`Patch And Run`**（30~60 秒即可增量推到手机）。

---

## 3. 踩坑记录与重要防回归底线

1. **严禁停用 `MatchSystems` 或场景 `Player` 物体**：
   - `TownMap_Whitebox.unity` 中 `MatchManager` 和 `SafeZoneController` 挂在同一个 `MatchSystems` 物体上 → 禁用缩圈只能 `sz.enabled = false`，不能 `SetActive(false)`；
   - `BattlefieldGame.Boot()` 监听 `SceneManager.sceneLoaded`，只禁用 `TownPlayDriver.enabled = false` 而不停用 `Player` 本体，否则安卓端找不到 `Player` 与 `CharacterController` 会导致人物无法移动。
2. **安卓真机严禁回退读取 PC `Mouse X / Mouse Y`**：
   - Unity 默认 `simulateMouseWithTouches = true`，[MobileTouchInputSource.cs](file:///g:/2.battlefield3d/unity/Battlefield3D/Assets/Scripts/Core/Input/MobileTouchInputSource.cs) 在 `Application.isMobilePlatform` 下严禁回退调用 `DesktopInputSource` 的鼠标轴/键，否则拖动左手摇杆或多指操作会导致视角乱飞。
3. **保留 `SafeZoneController.cs` 脚本文件**：
   - 该脚本序列化挂在 `TownMap_Whitebox.unity` 的 `MatchSystems` 上，保留文件但运行时禁用可保证零 Missing Script。
4. **场景与手感锁定**：
   - 严禁改动 `Assets/Prefabs/Player.prefab` 的 `CharacterController` 物理参数，也严禁重跑 `TownMapGenerator` 覆盖 109 栋建筑与 650m 地形。

---

## 4. 新对话建议推进方向

1. **双端实测验证新主地图与 5 关爆破取钥流程**：在 PC Editor 与红米真机验证 1~5 关的铁门位置、守卫寻路拆弹节奏、第一人称手感与解锁存档（解锁第 2 关后阵亡不重打第 1 关）。
2. **丰富角色与技能系统**：为「试用角色」或新增的第 2/3 名干员实装右下角 **二技能、三技能**（如烟雾掩护/护盾/加速/扫描透视等），并在大厅角色选择弹窗接入切换逻辑。
3. **视听反馈打磨**：补充 C4 滴答倒计时音效、炸门爆破音效/碎片特效、拾取黄金钥匙音效与击杀反馈，以及局内载具是否保留/隐藏的最终取舍。
4. **进一步代码收口**：如需将 `PauseMenuController.cs`、`TacticalFullMap.cs`、`DeathScreenController.cs` 也统一迁至 `UiDocumentHandle / UiKit`，可按需分步收口。
