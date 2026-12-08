---
doc_id: DES-IMAGE-001
doc_type: design
module: image
feature: compress
status: approved
last_updated: 2026-12-01
related:
  - doc/requirements/image/compress.md
---

# 图片无损压缩设计（DES-IMAGE-001）

> 依据 2026-12-01 调研（依赖树核实：SkiaSharp 已随 Avalonia.Skia 传递引入）与用户确认方向（严格无损 / 纯 SkiaSharp 零新增依赖 / 输入仅 PNG+JPEG / 输出目录名 `compressed`）整理。

## 需求追溯

- 关联需求：`REQ-IMAGE-001`。
- 本次覆盖：PNG 多选批量无损压缩、`compressed` 子目录落盘与同名避让、JPEG 跳过口径、逐张与批量结果反馈。
- 不覆盖：JPEG/WebP/GIF/TIFF/BMP 的压缩、缩放裁剪、格式转换、有损压缩、目录递归扫描（见 `REQ-IMAGE-001` 范围）。

## 契约引用

- 请求 / 结果模型以 `Models/Image/` 下类型为最终事实来源（本模块无跨模块契约，不立 CON- 编号，以代码为准）。

## 技术设计

### 模块职责

| 模块 | 职责 |
| --- | --- |
| `ImageCompressPageViewModel` | 页面编排：多选文件、清单展示、批量压缩命令、忙态与结果反馈、清空 |
| `ImageCompressService` | 压缩内核封装：逐张校验与分派、Skia 解码 / 重编码、收益比较、输出目录与避让命名、结果聚合与错误包装 |

### 版本事实（2026-12-01 经 `dotnet list package --include-transitive` 核实）

- `Avalonia.Skia 12.1.6`（随 `Avalonia 12.1.6`）传递引入 `SkiaSharp 3.119.4`（含 `SkiaSharp.NativeAssets.Win32 3.119.4`，发布产物已含 `libSkiaSharp.dll`）。
- 同链还有 `ShimSkiaSharp 4.1.0`（Avalonia 12 的 Skia API 兼容层）。
- **风险（R1）**：Avalonia 12 用 ShimSkiaSharp 做 API 垫片，应用层直接 `using SkiaSharp` + `SKBitmap.Decode/Encode` 的编译与运行可用性未在本仓库验证过（现有代码无 Skia 直接使用先例）。首次构建即验证；若编译期类型冲突或不可见，回退为显式加 `<PackageReference Include="SkiaSharp" Version="3.119.4" />` 对齐传递版本，仍不引入新技术栈。

### 数据流向

```text
多选图片路径列表 filePaths
        ↓ ImageCompressService.CompressBatchAsync(filePaths)
逐张 try-catch 独立处理（单张失败不中断批量）：
  ├── 扩展名判定
  │     ├── .jpg/.jpeg → 条目(已跳过, "JPEG 不支持无损压缩")
  │     └── 非 .png    → 条目(已跳过/失败按校验结果)
  ├── SKBitmap.Decode(源) → 解码失败 → 条目(失败, 原因)
  ├── 重编码 PNG（像素逐样本原样，无缩放/无重采样）
  ├── 编码字节 ≥ 原始文件字节 → 条目(无收益)，不写出
  └── 写出 <源目录>/compressed/<原名>.png
        └── 同名已存在 → name(1).png、name(2).png… 直到不存在
        ↓
聚合 ImageCompressBatchResult（逐张条目 + 已压缩/跳过/失败张数 + 合计节省）
        ↓
VM 反馈：清单逐行状态 + 汇总文本
```

### 关键技术决策

1. **压缩引擎 = SkiaSharp 重编码，零新增依赖**（用户确认）：
   - 路径：`SKBitmap.Decode(path)` → `bitmap.Encode(SKEncodedImageFormat.Png, 100)` → 字节写出。PNG 编码本身无损，解码-编码往返显示像素逐样本不变，满足「严格无损」口径；收益来源为剥离源文件的 tEXt/tIME/gAMA 等 ancillary 元数据块与 libpng 自适应过滤重排。
   - 诚实边界：已优化 PNG 收益 0~3% 常见，索引色 PNG 转 RGBA 重编码可能反而变大——由「无收益不写出」守卫兜底，绝不写出变大的文件。
   - 明确不做：JPEG 不处理（纯托管层无法无损重排 Huffman 表，重编码即有损，违背口径，标记跳过）；不缩放、不改 DPI 元数据以外的任何像素操作。
2. **输出目录与避让命名**：每张源图独立计算 `<源所在目录>/compressed/`（`Directory.CreateDirectory` 幂等）；同名先试原名，冲突递增 `(n)`；**永不覆盖、永不删除**任何既有文件（含原图与历史压缩结果）。
3. **无收益守卫**：先全部编码到内存（`SKData`），比较 `编码字节数 < 原始文件字节数` 才落盘。代价是大图多占内存（解码位图约 W×H×4 字节 + 编码字节），本地桌面场景可接受；不做流式预判。
4. **逐张独立 + 批量聚合**：单张异常（损坏、权限、磁盘满）捕获为条目级失败，批量继续；聚合层统计与逐张状态同源（条目枚举一次汇总），杜绝两个口径。
5. **结果包装与页面模式复用**：`ImageResultModel`（错误码 `IMAGE_ERROR`）+ Service 不抛异常，VM 复用 `RunBusyAsync` / `HandleResult` / `NotifyCommandStates` 范式（同 Word 页）。
6. **输入记忆**：本功能唯一可调项是文件清单，文件清单与 PDF/Word 页口径一致不入存档；输出目录规则固定不可配——**不接入 `REQ-SETTINGS-002` 页面输入存档**，无 pageId。
7. **线程模型**：Service 内 `Task.Run` 后台执行整批（Skia 解码编码为 CPU 密集），不并行多张（内存峰值可控，批量为交互场景低频操作，串行足够；单张大图已走后台线程不阻塞 UI）。

### 状态变化

- `SelectedFiles`（清单）：空 → 多选填充（路径 / 文件名 / 原大小）→ 清空回空；
- `Results`：执行后填充逐张条目（状态徽标：已压缩 / 无收益 / 已跳过 / 失败）；
- `IsBusy` / `BusyText` / `StatusText` / `LastResultText`：与 Word/PDF 页一致的忙态与反馈链路；
- `CanCompress` = 清单非空 且 非忙；`CanExecuteWhileIdle` = 非忙（选择 / 清空命令用）。

## 界面原型

沉淀型真栈原型：`Views/Image/ImageCompressPageView.axaml` 直接在正式工程实现，复用工具页双列 `tool-card-roomy` 骨架（同 Word 页）。

```text
┌───────────────────────────────────┬───────────────────────────────────┐
│ 图片清单                           │ 处理状态                           │
│ [添加图片]  [清空]                 │ 状态文本（含批量汇总：              │
│ ┌───────────────────────────────┐ │  已压缩 n · 跳过 n · 失败 n ·      │
│ │ name.png      1.2 MB  [待处理] │ │  节省 x.x MB）                    │
│ │ photo.jpg     800 KB  [已跳过] │ │ ┌───────────────────────────────┐ │
│ │ logo.png    无收益 → 未写出     │ │ │ logo.png                      │ │
│ │ ...（滚动）                    │ │ │ 1.20 MB → 0.98 MB（-18.3%）     │ │
│ └───────────────────────────────┘ │ │ → D:\shots\compressed\logo.png  │ │
│                                   │ └───────────────────────────────┘ │
│ [开始压缩]                         │ 明细结果区（选中条目联动 / 最近结果） │
└───────────────────────────────────┴───────────────────────────────────┘
empty：清单占位「请选择图片」，结果区占位提示；
loading：进度条 + BusyText（「正在压缩 i/N…」由清单进度或状态文本承载）；
error：状态区显示失败原因（样式类承载语义色），条目徽标标「失败」。
```

## 交互与异常

| 场景 | 处理 |
| --- | --- |
| 未选任何文件点压缩 | 按钮禁用（`CanCompress`），不触发命令 |
| 含非 PNG/JPG 文件 | 文件选择器过滤仅 PNG/JPG；清单仍出现但执行时按「不支持格式」跳过口径兜底 |
| JPEG 条目 | 状态「已跳过：JPEG 不支持无损压缩」，不产出文件 |
| 损坏 / 不可解码 PNG | 条目「失败」+ 原因，批量继续 |
| 重编码无收益（含体积变大） | 条目「无收益」，不写出 |
| `compressed` 内同名已存在 | 输出名追加 `(n)` 直到不存在，不覆盖 |
| 目录无写权限 / 磁盘满 | 条目「失败」+ 原因，批量继续 |
| 处理中再次触发 | 全部命令禁用（`IsBusy`），忙态结束恢复 |
| 清空 | 空闲态可用，清清单与结果，状态回初始提示 |

## 验证方式

- 单元测试（`AzrngTools.Tests/Services/Image/`）：
  1. 无损性：程序生成含大块冗余（噪声图 / 附加大元数据）的 PNG → `CompressBatchAsync` → 断言输出存在、字节更小、且**输出与原文件 `SKBitmap.Decode` 像素逐字节相等**；
  2. 无收益守卫：对已最优编码的小 PNG 处理 → 断言「无收益」且 `compressed` 目录无新文件写出；
  3. JPEG 跳过：构造最小 JPEG 字节 → 断言条目「已跳过」、无输出文件；
  4. 同名避让：同目录连续两次成功压缩 → 断言第二次输出为 `name(1).png`，第一次文件未被覆盖（比对字节）；
  5. 失败隔离：混合损坏文件 + 正常 PNG → 断言损坏项失败、正常项成功、汇总计数一致。
- 风险 R1 验证：首次 `dotnet build` 确认 `using SkiaSharp` 可用；不可用按回退方案显式加包。
- 端到端：本机真实截图 PNG 批量压缩，核对 `compressed` 目录产物、图片查看器下像素一致（放大比对）、体积与页面反馈一致。
