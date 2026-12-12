# 应用壳原型（shell-proto）

## 纯色主题方案（2026-12-12）

标题栏、首页与样例工具页使用实色背景。首页首屏提供常用工具和搜索快捷键，全部工具按三列分组排列。侧栏简化为线性图标、分组和当前项目标记。JSON 格式化和 PDF 管理展示同一套按钮、面板和明暗主题；文件、代码和转换结果使用模拟数据。

已构建并渲染 1360 × 860 明暗主题和 1280 × 800 浅色首页。验证了折叠后唤起搜索、回车打开工具、Esc 取消，以及 JSON 和 PDF 模拟操作。纯色方案已获确认并接入主项目。以下历史截图保留作为旧版样式记录。

## 运行

```powershell
cd doc/design/prototype/app/shell-proto
dotnet run --project ShellProto.csproj
```

## 上一版基线（2026-10-18）

以下记录当时的主工程实现。

| 基准项 | 来源 |
| --- | --- |
| 布局结构 | `AzrngTools/Views/MainWindow.axaml`（三行：52px 底条、1px 分隔线、内容区；侧栏 248/72 两档） |
| 设计令牌 | `AzrngTools/Styles/DesignTokens.axaml`（应用壳涉及的键同值拷贝至 `Styles/DesignTokens.axaml`） |
| 全局样式 | `AzrngTools/Styles/Global.axaml`（`shell-sidebar`、`shell-panel`、标题、导航文字等摘选） |
| 标题栏高度 52 | `AzrngTools/Styles/WindowDecorations.axaml`（DefaultTitleBarHeight） |
| 导航分组数据 | `AzrngTools/ViewModels/MainWindowViewModel.cs` `CreateMenuBars()`（7 组 33 工具，模拟数据硬编码） |

## 标题栏美化（原型迭代 1）

- 标题底条：纯色 `#F7F8FA` → 纵向淡蓝→白渐变（`#DCEBFF → #F7F8FA`），与首页 Hero 卡片呼应。
- 品牌竖条：标题左侧新增 3×36 圆角竖条（`Brush.Accent.Strong`），标题文字起点左距 56px（竖条 12px + 间距）。
- 标语：裸文本 → 胶囊徽章（淡蓝底 `Brush.Accent.Soft` + 品牌描边 `Brush.Accent.Border`，字号 18→12、Bold→SemiBold）。
- 验证：`shot-1360.png`（默认 1360×860）像素采样——渐变顶底 `(223,237,254)/(245,247,250)`、竖条 `(29,78,216)`、胶囊底 `(220,235,255)` 均与令牌一致。
- 深色主题适配（主工程回写时补齐）：渐变改 `TitleBar.StripGradient` 主题资源键，ThemeDictionaries 分主题定义——明 `#DCEBFF→#F7F8FA`、暗 `#1F2B45→#1C1C1F`；`shot-main-dark.png` 为主工程深色启动实测（顶部 `(31,42,66)`、竖条深色变体 `#7FB3FF`）。

## 主工程回写（2026-10-18 已完成）

渐变、品牌竖条、标语胶囊、标题 56px 缩进与 6px 顶补正已同步至主工程 `AzrngTools/Views/MainWindow.axaml` 与 `Styles/Global.axaml`；取值登记于 `design-system.yaml` `layout.shell.title_bar`。

## 原型交互

- 首页和分组入口使用示例菜单。Ctrl+K 展开侧栏并聚焦，输入只更新候选，上下键移动高亮，回车或点击打开，Esc 取消。
- JSON 格式化展示示例文本的高亮。PDF 管理使用示例文件和转换反馈。正式页面通过自身 ViewModel 执行工具逻辑。
- 主工程的资源和验收口径见 `design-system.yaml` 与 `AzrngTools/Styles/DesignTokens.axaml`。

## 历史验证

- `dotnet build` 0 警告 0 错误。
- 1280 / 1440 / 1920 三档宽度窗口截图（`shot-*.png`），侧栏边界、标题底条、分隔线、内容区像素采样与设计令牌一致。
