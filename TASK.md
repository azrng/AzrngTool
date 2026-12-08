# 任务清单（TASK）

> 本文件只维护当前仍需关注的任务与最近 5 条已完成任务。
> 规则解释与阶段门控仍以 `AGENTS.md` 为准。

---

## 活跃任务

| 任务 ID | 任务名称 | 任务状态 | 最近更新时间 |
| ------- | -------- | -------- | ------------ |
| T045 | 品牌图标与素材生成 | TODO | 2026-11-24 |

---

## 最近完成

| 任务 ID | 任务名称 | 任务状态 | 最近更新时间 |
| ------- | -------- | -------- | ------------ |
| T051 | 性能方案 P0 仪表修复 + P2 编辑器输入链路防抖：P0-1 启动耗时日志恒 0ms——Program 仅含字段初始化器被标 beforefieldinit，秒表在 OnWindowOpened 结算现场才初始化，Main 首行补 RuntimeHelpers.RunClassConstructor 钉住锚点；P0-2 PDF 拆分探针自 PdfSharp 6.5.0 起抛 PdfSharpLicenseException 从未出数——SetAgplLicense 统一收口 ModuleInitializer（幂等，消散点遗漏）；P2 TextEditorBinding 逐键全文物化 O(n) 改「置脏 + 200ms 防抖 / 失焦立即冲刷 / 脱离视觉树冲刷」，VM→编辑器保持即时且覆盖时作废脏键入，命令按钮点击必先失焦故读到的永远是最新文本；顺带删 JsonPageView 代码后置重复的 TextChanged 全文同步；新增 TextEditorBindingTests 5 用例（headless 不泵真实定时器，测试走失焦等价路径），JWT 视图用例补失焦事件与泵送；构建 0 错、184/184 测试通过（原 179+5）；真机大文档逐键手感留待用户走查；详见 tasks/T051.md | DONE | 2026-12-08 |
| T050 | 依赖包对照上游基线升级：依据 D:\SourceCode\avalonias 拉取后的上游源码（Avalonia HEAD 9879de65b5，含 12.2.0/12.2.1 正式版 tag）与 NuGet 实查同步可升项——Avalonia 全家桶（Avalonia/Desktop/Fonts.Inter/Themes.Fluent）与测试工程 Avalonia.Headless/Themes.Fluent 12.1.6→12.2.1、Ursa（Irihi.Ursa/Themes.Semi）2.3.1→2.3.2（上游 #1123 修复 AutoCompleteBox 弹层闪烁，覆盖侧栏搜索）、Azrng.Core 2.0.0→2.1.0、YamlDotNet 18.1.0→18.1.1；SixLabors.ImageSharp 维持 3.1.10 不升：4.1.4 起构建期强制许可门（构建目标输出「Release builds require a valid license」，直接威胁 CI 发布链），3.2.1 亦引入许可校验告警，对本项目 PNG 重编码用例无功能收益；Avalonia.AvaloniaEdit 12.0.0 / Markdown.Avalonia 12.0.2 / Semi.Avalonia 12.1.0.2 已是最新稳定版不动。全解决方案构建 0 错（1 警为既有 CS0108，ImageCompressPageViewModel.GetTopLevel 隐藏 ViewModelBase 同名成员，T047 基类上提遗留，与本任务无关）、179/179 测试通过（含 Avalonia.Headless 12.2.1 视图恢复用例） | DONE | 2026-12-08 |
| T049 | 启动台卡片矩阵重构：用户在 Hero 改版后仍反馈「还是太丑」，截图复盘定位根因为启动台结构——34 个小胶囊参差成墙、孤行无锚点、卡中卡局促；重构为 4 列 UniformGrid 等宽工具卡片矩阵（52px 卡片：首字符图章 28×28 Accent.Soft 底 + 14px 工具名，悬停/按下整卡点亮 accent，图章底翻转防同色消失），撤除外层 roomy 卡片与节标题；新增 FirstCharConverter、Thickness.Bottom.16/0.0.8.8；tool-entry 胶囊样式族替换为 tool-entry-card；构建 0 错 0 警，实机走查待用户确认；详见 tasks/T049.md | DONE | 2026-11-26 |
| T048 | 首页 Hero 区改版：用户圈注确认原浅蓝 Hero「无感偏丑」（标语式排比长标题/三重重复文案/低对比浅蓝色块/技术栈徽章冗余）；撤除眉题、长标题、徽章与三张统计白卡，改为紧凑藏蓝对角渐变反白面板——左侧短主张「打开即用的本地工具箱」+能力/隐私说明行，右侧三组行内统计（可用工具/功能分组/100% 本地运行，Consolas 数值+细线分隔）。新增 Color.Hero.GradientStart/End（#122554→#1A387F 明暗共用）与 Brush.Hero.TextPrimary/TextSecondary，HeroMinHeight 132→96；规范登记 design-system.yaml layout.shell.hero（v3.1.0→v3.2.0）；审查文档创意②同步为已落地。构建验证见任务收尾；详见 tasks/T048.md | DONE | 2026-11-26 |
| T047 | 设计审查回填与首页启动台：design-system.yaml v3.0.0→v3.1.0 按「反向提炼回填」同步 10 处规范↔实现漂移（技术栈/双主题/accent 实际值/Inter 字体/字号/间距/圆角/阴影/内容边距/资源路径，零视觉改动）；首页三个文字说明块替换为按分组工具入口网格（复用 GroupMenuItems+SelectMenuCommand 与侧栏导航同源，Global.axaml 纯追加 tool-entry 样式类）；新增 Ctrl+K 聚焦搜索/Esc 清空快捷流（纯视图交互）；产出 doc/design/design-review-20261126.md 审查报告（差距清单/创意方向/P1-P2 路线图）并登记 doc/index.md。经用户指示「允许直接修改代码」豁免原型门控；全解决方案 --no-restore 构建 0 错 0 警（构建机 shell NuGet 还原 path1 null 为无关环境问题），实机走查留待用户确认；详见 tasks/T047.md | DONE | 2026-11-26 |

---
