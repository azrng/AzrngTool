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
| T047 | 对照 avalonias 上游源码（Avalonia/Semi/Ursa/AvaloniaEdit，REPO_COMMITS.md 基线 2026-11-26 同步）审计后 6 项落地：①零风险清理——重写 HashPageView/OverviewPageView 代码后置类（删死通知注册与无用 manager）、删 Services/ToastService.cs、MainWindow 摘除 Toast 装配、首页统计数字改绑 $parent[Window] 主 VM 的 TotalToolCount/CategoryCount、MenuBar 删 10 个死图标常量与 IconPath 属性；②通知管理器上移——MainWindow.OnWindowOpened 创建 WindowNotificationManager（MaxItems=3、TopRight、Margin(0,60,8,0)）赋 App.NotificationPage，消除会话恢复直达工具页时首次反馈静默丢失（原挂首页首次挂载）；③剪贴板读侧重试——ClipboardHelper.GetTextAsync 3 次×50ms，对冲未发版的上游 #22682（12.1.6 下剪贴板被占用报 null）；④基类上提——ViewModelBase 新增 GetTopLevel/CopyToClipboardAsync，18 个 VM 复制块去重（消息文案参数化保留原值）；⑤AboutPage 试点 Ursa 2.3.1（本地源码 v2.3.1+1 提交核实 API）Descriptions+SettingsCard——项目信息卡 3 行换 Descriptions、更新中心换 SettingsCard（状态长句放可换行 Description、操作按钮 RightContent；纯展示行无 Command 不触发 hover 假交互已源码核实）；⑥死样式清理——Misc.axaml 623 行经 Classes token 级核查全为零引用死样式，清空为占位（含 Border.card："144 处引用"实为 tool-card-roomy 等连字符复合词误报），Global.axaml PathIcon 全局描边模板加 tool-icon 类限定并给 69 处项目实例补类，不再覆盖 Ursa/Semi 模板内按填充渲染的库图标；顺带修复：WindowNotificationManager 双命名空间歧义全限定（App.NotificationPage 以 Avalonia 版类型声明为准）、string.IsNullOrWhiteSpace 内置判断收窄空值流分析消 CS8604。全解决方案 0 错 0 警、174/174 通过；未执行项（FormItem/enum 绑定/Banner/NavMenu 替换）留待后续拍板 | DONE | 2026-11-26 |
| T046 | 修复 PDF 管理页上传报 “the loaded license is not valid”：根因是 aa9cdd4 批量升级把 PdfSharp 6.2.4→6.5.0（AGPL-3.0-only，构造 PdfDocument 前须显式 SetAgplLicense），测试 fixture 已接受而主程序未调，运行时上传/分割在 PdfReader.Open 抛 PdfSharpLicenseException。经用户拍板接受 AGPL 义务保留 6.5.0：Program.Main 启动即调 PdfSharpLicense.SetAgplLicense、csproj 注释同步义务口径（原“停在 6.2.4 待拍板”作废）、AsposePdfProcessingServiceTests.CreateSamplePdf 补授权调用（该用例直建 PDF 未走 fixture，全量测试曾因此 1 例失败）；全解决方案 0 错 0 警、174/174 通过；AGPL 义务提示：对外分发（含网络服务）须公开整个应用源码 | DONE | 2026-11-26 |
| T044 | PDF 管理页新增「导出 Markdown」（REQ/DES-PDF-002）：自建映射管线零新依赖——PdfPageLayoutAnalyzer 版面块 → 新增 PdfMarkdownComposer（GFM 纯映射）。标题三级判定：书签坐标（PdfPig Top 为自页底 y 且指向行顶边，须 页高−Top 后与 行Top−行高 匹配，容差 8pt，贪心唯一配对防密集页同基线行全误标——实测修复 647→228 误报并保 arXiv 章节层级全对）→ 结构标签（H1~H6 递归聚合后代字母，PdfPig AddLetter 只写最内层 BMC；Chromium 空 H3 占位为已知边界）→ 字号兜底强约束（≥正文众数1.35 倍+2~60字+≤12词+非纯符号+行内字号均匀）。图片型判定平均每页字母<10 拒绝；PdfImageBlock 加 Format 扩 TryGetPng（PNG 图片 Word/MD 双导出）；VM 增 MarkdownOutputPath/ExportMdImages 存档+双命令+页面第三功能区卡；fixture 补 SetAgplLicense（6.5.0 需显式接受，连带恢复基线 7 个 AGPL 失败用例）+CreatePng/ImageOnlyPdf。26 新用例；全解决方案 0 错 0 警、173/173 通过；三真实样本端到端验证（arXiv/ctex/learn-zh），已知边界见 tasks/T044.md | DONE | 2026-11-23 |
| T043 | README 按 doc-AGENTS「项目 README 维护」收敛最简版：删样式/发布/版本细节（design-system.yaml、architecture.md 为权威），保留简介/技术栈/功能/兼容/环境/构建运行/版本发布最小段/结构/文档索引；同步 publish-aot.md 小节引用；构建命令已验证 | DONE | 2026-11-23 |
| T042 | Word 转 Markdown：新增「文档工具 · Word转Markdown」页（REQ/DES-WORD-001）。选型实测定 DocSharp.Docx 0.21.0（MIT，+0.93MB，唯一按 styles.xml w:name 解析标题的候选，中文 Word 本地化数字 styleId 正确映射 # 层级；openxml-markdown/OfficeIMO 真实文档标题全丢、pandoc 41MB 外部进程落选）。服务层双设置产相对图片链接（.assets 目录导出/忽略双模式）+ _Toc 锚点清洗；坑位：Models.Word 命名空间遮蔽 PdfPig Content.Word（别名修复）、NPOI 裸文档不写 styles.xml（fixture 显式补 heading 定义）、DocSharp 无图不建 assets 目录（计数前 Exists 判断）。9 新用例全绿；端到端真实接口文档 984KB→12 标题/11 图全落盘相对引用约 300ms；全量 147=140 过+7 失败为基线既有（HEAD aa9cdd4 PdfSharp 6.5.0 AGPL 异常，worktree 基线对照确认与本任务无关） | DONE | 2026-11-23 |

---
