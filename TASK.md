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
| T055 | 优化主窗口标题栏布局 | DONE | 2026-12-12 |
| T054 | 首页和应用壳纯色主题改版 | DONE | 2026-12-12 |
| T053 | 修复 PDF 转 Markdown 与性能计时 | DONE | 2026-12-12 |
| T052 | 导出保护、接口历史、工具搜索与主题审查 | DONE | 2026-12-12 |
| T051 | 性能方案 P0 仪表修复 + P2 编辑器输入链路防抖：P0-1 启动耗时日志恒 0ms——Program 仅含字段初始化器被标 beforefieldinit，秒表在 OnWindowOpened 结算现场才初始化，Main 首行补 RuntimeHelpers.RunClassConstructor 钉住锚点；P0-2 PDF 拆分探针自 PdfSharp 6.5.0 起抛 PdfSharpLicenseException 从未出数——SetAgplLicense 统一收口 ModuleInitializer（幂等，消散点遗漏）；P2 TextEditorBinding 逐键全文物化 O(n) 改「置脏 + 200ms 防抖 / 失焦立即冲刷 / 脱离视觉树冲刷」，VM→编辑器保持即时且覆盖时作废脏键入，命令按钮点击必先失焦故读到的永远是最新文本；顺带删 JsonPageView 代码后置重复的 TextChanged 全文同步；新增 TextEditorBindingTests 5 用例（headless 不泵真实定时器，测试走失焦等价路径），JWT 视图用例补失焦事件与泵送；构建 0 错、184/184 测试通过（原 179+5）；真机大文档逐键手感留待用户走查；详见 tasks/T051.md | DONE | 2026-12-08 |

---
