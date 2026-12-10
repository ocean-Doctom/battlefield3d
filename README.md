# Battlefield3D (Unity)

Unity 6 (`6000.6.12f1`) 第一人称枪战项目，采用 **C++ 原生仿真核心 + Unity 渲染/场景** 架构。

## 目录结构

```text
2.battlefield3d/
├── unity/
│   └── Battlefield3D/          # Unity 工程根目录（在 Unity Hub 中打开此目录）
│       ├── Assets/
│       │   ├── Data/           # 城镇关卡配置（town_layout.json）
│       │   ├── Editor/         # 地图与地形生成器（TownMapGenerator.cs）
│       │   ├── Art/            # 地形资产、白盒材质与贴图
│       │   ├── Prefabs/        # 建筑与玩家预制体
│       │   ├── Plugins/x86_64/ # 原生仿真库（bfsim_v2.dll）
│       │   ├── Resources/      # 枪械、角色、家具等模型资源
│       │   ├── Scenes/         # 关卡场景（TownMap_Whitebox.unity）
│       │   ├── Scripts/        # 游戏主控、输入、视角与原生桥接脚本
│       │   └── Shaders/        # 自定义着色器
│       ├── Packages/
│       └── ProjectSettings/
├── native/                     # C++ 仿真核心源码（bfsim_v2.dll）
│   ├── include/bfsim.h
│   ├── src/bfsim.cpp
│   ├── CMakeLists.txt
│   └── build.ps1               # 一键编译 DLL 到 Unity Plugins 并执行自检
└── models/                     # Blender 源文件、原始模型与资源处理脚本
```

## 常用操作

- **打开项目**：在 Unity Hub 中打开 `unity/Battlefield3D`，主场景为 `Assets/Scenes/TownMap_Whitebox.unity`。
- **重新生成城镇地图**：修改 `Assets/Data/town_layout.json` 后切回 Unity 自动重建，或点击菜单 **`Tools -> Generate Town Map`**。
- **重新编译原生仿真库**：在根目录运行 `powershell -ExecutionPolicy Bypass -File native\build.ps1`。
