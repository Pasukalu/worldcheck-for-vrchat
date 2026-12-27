# WorldCheck for VRChat

**给 VRChat 世界作者的发布前检查器** · 0.2.0-preview.1 预发布候选版 · [English guide](Documentation~/English.md) · [更新记录](CHANGELOG.md)

改了地图，想在戴上头显前找出漏配的对象？WorldCheck 只读扫描 Unity 的**当前活动场景**。你可以从一条警告跳回 Hierarchy，改完再扫，把前后两份报告留给合作者。它只在编辑器中运行；不需要账号，不上传地图，也不会自动修复场景。

**还没装 Unity？** [先看一份合成报告，认识该修哪条警告](Documentation~/Read-a-report.md)。它用的是虚构月台的数据，不是实际地图或头显测试。

## 安装到已有的 Worlds 项目

- 从一个能编译的 **VRChat Worlds** 项目开始；第一次做地图，先用 [Creator Companion](https://vcc.docs.vrchat.com/) 配置项目。此版面向 Unity 2022.3 和 Worlds SDK 3.x；Unity 补丁版本以 [VRChat 官方说明](https://creators.vrchat.com/sdk/upgrade/current-unity-version/) 为准。
- 在本仓库选择 `release/0.2.0-preview.1` 候选分支，再点 **Code → Download ZIP**，解压到**项目外**的固定目录。在 Unity 打开 **Window → Package Manager → + → Add package from disk**，选解压目录中与 `Editor/` 同级的 `package.json`，等待编译。保留该目录：[Unity 会从这个位置加载包](https://docs.unity3d.com/2022.3/Documentation/Manual/upm-ui-local.html)。
- 开发者可以在本机生成并核验 [VCC 预览安装包](Documentation~/Distribution.md)（未发布在线仓库）。候选包本身仍需完成 [独立验收](Documentation~/Unity-Acceptance.md)。
- 已经有用本仓库脚本打包的 `.tgz`？可改用 **Add package from tarball**，不必再装源码。不要同时装两份。第一次建议用空白或可丢弃的 Worlds 项目。

## 三分钟：看到问题，定位对象，再看它消失

安装完成后再开始这三步，不需要头显、私人地图或 VRChat 客户端：

1. 如果已有未保存的新场景，请先由你自己保存，或确认不需要后手动关闭；不要在 Prefab 模式中开始。在 Unity 的**编辑模式**点 **Tools → WorldCheck → Open unsaved demo scene**。它会新建并激活一个未保存的附加场景，同时打开检查窗口；原场景仍在。选 **PC / PCVR**，保持可选构建拦截关闭，点 **扫描当前场景 / Scan active scene**。
2. 在过滤栏输入 **WC010**，点结果的 **定位**。Hierarchy 应选中 **Demo_EmptyMesh**：它有渲染器却没有网格。在这个临时场景里，仅删除这个空演示对象，再扫一次。**WC010 应消失**；清空过滤条件，**WC001 应仍在**，因为示例故意没放 World Descriptor。这两条的变化比「零警告」更能说明扫对了场景。
3. 用窗口的 **导出完整报告 / HTML + JSON** 按钮选本地目录，打开新建的 `WorldCheck-…/report.html`。关掉**示例场景**时不保存。切回自己的地图，从 **Tools → WorldCheck → World Inspector** 确认活动场景，再扫描。串流到 PICO 的 PC 世界选 PC；Android 独立构建才选 Android。选择档位只换检查预算，不会切换构建目标。修改场景或预算后需要重新扫描，筛选和分页只影响界面，不删减导出报告。

导出是**整个扫描结果**，不是当前过滤后的几行。`report.html` 给人读，`report.json` 给脚本读。每次导出新建目录；两者都可能包含真实地图名和层级路径，发给别人前请先检查。

## 我已经有 SDK 或 VRWorld Toolkit，还需要它吗？

- **要本地试玩或上传**：用 [VRChat SDK 的 Build & Test / 发布流程](https://creators.vrchat.com/worlds/creating-your-first-world/)。WorldCheck 不验证上传资格，也不能测 FPS、控制器手感或多人同步。
- **要比较上次 Windows / Android 构建统计，或批量改贴图导入设置**：[VRWorld Toolkit](https://github.com/oneVR/VRWorldToolkit#main-features) 已提供这些编辑器工具，也能检查常见问题，不需要为此换工具。
- **要把一次场景检查交给队友复查，或在 CI 对同一张场景重复检查**：WorldCheck 提供可定位的规则 ID、独立 HTML、机器可读 JSON 和批处理退出码。可以只用这部分，不开启构建拦截。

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

**门禁默认关闭。** 在插件窗口显式开启后，VRChat SDK 请求构建世界时才扫描，只有 **WC001 / WC002** 会阻止；Avatar 构建不受影响。只有能明确定位到一个已加载的编辑场景才启用门禁；若加载了多个场景、处于 Prefab 模式或无法确定世界场景，会提示并放行，由 SDK 自己验证；扫描异常亦放行。这个 EditorPrefs 选项按当前机器和项目隔离，需要团队强制时请用 CI。预算改动仅当前窗口有效，点「保存本机设置」再持久化。非阻断规则可用逗号分隔的 ID 排除。

已有合法 Unity Editor、许可及 Worlds 项目的 CI 可以用（Windows/macOS 将 Unity 路径和目录换成实际值）：

```sh
"/path/to/Unity" -batchmode -nographics -projectPath "/work/MyWorld" \
  -executeMethod WorldCheck.Editor.Batch.Run -wcScene "Assets/Scenes/World.unity" \
  -wcPlatform PC -wcOutput "/work/artifacts" -logFile -
```

**0** 扫描完成、没有阻断项（可有警告）；**1** 扫描完成且有 WC001/WC002；**2** 参数、配置、场景或执行出错。若 Unity 进程在执行入口前就许可或编译失败，退出码由 Unity 决定，CI 还应确认产生新的 `WorldCheck-*/report.json`。用 `-wcConfig /path/to/budget.json` 传同平台配置（见 `Documentation~/android-budget.json`）；指定 Android 实际资源检测还需你在 Unity 切换好目标，CI 亦可用 Unity 的 `-buildTarget Android`。本工具不启动 VRChat、不构建或上传世界。

## 真机验收，别跳过

PC ↔ PICO 串流地图先看 PC 档：在 VRChat SDK 本地 Build & Test 检查出生、站姿/坐姿、跌落重生、菜单手柄和指向交互。用两个客户端测试进房、所有权交接、晚加入后的状态；再在目标设备记录实际帧时间、镜子/粒子密集区域的峰值。Android 独立包请在相应平台真机上另测。

独立社区工具，非 VRChat 官方出品、认证或背书。


## 开源与后续开发 / Open source

MIT 许可适用于本仓库原创工具源码和文档；不包含 VRChat SDK、Unity 或任何第三方世界素材。此工具为 AI 辅助开发并经独立验收。硬化基线 `efffdd4`（0.1.0）在中国版 Unity 2022.3.22f1c1 与 Worlds/Base SDK 3.10.7 完成独立冷验收，22 项 EditMode 通过；后续主线快照 `2c95b45`（同为 0.1.0）完成增量重新编译验收，25 项 EditMode 全通过、批处理红/绿/无效输入及双格式报告通过。**这些结果属于精确 0.1.0 包，不是对本 0.2.0-preview.1 新包的 Unity 实测。** 本候选仅准备版本、文档和打包兼容性，尚未发布；国际版 Unity、实际 SDK 构建/客户端、界面交互与头显仍未验证。Codex 或其他贡献者请先阅读 [AGENTS.md](AGENTS.md) 和 [验收说明](Documentation~/Verification.md)。

```sh
git clone --branch release/0.2.0-preview.1 https://github.com/Pasukalu/worldcheck-for-vrchat.git
cd worldcheck-for-vrchat
sh Tools~/test-core.sh
python3 Tools~/pack.py /path/to/artifacts
```
