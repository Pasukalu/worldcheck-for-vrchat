# WorldCheck for VRChat

**给世界作者的本地发布前检查器** · 1.4.0 审阅版 · [English guide](Documentation~/English.md)

在 Unity 里扫描**当前活动场景**，得到能点回 Hierarchy 的检查结果。它查的是「这张地图在编辑器里有哪些值得先处理的问题」，不是「平台一定会准许上传」或「头显一定不卡」。没有账号、网络请求、遥测、付费 API 或自动修复。包只包含 Editor 程序集，不进入玩家端。

## 三分钟体验

1. 在 Creator Companion 创建或打开一个 **Worlds** 项目，先确认官方 Worlds SDK 自身能编译。目标 Unity **2022.3**；[VRChat 当前 Unity 版本](https://creators.vrchat.com/sdk/upgrade/current-unity-version/)页面列出 **2022.3.22f1**，请以你安装的官方 Worlds 模板为准。包声明 Worlds SDK 3.x（最低 3.7 是声明范围，不代表所有历史小版本均已实测）。
2. **ZIP 安装**：解压至项目的 `Packages/com.pasukalu.worldcheck/`，让 `package.json` 位于该目录第一层，避免重复套目录。没有把整个项目发给 WorldCheck。替代：在已有 Worlds SDK 的项目里，Unity **Window → Package Manager → + → Add package from tarball** 选择配套 `.tgz`。**选其中一种，不要两种都装。** VPM 依赖元数据不等于已发布 VCC 在线仓库，不需要添加第三方源。
3. Unity 完成重新编译后，打开 **Tools → WorldCheck → World Inspector**，确认窗口中的活动场景名称。PC 游玩或 PICO 串流 PCVR 选 **PC / PCVR**；只针对 Android 独立构建才选 **Android**。这个按钮只换预算，**不会切换构建目标或导入设置**。
4. 点击 **扫描当前场景**，选择 Error、Warning 或 Info，再输入规则 ID、对象路径或消息关键词。点 **定位** 选中单个对象，或点 **选中匹配对象** 批量选中当前场景内仍有效的对象，重复对象只选一次。切换活动场景会清空结果。编辑场景后重新扫描。点 **导出完整报告 HTML + JSON** 选文件夹，筛选只影响显示和选择，完整结果写入全新子目录，默认不上传、不覆盖旧报告。内容包含场景名称、对象层级和字段名称，公开前先检查。
5. 没有合适的测试地图？先保存或关闭未命名场景，再选 **Tools → WorldCheck → Open unsaved demo scene**。会**显式新建并激活**一个未保存的附加示例场景，不改之前打开的世界。扫描应见 **WC001**（无场景描述器）、**WC010**（演示对象缺 Mesh），可用定位按钮找到示例对象。关闭示例场景且不保存即可。
6. 想卸载：ZIP 安装只需删除该包目录，TGZ 安装则在 Package Manager 移除。默认扫描不写入场景、Prefab、材质或导入设置。

## 资源引用

扫描后展开 **资源引用**，按资源名或资源路径搜索，勾选 **仅显示多个对象共用的资源** 可以找出影响多个对象的资源。每页 10 项，可翻页查看全部结果。

- **网格**按所有渲染器实例的三角形总数排序。例如，80 个对象共用一张 500 三角形的网格，列表会显示 80 个对象、合计 40,000 三角形。所有 LOD 都计入，实际同屏数量需要在运行时确认。
- **材质、贴图**按引用对象数排序。重复材质槽、多个材质引用同一贴图时，同一个 GameObject 只计一次。同名但不同的资源分开列出。
- 点击 **选中资源** 查看资源，点击 **选中引用对象** 在 Hierarchy 中批量选择。数量来自上次扫描，选择前会剔除已删除、已停用、移出当前场景或已解除引用的对象。新增引用需要重新扫描。

只统计本次扫描覆盖的活动渲染器及材质直接引用的贴图。动态赋值、材质属性块和其他场景中的引用不在此清单内。清单只在窗口中显示，不改动资产或导出格式。

## 性能热点

扫描后展开 **性能热点**。即使没有超过预算，也能查看每类前 10 项。点击 **定位对象** 在 Hierarchy 选中对象。编辑场景后请重新扫描。

| 分类 | 排序与定位 |
| --- | --- |
| 模型 | 按活动渲染器实例的三角形数降序，包含蒙皮网格和所有 LOD。共享网格按实例分别计入。百分比的分母是整个场景统计到的三角形总数。 |
| 贴图 | 按宽高中较长的一边降序，同一贴图只列一次。超过本次扫描预算时标记“超预算”。显示首个引用对象、材质和属性名，也可点击 **选中贴图** 直接查看贴图。 |
| 灯光 | 只列活动且启用的实时和混合灯。先看有阴影的点光源，再看其他有阴影的灯，最后看无阴影的灯。 |

热点是静态排查线索。贴图尺寸无法直接换算为显存占用，灯光顺序也没有测量 GPU 耗时。热点列表仅在窗口显示，独立于问题筛选和忽略规则，不写入导出报告，也不参与构建拦截。

## 复扫对比

在同一活动场景中，保持平台、预算、探测深度和忽略规则不变，编辑对象后再次点击 **扫描当前场景**。例如，给两个缺少网格的渲染器补齐网格后，若没有其他变化，面板会显示 **WC010 −2**。点击 **查看当前结果** 会替换现有筛选，列出本次扫描中该规则的结果。

对比只统计每条规则的净增减。一个问题消失、另一个同类问题出现时，数量可能不变。切换场景、平台或更改扫描设置后，首次扫描建立新基准。对比仅在窗口中显示，导出文件仍保留本次完整扫描。

## 哪些结论可以信

| 范围 | 做法 | 不做什么 |
| --- | --- | --- |
| 场景结构 | 核对活动且启用的 World Descriptor，检查丢失脚本、可见序列化字段中的断引用；忽略 EditorOnly 子树 | 未赋值的可选字段不等于 Missing；动态生成的内容不可见 |
| 出生点、座位 | 检查显式空出生槽、重生高度、跨场景引用；向下探测同一场景内活动且非 Trigger 的碰撞体 | 无命中只是提醒。单条射线不能判断胶囊能否站稳、碰撞层矩阵、头顶净空、移动平台、Udon 传送或真实上下座 |
| 资产、灯光 | 渲染器网格、子网格和材质槽、材质着色器、真实/混合灯、阴影、反射探针等 | 只看当前编辑器中加载的资源，不预测另一平台的 shader 变体或贴图尺寸 |
| 性能 | 活动渲染器逐实例求三角形数，所有 LOD 都计入；材质/材质直接引用贴图按对象去重；粒子数按配置容量估计 | 不等于同屏三角形、draw call、显存占用、发射粒子数或 FPS，不是 VRChat 平台硬限制 |
| Udon / 多人 | 清点活动 Udon 和 VRCObjectSync 组件，超过作者预算仅提醒 | 不执行 Udon，不读取私有字节码，不能判断同步正确、所有权、晚加入或网络拥堵 |

[规则目录与默认预算](Documentation~/Rules.md) · [独立验收方法](Documentation~/Verification.md)。初次上手建议就选一张自己的 PCVR 地图：先修真实结构错误，再在头显里复查警告，不需要把每条建议都清零。

## 可选构建门禁及团队 CI

**门禁默认关闭。** 在插件窗口显式开启后，VRChat SDK 请求构建世界时才扫描，只有 **WC001 / WC002** 会阻止；Avatar 构建不受影响。插件扫描异常会提示「未完成」但不会拦构建。这个 EditorPrefs 选项按当前机器和项目隔离，需要团队强制时请用 CI。预算改动仅当前窗口有效，点「保存本机设置」再持久化。非阻断规则可用逗号分隔的 ID 排除。

已有合法 Unity Editor、许可及 Worlds 项目的 CI 可以用（Windows/macOS 将 Unity 路径和目录换成实际值）：

```sh
"/path/to/Unity" -batchmode -nographics -projectPath "/work/MyWorld" \
  -executeMethod WorldCheck.Editor.Batch.Run -wcScene "Assets/Scenes/World.unity" \
  -wcPlatform PC -wcOutput "/work/artifacts" -logFile -
```

**0** 扫描完成、没有阻断项（可有警告）；**1** 扫描完成且有 WC001/WC002；**2** 参数、配置、场景或执行出错。若 Unity 进程在执行入口前就许可或编译失败，退出码由 Unity 决定，CI 还应确认产生新的 `WorldCheck-*/report.json`。用 `-wcConfig /path/to/budget.json` 传同平台配置（见 `Documentation~/android-budget.json`）；指定 Android 实际资源检测还需你在 Unity 切换好目标，CI 亦可用 Unity 的 `-buildTarget Android`。本工具不启动 VRChat、不构建或上传世界。

## 真机验收，别跳过

PC ↔ PICO 串流地图先看 PC 档：在 VRChat SDK 本地 Build & Test 检查出生、站姿/坐姿、跌落重生、菜单手柄和指向交互。用两个客户端测试进房、所有权交接、晚加入后的状态；再在目标设备记录实际帧时间、镜子/粒子密集区域的峰值。Android 独立包请在相应平台真机上另测。

独立社区工具，非 VRChat 官方出品、认证或背书。且无公开托管或自动发布步骤。


## 开源与后续开发 / Open source

MIT 许可适用于本仓库原创工具源码和文档；不包含 VRChat SDK、Unity 或任何第三方世界素材。此版本由 AI 辅助开发，已在 Windows 的 Unity 2022.3.22f1c1 与 Worlds SDK 3.10.7 工程中编译并通过 EditMode 测试。尚未验证国际版编辑器、SDK Build & Test、ClientSim、多人联机或头显。Codex 或其他贡献者请先阅读 [AGENTS.md](AGENTS.md) 和 [验收说明](Documentation~/Verification.md)。

```sh
git clone https://github.com/Pasukalu/worldcheck-for-vrchat.git
cd worldcheck-for-vrchat
sh Tools~/test-core.sh
python3 Tools~/pack.py /path/to/artifacts
```

可下载打开 [合成示例报告 HTML](Documentation~/Sample-report.html)；它不来自真实地图。
