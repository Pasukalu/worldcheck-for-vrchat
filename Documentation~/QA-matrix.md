# WorldCheck for VRChat：验收矩阵

这是一份**规格与可复验用例**，并非宣称每条都在 Unity 或头显上跑过。实际执行范围见[独立验收记录](Verification.md)，其中 0.1.0 的历史通过结果与本候选包的待验收状态分开记录。只扫描选定场景；对启用状态、非 EditorOnly 层级与资产可用性分别判断。未检查或 API 不可用必须明示，不能折算为通过率。

## 作者可复验的入口
1. 在 VCC 创建独立 Worlds 测试项目，选 [VRChat 支持的 Unity 版本](https://creators.vrchat.com/sdk/upgrade/current-unity-version/)；核对页列的是 2022.3.22f1。[官方 SDK 3.10.7 说明](https://creators.vrchat.com/releases/release-3-10-7/)确认这一代 SDK 仍用 2022.3，不要为了此包改用 Unity 6。
2. 根据 README 安装本地包。在空白场景打开 **Tools → WorldCheck → World Inspector**，扫描一次；加入 VRChat Scene Descriptor、出生点下加 BoxCollider，再次扫描；点击结果应能定位对象。观察 Fix 前后 WC001、WC007，但不要把测试场景保存为原地图。
3. 若安装为 testable package，Unity Test Runner → EditMode 选择 `Pasukalu.WorldCheck.Editor.Tests`；如果嵌入包的测试没显示，按 Unity Test Framework 的包测试说明在项目 `Packages/manifest.json` 的 `testables` 数组中加入本包的 `package.json.name`。用完可撤销。
4. 用同一场景分别执行 PC/Android 作者配置，检查指标定义和警告变化，不切换活动 build target、不更改场景资源。导出文件可以含本地对象/场景名，分享前由作者自行检查。
5. 手动进入 SDK Builder 看官方验证。安装、扫描、导出都不应该上传地图；未显式启用的自动拦截不能封锁原工作流。

## 本版 31 个判据（E = 明确结构错误，可选门禁；W = 诊断提示，不阻断；I = 信息/覆盖不足）
|ID|级别|证据 / 红转绿用例|不能据此得出的结论、误报/例外|
|---|---|---|---|
|WC001|E|活动目标世界场景无有效 descriptor；添加一个|普通非 VRC 关卡不适用。未知 SDK 必须与真正缺少对象区分|
|WC002|E|同一目标场景两个有效 descriptor；移除一个|不能把加载的另一个场景计入；分场景预览不是重复|
|WC003|W|现存物体的 MonoBehaviour 脚本槽失联；恢复脚本或清掉槽|只检查序列化场景，动态添加无法看；不应把对象的空普通字段算作缺脚本|
|WC004|W|ObjectReference 为空但仍有失联 ID；修复该引用|普通 None 是合法未填；没有可区分的残留 ID 时宁可漏报|
|WC005|W|显式 Spawns 列表中有 null 项；补齐或移除此项|空列表不算错误，默认使用 descriptor 位置|
|WC006|W|有效 spawn 的世界坐标 Y 不高于 RespawnHeightY；移高出生点|运行时传送/特殊玩法需实测，不自动修改|
|WC007|W|出生点向下指定深度找不到目标场景的可用实体碰撞体；加实心地板|触发器不能作地面；移动平台、运行时生成、掠过悬边均需实测。向下命中也不是可站立证明|
|WC008|W|椅子出口下同样未找到支撑；放置出口到平台上|车辆、水中或脚本退出可能有意；不是人体/动线仿真|
|WC009|W|启用渲染器有空的共享材质槽；恢复材质|运行时材质、定制渲染不一定坏；和 WC004 不同|
|WC010|W|MeshRenderer 没有有效 MeshFilter/Mesh（或相应 SkinnedMesh）；绑定网格|程序化网格可能后填。不是非 MeshRenderer 全部强制要网格|
|WC011|W|MeshCollider 未绑定网格；绑定碰撞网格|运行时赋值可能合理；不表示场景完全没有碰撞|
|WC012|W|MeshCollider 非 convex 且 attachedRigidbody 非 kinematic；相机/Unity 物理中核对后调整|静态或运动学物体不在此条件；不强制替换高精度网格|
|WC013|W|实际引用材质 shader 缺失或为 Unity 错误占位；恢复 shader|不是 Android shader 编译或实时 GPU 测试；还应实机核对|
|WC014|W|各启用网格实例三角形之和超过预算；禁用实例或提高作者预算|所有 LOD、不可见面可能也在内；不是每帧可见面、不是 FPS|
|WC015|W|非空共享材质去重数超过预算；重复使用相同材质后重测|不等于 draw call、pass 或批次数|
|WC016|W|引用材质纹理中最长边超预算；调整对应 importer 后复测|当前导入数据，不等于 Android/其他平台压缩显存；材质外动态纹理未覆盖|
|WC017|W|启用的 realtime/mixed 灯数超预算；改 baked 或禁用后复测|不是同时影响屏幕像素的灯数；混合光有不同模式|
|WC018|W|上述光源中开启实时阴影的数量超预算；改为无阴影|不代表实际屏幕覆盖或 GPU 成本|
|WC019|W|启用镜子数超预算；改为交互时开启|活跃镜组件不等于每帧可见镜面，也不证明镜像渲染正确|
|WC020|W|启用的 skinned renderer 数超限；降低或分时启用|每个 renderer 的骨骼、顶点及可见性有差异|
|WC021|W|粒子系统 maxParticles 之和超预算；下调上限|容量不是当前粒子数，也不是覆盖率|
|WC022|W|启用 AudioSource 数超预算；分时启用或提高预算|不是同时发声数，音频可由程序生成|
|WC023|W|启用 UdonBehaviour 数超预算；精简或分时启用|数目不能证明慢或持续同步；不可证明脚本状态|
|WC024|W|启用 VRCObjectSync 数超预算；移除不需同步的物体或调整预算|对象个数不是带宽、频率、序列化字节数，也不包含全部 Udon 网络途径|
|WC025|W|启用实时 ReflectionProbe 数超预算；适合的改烘焙|排除 baked/custom；活动探针不等于同帧全部更新|
|WC026|W|出生引用指向其他场景或 EditorOnly 子树；改为构建场景可用锚点|多场景创作/构建时注入需人为判断；仅静态发现|
|WC027|W|网格有比材质槽更多的 submesh；为预期可见部分配置材质|Unity 与特定渲染管线行为不同，警示不承诺最终可见面|
|WC028|W|实时 ReflectionProbe 配置每帧更新；改为按需更新或评估|关键视觉效果可能需要；不是性能测量|
|WC029|I|已检测到 SDK 适配能力不足，相关规则跳过|不能写成“世界通过”；正确的处理是报告未知并检查 SDK/版本|
|WC030|W|启用 Animator 当前无 controller；确认配置或文档里记录动态绑定|Playable 或运行时设置的 Animator 可能完全正常|
|WC031|W|Station 出口引用其他场景/EditorOnly 子树；改为可打包位置|程序化替换可能合理，需游戏内入座、离座测试|

## 初始预算及适用条件
这是工具的**可修改的作者偏好**，不是官方上传阈值，也不是推荐容量或 FPS 承诺；只有 `实测库存 > 配置值` 才触发预警，等于不触发。安卓预算是工作起点，不是 PICO 原生应用认证。
|项目|PC|Android|
|---|---:|---:|
|网格三角形（实例计）|1,500,000|250,000|
|不同共享材质 / 纹理最大边长|250 / 4096|80 / 2048|
|实时或混合灯 / 其中的阴影灯|12 / 4|4 / 1|
|启用镜子 / 实时探针|1 / 1|0 / 0|
|启用蒙皮渲染器 / 粒子容量合计|40 / 20,000|12 / 4,000|
|启用 AudioSource / UdonBehaviour / VRCObjectSync|64 / 400 / 80|24 / 200 / 40|

## 官方能力边界与补测
- [VPM 包格式](https://vcc.docs.vrchat.com/vpm/packages/)：本地 VCC 包与公开 package listing 是两件事。将开发包加进独立测试项目，不表示已上市或官方收录。
- [SDK 公共 API](https://creators.vrchat.com/sdk/public-sdk-api/)与[构建回调](https://creators.vrchat.com/sdk/build-pipeline-callbacks-and-interfaces/)：不同程序集分开；可选门禁走 `IVRCSDKBuildRequestedCallback` 的 Scene 路径；Avatar 和默认关闭场景应放行；若打开多个场景、Prefab 模式或预览场景，或扫描因异常未完成，同样放行并让 SDK 自身检查。构建面板关闭时 TryGetBuilder 可能正常返回 false。不应为了扫描触发上传或修改序列化资源。
- [出生](https://creators.vrchat.com/worlds/creating-your-first-world/)与[Station](https://creators.vrchat.com/worlds/components/vrc_station/)：默认出生在 descriptor；下向 raycast 是固定半径/高度的近似，不是全身胶囊、坡度、移动状态或所有 spawn radius 的证明。用两个不同身高、蹲姿/站姿实测入口和椅子出口。
- [Unity Physics.Raycast](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Physics.Raycast.html)：起点在碰撞体内会漏检；触发器、关闭的碰撞体、编辑器专用对象和其他已加载场景不能算地面。本版按目标场景枚举实体 Collider 后单独作几何射线测试，避开 additive 场景混入；未模拟玩家碰撞矩阵，即使提示命中，层设置仍可能让玩家穿过。极薄或背向的单面物体也要实测。
- [Android 优化指南](https://creators.vrchat.com/platforms/android/quest-content-optimization/)与[跨端](https://creators.vrchat.com/platforms/android/cross-platform-setup/)：PC 作者预算不代替 Android build+真机。检查拥挤公共区域、打开/关闭镜子、最差视角，记录头显帧时间、热稳定、内存与批次，再调整预算。
- [ClientSim](https://creators.vrchat.com/worlds/clientsim/)并不完整复制客户端网络序列化和远端反序列化。实际用 [SDK 两客户端 Build & Test](https://creators.vrchat.com/worlds/udon/using-build-test/)，分别核对 A 出生、B 晚加入、所有权转移、持久状态、离房后重连；再在真实设备验证头和手的大小、可读性。
- [Udon 网络规范](https://creators.vrchat.com/worlds/udon/networking/network-details/)和[网络性能](https://creators.vrchat.com/worlds/udon/networking/performance/)：同步方式、序列化频率、字节数、事件和持久状态有区别。不要用对象计数推导拥堵或“多人验收已通过”。
