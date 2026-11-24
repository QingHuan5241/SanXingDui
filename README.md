# SanXingDui · 三星堆考古 VR 虚拟仿真教学系统

基于 VR 技术的三星堆考古虚拟仿真教学系统（毕业设计项目）。

## 环境

| 项 | 版本 |
|---|---|
| 引擎 | 团结引擎 2022.3.62t16（Tuanjie 1.10.4） |
| 渲染管线 | URP 14.2 |
| XR | OpenXR 1.14.4 + XR Interaction Toolkit 3.2.2 |
| 目标设备 | Quest 2（PCVR 串流，有线 Link 优先） |
| 脚本 | C# |

## 首次克隆（务必按顺序）

### 1. 装 Git LFS（只需一次）

```bash
git lfs install
```

### 2. 克隆仓库

```bash
git clone https://github.com/QingHuan5241/SanXingDui.git
cd SanXingDui
git lfs pull
```

> **如果不装 LFS 就克隆**，模型和贴图会变成几百字节的指针文件，Unity 里全部显示为粉色或空物体。

### 3. 用团结引擎打开

团结 Hub → 打开 → 选择仓库根目录（含 `Assets/`、`ProjectSettings/` 的那一层）。

首次打开会重建 `Library/`，耗时 5~15 分钟，属正常现象。

### 4. 配置 UnityYAMLMerge（解决场景/预制体冲突，每人一次）

找到团结引擎自带的合并工具，通常位于：

```
<团结引擎安装目录>\Editor\Data\Tools\UnityYAMLMerge.exe
```

在本仓库根目录执行（把路径换成实际路径）：

```bash
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver "\"C:/Program Files/Tuanjie/Editor/Data/Tools/UnityYAMLMerge.exe\" merge -p \"%O\" \"%A\" \"%B\" \"%L\" \"%P\""
```

验证是否生效：

```bash
git config --get merge.unityyamlmerge.driver
```

## 目录约定

```
Assets/
├─ _Project/              ← 本项目全部自制内容（前缀下划线，永远排最前）
│  ├─ Scripts/
│  │  ├─ Dig/             ← A：探方与挖掘
│  │  ├─ Flow/            ← B：关卡状态机与判分
│  │  ├─ UI/              ← C：界面与交互
│  │  ├─ Hall/            ← C：展馆系统的代码
│  │  └─ Core/            ← D：架构与数据
│  ├─ Art/                ← D：模型、材质、贴图、光照
│  └─ Scenes/             ← 主场景（只有 D 改）
├─ ThirdParty/            ← 第三方资源原样保留，不改
└─ _Dev_*.unity           ← 各自的开发自测场景，不进构建
```

## 文件归属（重要）

| 目录 / 文件 | 唯一负责人 |
|---|---|
| `Scripts/Dig/`、`Scripts/Trench/` | A |
| `Scripts/Flow/`、`Scripts/Judging/` | B |
| `Scripts/UI/`、`Scripts/Tools/`、`Scripts/Interact/` | C |
| `Scripts/Hall/`、`Scenes/05_Hall.scene` | C |
| `Scripts/Core/`、`Scenes/`（除展馆）、`Build/` | D |
| `Art/` | D |
| `ProjectSettings/` | A |

**改别人的文件前，先在群里说一声。**

## 分支约定

- `main` 永远可运行
- 每人一个短分支，最多活 2 天，做完立刻合回 `main`
- 每天下班前 `git rebase main` 一次
- 冲突谁写谁解，解不了就回滚重做

## 提交信息约定

```
[A] 高度场网格与顶点重建
[B] 布方关卡定向判定
[C] 工具栏切换逻辑
[D] 场景加载时序
```

前缀标识是谁的模块，方便回溯。

## 已知限制

- 团结引擎 + Quest 2 + OpenXR 的组合实测资料较少，串流链路需在第 3 天前验证通过
- 若团结引擎的 OpenXR 无法驱动 Quest 2，备选方案是切回 Unity 2022.3 LTS（成本约半天）
