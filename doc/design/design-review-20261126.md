# 设计审查与创意指导（2026-11-26）

> 性质：全应用设计现状审查 + 创意方向提案。本文描述审查时点现状与建议，不替代模块设计文档（DES-）。
> 依据：`design-system.yaml` v3.0.0（审查时基线）↔ `Styles/DesignTokens.axaml` / `Styles/Global.axaml` / `Assets/Styles/*` 实现比对，Views 全目录硬编码扫描 + 关键页面抽样。
> 授权说明：本文标注"已落地"的改动经用户 2026-11-26 明确指示「允许直接修改代码」实施，豁免原型确认门控；其余提案仍按既有门控流程走。

## 一、总体结论

**Token 纪律强**：Views 目录近 100% 经语义资源引用（`{StaticResource}` / `{DynamicResource}`），硬编码色值仅 MainWindow 标题栏一处（该处正是 `layout.shell.title_bar` 登记过的规范实现，ThemeDictionaries 分主题定义）。类名驱动样式体系完整（Global.axaml），明暗双主题语义映射齐全，关键工程决策均有注释说明。

**主要问题是"唯一事实来源"自身漂移**：`design-system.yaml` 多处声明与实现不一致（见第二节），已随本次回填同步至 v3.1.0。

## 二、规范↔实现差距清单（已随 v3.1.0 回填）

| # | 维度 | 回填前（v3.0.0 声明） | 实现真值 | 处理 |
| --- | --- | --- | --- | --- |
| 1 | 技术栈 | Avalonia 11+ / Ursa.Avalonia | Avalonia 12.1.6 + Semi.Avalonia 12.1.0.2（主题）+ Ursa 2.3.1（窗口壳） | 已回填 |
| 2 | 主题策略 | 深色仅按需扩展 | 明暗双主题完整实现（ThemeDictionaries），标题栏开关切换 | 已回填 |
| 3 | 品牌语义色 | 仅 brand.* 基线色板 | 实现采用 accent 三色（Strong `#1D4ED8`/`#7FB3FF`、Soft `#DCEBFF`/`#183B72`、Border `#B7D2FF`/`#2C5B9B`） | 已补录 accent 节 |
| 4 | 默认字体 | Segoe UI + 雅黑 | 内嵌 Inter（拉丁/数字），中文回退系统雅黑 | 已回填 |
| 5 | 字号 | title 20 / title_large 24 / hero 30 | 20 / 22 / 28（caption 11 起步） | 已回填 |
| 6 | 间距 | 严格 4 网格（4~48） | Space token 实际 15 档（2~30），含网格外值 | 已登记；归一化待提案 |
| 7 | 圆角 | 2/4/6/8/12/16 | 3/5/6/8/10/15/18/20 | 已回填 |
| 8 | 阴影 | 纯黑系 0 1 3 / 0 4 12 / 0 10 24 | 藏蓝调 `#140C1424` 系 + 暗色独立定义 | 已回填 |
| 9 | 内容边距 | content_padding 24 | 壳层内容区 12 + 页面卡片内边距 15 | 已回填 |
| 10 | 资源路径 | Styles/Colors.axaml 等（含不存在的 Fluent.axaml / Shadows.axaml） | `Styles/DesignTokens.axaml` 入口 + `Assets/Styles/*` + `Styles/WindowDecorations.axaml` | 已回填 |

## 三、创意方向与落地状态

### ① 首页"启动台"化 —— 已落地（本次）

原首页为三段纯文字介绍，无真实工具入口，与 `design-system.yaml do` 清单"让所有可见按钮、菜单、操作入口都具备真实交互"不符。已将"当前能力范围"文字区替换为**按分组的工具入口网格**：

- 数据复用侧栏 `GroupMenuItems` 集合，点击经 `SelectMenuCommand` 触发与侧栏完全一致的导航链路（含页面缓存、页头更新、会话存档）；
- 不新增服务、消息通道或共享组件，避免过度抽象（符合 `dont` 约束）；
- 侧栏搜索时启动台入口同步过滤（与侧栏共用同一集合）。

### ② Hero 区改版（藏蓝渐变反白面板）—— 已落地（2026-11-26，T048）

用户确认原浅蓝 Hero"无感、偏丑"后改版：撤除眉题、排比长标题、技术栈徽章与三张统计白卡，改为紧凑藏蓝对角渐变面板（`Color.Hero.GradientStart #122554 → GradientEnd #1A387F`，明暗主题共用）——左侧短主张「打开即用的本地工具箱」+ 一行能力/隐私说明，右侧三组行内反白统计（可用工具 / 功能分组 / 100% 本地运行，Consolas 数值 + 细线分隔）。规范登记于 `design-system.yaml layout.shell.hero`（v3.2.0）。玻璃 tile 令牌（`Brush.Hero.Glass*`）保留，待 T045 品牌素材定稿后再启用。

### ③ 键盘高效流 —— 已落地（本次）

- `Ctrl+K`：聚焦侧栏搜索框并全选既有关键词；
- `Esc`：搜索框聚焦时清空关键词（经双向绑定走既有防抖过滤链路）。

纯视图交互（MainWindow.axaml.cs 事件处理器），不含业务逻辑，符合"Code-behind 禁止业务逻辑"约束。

### ④ 页面状态覆盖审计 —— 待办

`design-system.yaml page_states` 要求 loading / empty / error（及适用时 no-permission）四态完整。本次未逐页核对覆盖情况，建议后续按模块逐页登记状态覆盖矩阵，缺失项按模块任务补齐。

## 四、后续路线图

| 级别 | 事项 | 门控 |
| --- | --- | --- |
| P1 | Hero 区品牌蓝层次（创意②） | 视觉决策，建议与 T045 一并定型后经用户确认实施 |
| P1 | 页面状态覆盖矩阵（创意④） | 按模块逐页登记，缺失项走模块任务 |
| P1 | 间距网格外值（5/6/10/14/15/18/28/30）归一化到 4 网格 | 涉及视觉回归，须按 token 变更流程提案确认 |
| P2 | `Assets/Styles/Fonts.axaml` 的 `Font.Size.*` 基线残留未接线（实际生效为 DesignTokens 的 `FontSize.*`） | 清理或接线，零视觉风险 |
| P2 | Global.axaml 类样式内 11/12/13/14 字面量字号收敛为 token 引用 | 零视觉风险 |
| 不采纳 | 另建第二套样式体系；为启动台新增独立服务/消息通道 | 违反 `dont` 约束 / 过度抽象 |

## 五、与其他在途工作的关系

工作区内存在未提交的在途改动（T045 品牌素材等）。本次改动均为增量：`Global.axaml` 为纯追加样式，`MainWindow.axaml(.cs)` 仅加属性与方法，`OverviewPageView.axaml` 仅替换首页第三区内容，未触碰在途文件的其他部分。
