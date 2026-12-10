# Battlefield3D — Project Architecture & Engineering Guardrails (`AGENTS.md`)

> 适用范围：所有开发者、自动化脚本与 AI 编程助手必须严格遵守本规范。本项目基于 **Unity 6 (`6000.6.12f1`)**，离线环境且未安装 `com.unity.ugui`，全工程 UI 均采用内置 **`UnityEngine.UIElements`（UI Toolkit）** + 纯自绘 `VisualElement` 控件。

---

## 1. 重构后工程目录结构

```text
g:/2.battlefield3d/
├── AGENTS.md                              # 架构基准与底线规范（本文件）
├── HANDOFF.md                             # 项目进度与交接文档
├── native/                                # C++ 原生仿真核心（bfsim_v2.dll, MAX_SOLID = 8192）
└── unity/Battlefield3D/
    └── Assets/
        ├── Data/
        │   ├── town_layout.json           # 海岛城镇 109 栋建筑与路网配置
        │   ├── TownNavMesh.asset          # 预烘焙导航网格
        │   └── Weapons/                   # WeaponData ScriptableObject 资产
        ├── Art/
        │   ├── Terrain/                   # 650x650 TerrainData 与 3 层哑光 TerrainLayer
        │   └── Whitebox/                  # 哑光白盒与环境材质（Smoothness <= 0.08）
        ├── Shaders/
        │   └── BfBoxMap.shader            # 三平面世界坐标建筑贴图着色器（含 INTERNAL_DATA）
        ├── Prefabs/
        │   ├── Player.prefab              # 玩家预制体（严禁改动 CharacterController 尺寸与手感）
        │   ├── AI/Bot_Soldier.prefab      # 战术 AI 预制体
        │   ├── Buildings/                 # 10 类建筑预制体（含 1.5m 地基底座）
        │   └── Weapons/                   # 标准化武器预制体
        ├── Plugins/x86_64/bfsim_v2.dll    # C++ 仿真动态库
        ├── Resources/
        │   ├── Characters/                # soldier.fbx（67 根 mixamorig 骨骼）
        │   ├── Fonts/                     # NotoSansCJKsc-Bold.otf（思源黑体 Bold 全局字体）
        │   ├── Guns/                      # 9 把低模武器 OBJ + uv_palette.png
        │   ├── Vehicles/                  # 4 类可驾驶载具 3D 模型（SUV/轿跑/警车/皮卡）
        │   └── Textures/Vehicles/         # Poly Haven CC0 运输机/载具/降落伞贴图
        ├── Scenes/
        │   ├── MainMenu.unity             # 战前大厅场景（Build Index 0）
        │   └── TownMap_Whitebox.unity     # 650m×650m 环山海岛城镇主场景（Build Index 1）
        └── Scripts/
            ├── Core/                      # 全局配置、上下文缓存、通用组件与底层桥接
            │   ├── Input/                 # 跨平台统一输入抽象层
            │   │   ├── IInputSource.cs    # 标准输入接口
            │   │   ├── DesktopInputSource.cs
            │   │   ├── MobileTouchInputSource.cs
            │   │   └── InputRouter.cs     # 运行时 PC/移动端无缝路由调度
            │   ├── GameSettingsManager.cs # PlayerPrefs 持久化设置单例
            │   ├── GameFontProvider.cs    # 全局 SDF 矢量字体提供器
            │   ├── MatchContext.cs        # 零 GC 战局引用上下文（替代热循环 Find/Camera.main）
            │   ├── IDamageable.cs         # 统一受击接口
            │   ├── HealthComponent.cs     # 生命值、受击反馈与护甲减伤钩子
            │   ├── TeamComponent.cs       # 阵营编号与零 GC 活跃注册表 TeamComponent.AllActive
            │   ├── BattlefieldGame.cs     # 游戏主控、C++ 桥接与空降/下车地面移动接管
            │   ├── BfNative.cs            # bfsim_v2.dll P/Invoke 绑定
            │   └── VisualLook.cs          # 场景材质视觉与 SoldierAnim 骨骼动画
            ├── Player/                    # 玩家移动与第一/三人称视角
            │   ├── PlayerInput.cs
            │   ├── PlayerLook.cs
            │   ├── PlayerMovement.cs
            │   ├── TownPlayDriver.cs      # 保留与既有 Prefab/生成器兼容
            │   └── PerspectiveController.cs # FPP/TPP 切换、SphereCastNonAlloc 防穿墙
            ├── Weapons/                   # 四形态共享能量武器与射击系统
            │   ├── WeaponData.cs          # 武器 ScriptableObject 定义
            │   ├── WeaponController.cs    # 既有武器与准星/动画兼容层
            │   ├── CombatFormController.cs # 近战/突击/压制/远程四形态共享 1500 能量 + 蜂医自疗
            │   └── WeaponSway.cs          # 弹簧阻尼后坐力与呼吸微晃
            ├── Loot/                      # 地图补给与模型目录（已移除旧吃鸡捡枪/背包系统）
            │   ├── LootCatalog.cs         # 武器 3D 模型与机瞄构造目录
            │   ├── EnergyOrb.cs           # 地图能量球（吸收补充共享能量）
            │   ├── MedSupplyStation.cs    # 地图医疗补给装置（补充血包）
            │   └── LootSupplyCrate.cs     # 敌人阵亡掉落能量球
            ├── AI/
            │   └── BotAIController.cs     # 守卫战术 AI（支持炸弹安放后全速冲锋拆弹）
            ├── Match/                     # 两关制爆破取钥闯关流程与载具
            │   ├── MatchManager.cs        # 战局生命周期、玩家绑定与结算界面
            │   ├── StageCampaignManager.cs # 两关制南/北半区封锁、铁门与守卫波次管理
            │   ├── VaultObjective.cs      # 3D 装甲铁门、C4 25s 倒计时、4.5s 守卫拆弹与黄金钥匙
            │   ├── SafeZoneController.cs  # 保留场景序列化兼容（闯关模式运行时禁用）
            │   ├── VehicleController.cs   # 可驾驶载具控制、地形贴地与防穿墙跟随相机
            │   └── VehicleSpawner.cs      # 全岛可驾驶载具刷新器
            ├── UI/                        # 独立 UIDocument 界面层（统一 ScaleWithScreenSize 1280×720）
            │   ├── UiKit.cs               # 公共 UiDocumentHandle 生命周期与纯自绘控件工厂封装
            │   ├── MainMenuController.cs  # 战前大厅（直接开始行动，无假匹配，支持玩家改名）
            │   ├── CombatHud.cs           # 准星、顶部指南针、右上角圆形小地图（含铁门金色信标）
            │   ├── ActionSkillHud.cs      # 左上角血/能量/目标卡、右下角 MOBA 技能轮、炸弹/拆弹条与安装键
            │   ├── TacticalFullMap.cs     # M 键 650m 实景可缩放大地图
            │   ├── PauseMenuController.cs # Esc / P / 触屏暂停与实时灵敏度设置菜单
            │   ├── DeathScreenController.cs # 阵亡与结算覆盖层
            │   └── MobileTouchOverlay.cs  # 安卓移动端双拇指浮动大摇杆与划屏转视角（PC 禁用）
            └── Editor/                    # 编辑器生成、安卓快速配置与完整性校验工具
                ├── TownMapGenerator.cs    # 城镇地形生成器（禁止随意重跑覆盖成品场景）
                ├── AndroidBuildHelper.cs  # Tools/Prepare Android Build Settings（ARM64 + 开发快编）
                ├── CharacterImportFix.cs  # 角色贴图自动提取
                ├── CombatSetupEditor.cs
                ├── LobbyAndMatchSetupEditor.cs
                └── ProjectIntegrityValidator.cs # Tools/Validate Project Integrity 一键体检
```

---

## 2. 必须严格遵守的工程底线规范

1. **严禁破坏既有移动手感、关卡与序列化 GUID**：
   - 严禁改动 `Assets/Prefabs/Player.prefab` 现有的 `CharacterController` 碰撞体尺寸、移动/爬坡/下蹲防卡头物理参数。
   - 严禁重新生成或改动 `Assets/Scenes/TownMap_Whitebox.unity` 中已完成的 109 栋建筑布局与 650m × 650m 环山海岛 `Terrain`。
   - 移动脚本或资产时必须连同 `.meta` 文件一并移动，重命名 `[SerializeField]` 字段必须加 `[FormerlySerializedAs("旧字段名")]`。
   - 严禁重构或覆盖 `CombatHud.cs` 既有战斗 HUD 布局；新增 UI 必须作为独立 `UIDocument` 并使用纯自绘 `VisualElement` + `GameFontProvider.CreateSdfFont()`。
2. **移动端零 GC 与物理性能规范**：
   - 全工程**禁用复杂 `MeshCollider`**，统一使用简化 `BoxCollider` / `CapsuleCollider`（地形使用单张 `TerrainCollider`）。
   - 所有白盒材质保持哑光质感（`Smoothness / Glossiness <= 0.08`，水面 `sea.mat` 除外）。
   - `Update()` / `FixedUpdate()` 热循环中**禁止**调用 `Physics.RaycastAll` / `SphereCastAll` / `OverlapSphere`（必须使用预分配数组的 `*NonAlloc` 版本），**禁止**调用 `FindObjectOfType` / `FindObjectsByType` / `Camera.main`（必须通过 `MatchContext` 或 `TeamComponent.AllActive` / `WorldLootItem.AllItems` / `VehicleController.AllVehicles` 零 GC 静态注册表获取）。
3. **跨平台输入解耦与事件通信契约**：
   - 所有玩法与 UI 快捷键必须统一通过 **`InputRouter.Current`（`IInputSource`）** 读取，严禁在业务脚本中新增零散 `UnityEngine.Input.GetKey*` 硬编码；同时保留所有独立公共方法供触屏按钮或外部系统直接调用。
   - 核心事件契约：
     - `GameSettingsManager.OnSettingsChanged` → 驱动音量、画质与 `MobileTouchOverlay` 显隐无缝切换；
     - `MatchManager.OnMatchStatsUpdated(MatchStatsSnapshot)` → 推送存活人数/小队数/淘汰数至 `CombatHud`；
     - `SafeZoneController.OnSafeZoneUpdated(SafeZoneSnapshot)` → 推送阶段倒计时与安全区白/蓝圈至 `CombatHud` 与 `TacticalFullMap`；
     - `WeaponController.OnHitMarker(bool)` & `OnWeaponsChanged` → 驱动命中反馈与背包武器面板刷新；
     - `HealthComponent.DamageMitigationHook` & `OnDied` → 驱动头盔/防弹衣减伤与击杀/战利品盒掉落。
4. **一键健康检查**：
   - 每次大改后在 Unity 菜单栏运行 **`Tools/Validate Project Integrity`** 检查 Missing Script、违规 `MeshCollider` 与异常反光材质；如需一键清理 Prefab 残留空脚本可运行 **`Tools/Clean Missing Scripts In Prefabs`**。
