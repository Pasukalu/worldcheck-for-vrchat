# 读懂第一份报告 / Read a WorldCheck report

[中文入门](../README.md) · [English quickstart](English.md) · [Sample-report.html](Sample-report.html)

**不用先装 Unity。** 上面的 HTML 是仓库附带的虚构月台示例，不是截图、真实世界扫描或头显跑分。在 GitHub 上点开文件后用 **Download raw file** 保存为 `Sample-report.html`，再用浏览器打开；如果已解压仓库，直接双击此文件即可。它不需要连接任何预览服务。

**No Unity required.** The HTML above is an illustrative report for an invented platform, not a screenshot, a real world scan or a headset benchmark. On GitHub use **Download raw file**, then open the saved HTML locally. In an extracted checkout just open the file in your browser.

| 在示例中看到 / What you see | 怎么读 / What to do |
| --- | --- |
| Android · 4 findings · Blocking findings: none | 4 条警告，没有阻断项；不代表这张地图可以上传。 / Four warnings, no blockers. This is not SDK approval. |
| WC007 · `Station[0]/Platform[1]/Spawn[0]` | 向下探测 3 米未找到支持碰撞体。先看出生点和地面碰撞体，再进客户端实际出生一次。 / Inspect the spawn and collider, then try spawning in a client. A missed probe is not proof that players fall. |
| WC014 · 265,000 triangles > 250,000 | 统计超过本次 Android 作者预算，不是超了官方上限。 / This exceeds the selected author budget, not a platform limit or a measured frame-time threshold. |

示例中还有 WC015（材质数量）和 WC019（活动镜子数量）。这份报告与 Unity 菜单里的未保存演示**不是同一份输入**：菜单演示故意产生 WC001 和 WC010，别拿条数或对象名互相核对。

The other two sample findings concern materials (WC015) and mirrors (WC019). The Inspector’s unsaved demo is a **different input**: it deliberately triggers WC001 and WC010. Don’t compare its rows or object names against this file.

**实际复查 / On your own world:** 先记录一次报告，修改场景后**重新扫描**并导出第二份。对照两次的规则 ID、对象路径、检查档位和预算；不要仅凭警告总数下结论。 / Save a baseline, change the scene, rescan and export again. Compare the rule IDs, paths, profiles and budgets rather than just the warning count. Keep real hierarchy paths private when sharing.

[规则目录 / Rule reference](Rules.md) · [验收范围 / Verification limits](Verification.md)
