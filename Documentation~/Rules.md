# 规则与预算 / Rule catalogue

仅 WC001/WC002 可阻断。数量类为场景总量，不会绑定一个虚假的逐物体定位。

| ID | 检查内容与处理建议 |
| --- | --- |
| WC001 | 缺少活动世界描述器。No active, enabled World scene descriptor. Add or enable one. |
| WC002 | 活动世界描述器重复。More than one active, enabled World scene descriptor. Keep one. |
| WC003 | 脚本丢失。Missing script slot. Restore the script or remove the orphaned slot. |
| WC004 | 序列化引用损坏。Broken serialized object reference (not an explicitly empty field). Reassign it. |
| WC005 | 显式出生槽为空。Null entry in the explicit spawn list. Review or remove that entry. |
| WC006 | 出生点低于或等于重生高度。Spawn at or below respawn height. Verify spawn and respawn height. |
| WC007 | 出生点下方未测到支撑。No supporting collider found below spawn in the probe distance. Verify in ClientSim. |
| WC008 | 座位出口下方未测到支撑。No supporting collider found below station exit. Verify dismount in a client. |
| WC009 | 材质槽为空。Empty renderer material slot. Check whether this surface should render. |
| WC010 | 渲染器缺网格。Mesh renderer has no usable mesh. Assign one or confirm runtime assignment. |
| WC011 | 网格碰撞体缺网格。MeshCollider has no mesh. Check intended collision. |
| WC012 | 动态刚体搭配非凸网格。Non-convex MeshCollider attached to a non-kinematic Rigidbody. Review the collider. |
| WC013 | 材质缺少着色器。Material shader missing or internal error shader. Inspect on target platform. |
| WC014 | 网格三角形总量。Triangle inventory exceeds budget (all enabled mesh renderer instances, all LODs). |
| WC015 | 独立材质数。Unique shared material count exceeds budget. Review material reuse. |
| WC016 | 最长贴图边。Largest referenced material texture dimension exceeds budget. Review import overrides. |
| WC017 | 实时与混合灯。Realtime or mixed light count exceeds budget. Review bake settings. |
| WC018 | 开启阴影的实时与混合灯。Shadow-casting realtime/mixed light count exceeds budget. Review shadow settings. |
| WC019 | 活动镜子。Active mirror component count exceeds budget. Consider opt-in activation. |
| WC020 | 蒙皮渲染器。Enabled skinned renderer count exceeds budget. Profile on target. |
| WC021 | 粒子容量。Sum of active particle-system capacities exceeds budget. Inspect peak counts. |
| WC022 | 启用音源。Enabled audio source count exceeds budget (not simultaneous voices). |
| WC023 | Udon 行为数。Enabled Udon behaviour count exceeds budget. Profile event load in a client. |
| WC024 | 对象同步组件数。Enabled VRC Object Sync count exceeds budget. Check traffic with multiple clients. |
| WC025 | 实时反射探针数。Enabled realtime reflection probe count exceeds budget. Check update strategy. |
| WC026 | 出生点在不可导出层级。Spawn belongs to another scene or EditorOnly hierarchy. Check built-scene references. |
| WC027 | 子网格多于材质槽。Renderer mesh has more submeshes than material slots. Check rendered submeshes. |
| WC028 | 反射探针每帧刷新。Realtime reflection probe refreshes every frame. Measure its cost. |
| WC029 | 部分 SDK 成员不可读。An SDK member was unavailable or unreadable; dependent checks were skipped. |
| WC030 | 动画无控制器。Animator has no controller assigned. Confirm runtime setup if animation is expected. |
| WC031 | 座位出口在不可导出层级。Station exit references another scene or EditorOnly hierarchy. Verify in the built world. |

## Starter budgets: PC / Android (warning only when strictly greater than threshold)

Triangles 1,500,000 / 250,000; materials 250 / 80; longest texture edge 4,096 / 2,048 px; realtime/mixed lights 12 / 4; shadow-casting lights 4 / 1; mirrors 1 / 0; skinned renderers 40 / 12; particle capacity 20,000 / 4,000; audio sources 64 / 24; Udon behaviours 400 / 200; VRC Object Sync 80 / 40; realtime probes 1 / 0. These are editable author targets, not VRChat platform limits.

Ground probe: defaults to 3 m, with a 0.15 m offset above the point. Uses active non-trigger colliders in the inspected scene, not hits in an unrelated additive scene. A missing hit is a warning rather than proof of a fall. An unassigned optional station exit is not an error. Missing script and visible broken MonoBehaviour references are checked even on inactive stored content. Inactive geometry, EditorOnly subtrees, terrain/particle geometry, dynamic resources and baked lightmaps are outside the runtime budget inventory.
