# 项目开发规范

适用于本仓库的代码、测试和维护脚本。先阅读本文件及相关模块；架构与数据约定见 [docs/architecture.md](docs/architecture.md)，插件约定见 [docs/plugins.md](docs/plugins.md)。

## 规范来源与取舍

以下规范来自语言官方、成熟开源项目或大型工程团队，作为本项目的参考基线；不是声称存在统一的“好评排名”。检索日期：2026-11-19。仅采用适合当前技术栈的部分，具体执行以下项目规则。

| 来源 | 本项目采用的部分 | 适配边界 |
| --- | --- | --- |
| [Microsoft C# 编码约定](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions) | 清晰命名、可读表达式、资源管理 | 保持 C# 5；已有文件沿用局部格式，不照搬现代语法 |
| [Microsoft 异常处理实践](https://learn.microsoft.com/en-us/dotnet/standard/exceptions/best-practices-for-exceptions) | 可恢复异常处理、清理资源、保留堆栈 | 在现有服务和任务边界落实 |
| [Microsoft WPF 线程模型](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/threading-model) | UI 线程亲和性、避免阻塞 Dispatcher | 优先复用现有 WorkScope 和调度接口 |
| [JavaScript Standard Style](https://standardjs.com/rules.html) | 两空格、单引号、无行尾分号、严格相等 | 采用规则子集；保留既有函数括号空格习惯，不宣称已通过 Standard 全量检查 |
| [Python PEP 8](https://peps.python.org/pep-0008/) | 四空格、命名、导入组织、可读性 | 新增工具优先遵循；不批量格式化历史脚本 |
| [Microsoft PSScriptAnalyzer 规则](https://learn.microsoft.com/en-us/powershell/utility-modules/psscriptanalyzer/rules/readme) | 完整命令名、避免覆盖自动变量、明确参数 | 保持 Windows PowerShell 5.1 兼容；分析器暂非构建前提 |
| [Google Engineering Practices：Small CLs](https://google.github.io/eng-practices/review/developer/small-cls.html) | 单一目的、小步变更、相关验证随代码交付 | 按行为和风险划分变更，不强设行数上限 |

下面涉及目录、生命周期、协议和存储的要求来自当前仓库，是对上述通用规范的项目化补充。

## 技术栈与改动范围

- 主程序：Windows、.NET Framework 4.8、C# 5、WPF。`build.ps1` 使用系统 Framework `csc.exe`；不能假定存在现代 .NET SDK。
- C# 禁用超出 C# 5 的写法，包括字符串插值、`?.`、`nameof`、表达式体成员、模式匹配、元组语法、`record`、可空引用类型、文件范围命名空间和 `using var`。资源释放使用 `using (...) { ... }`。
- `src/` 是宿主与业务代码，`plugins/<id>/` 是可选功能程序集；`dsh-plugins/<包名>/` 是 DSH 加载的独立 JavaScript ES module 包，目录名与 `package.json` 的 `name` 一致。Python 和 Node.js 不是桌宠本体的运行依赖。
- 修改源码目录；不要通过手改 `dist/` 的复制文件或二进制实现功能。构建、测试和临时输出优先放入被忽略的 `artifacts/`。不随手改动 `vendor/`、历史截图、研究资料或已有发布包。
- 一个变更解决一个清晰问题。只整理与本次修改相关的代码；大规模重命名、格式化、框架迁移和依赖升级独立处理。不要为单一需求预先引入通用框架。
- 版本号以 `src/AppVersion.cs` 为准；插件 package 版本和桥接协议版本独立管理。

## 通用可读性与 C# 风格

- 修改旧文件时沿用周围的缩进、括号和字段命名。新建独立 C# 文件默认四空格、Allman 大括号；不要仅为统一风格重排旧文件。
- 类型、方法、属性用 `PascalCase`，接口以 `I` 开头，参数和局部变量用 `camelCase`。名称说明业务含义，避免含糊缩写；不因命名规范更改持久化或协议字段。
- 新增复杂逻辑按步骤换行；分支和循环加大括号。避免把多个有副作用的操作压在一行，优先使用清晰条件和早返回减少嵌套。
- 一个方法围绕一个职责；重复的业务规则集中在已有领域模块中。只在初始化表达式能清楚说明类型时使用 `var`。
- 注释解释原因、协议约束、线程要求和边界，不逐句复述代码。公开插件契约、特殊兼容逻辑要写明调用条件；项目说明与用户文案沿用中文。
- 对外部输入做边界校验；协议标识符的比较明确使用适当的 `StringComparison`，机器可读数字和日期使用稳定格式，展示文本再使用本地格式。
- 只捕获当前层能够恢复或转成明确错误结果的异常。不得以空 `catch` 隐藏失败；必要的尽力清理需注明原因。重新抛出用 `throw;` 保留堆栈，资源用 `using` / `finally` 释放。

## 架构、WPF 与后台任务

- 保持依赖方向：窗口负责布局、交互、热键和对话框；服务负责业务；存储、时钟和任务调度通过接口提供。`PetServices` 负责组装与释放，服务不能反向依赖 `PetWindow` 或接收整个容器自行查找依赖。
- 优先复用 `IRepository<T>`、`IClock`、`IWorkScheduler`、`WorkScope` 和现有业务服务；构造函数明确列出实际依赖。
- 控件读写必须在所属 UI 线程执行。网络和耗时计算不能堵塞 UI；不要在 UI 线程用 `.Wait()`、`.Result` 或睡眠等待后台工作。
- 后台工作使用捕获的输入或 `PetState.Snapshot()`，不直接读取 UI 正在修改的状态。通过现有调度机制交付结果。
- 服务和窗口拥有自己的 `WorkScope`，关闭时释放；取消、切换上下文、销毁后丢弃旧结果。新增异步路径必须处理异常、取消和迟到回调，恢复忙碌状态，并释放事件订阅、计时器与请求资源。
- 多阶段异步操作在每个等待点返回后、下一次有副作用的调用前重新检查取消/销毁状态；只阻止最终回复不够。测试用可控 Promise 或调度器停在具体阶段，验证取消和卸载后不再创建会话、设置权限或发送任务，且收敛到结束状态。
- 区分取消本机等待与撤销远端操作；不要把远端已接受的动作报告为已撤销。对可能产生重复副作用的请求，不进行无条件重试。
- 状态通知只在值变化时触发；动画循环不承担业务轮询。标签页使用 `PanelTab`，不散落数字索引。

## 数据、协议与安全边界

- 保留既有 JSON 路径、`DataMember` 名称、Schema 迁移和插件契约。变更格式时提供兼容读取或显式迁移，并覆盖旧数据读取场景。
- 普通 JSON 状态通过 `JsonFile` / 仓库接口保存，保留原子替换、并发写入保护和备份恢复；追加日志沿用对应 JSONL 机制。保存失败必须可见，不报告为成功。
- 模型回复、网页、桥接请求和导入文件都视为外部输入，校验结构、长度、路径与允许的操作。失败、取消或截断的生成结果不能覆盖上一份完整结果。
- 密钥沿用现有 DPAPI 与凭据管理机制。不要把密钥、Cookie、连接令牌、真实聊天或用户存档写入源码、测试夹具、公开日志或发布包；诊断摘要应脱敏。
- 保留产品已有的评论发布/删除确认、DSH 权限选择和自主活动开关，不通过重构绕过这些门控。离线测试与预览使用隔离存储，不触发真实账号操作。
- 本机桥接保持 loopback 与现有鉴权校验；任务准入必须同步完成检查和名额预留，`tryAdd` 中间不能插入 `await`。结束释放名额，停止后拒绝迟到请求。
- 权限等安全相关选项区分“未提供”和“显式非法”：只有未提供时可使用默认值；未知枚举、空串、`null` 或错误类型应明确拒绝，不得静默回退到写权限。JSON 顶层先验证为非空、非数组对象，再读取字段；拒绝发生在任务预留、会话创建等副作用之前。
- 修改桥接的监听地址、权限或协议字段时，核对 C# 调用端与 JavaScript 服务端。当前 C# 客户端固定连接 `127.0.0.1`，服务端同样绑定该地址；`localhost` 只作为规范化到该地址的配置别名。未经双端实现与验证，不增加其他地址支持。

## JavaScript、PowerShell 与 Python

### JavaScript 插件

- 保持 `package.json` 的 `type: module` 和现有 DSH/Cordis 接口；使用 `import` / `export`，Node 内置模块沿用 `node:` 前缀，相对导入写出 `.js` 后缀。
- 使用两空格、单引号、无常规行尾分号；注意以 `(`、`[` 等开头的语句所需的防御性分号。优先 `const`，需要重新赋值时用 `let`，新增代码不用 `var`。
- 使用 `===` / `!==`；只有明确要同时匹配 `null` 与 `undefined` 时使用 `value == null`。避免未使用变量和隐式全局变量。
- Promise 必须被等待、返回或显式处理失败。任务和 HTTP 资源的清理覆盖成功、失败、取消和插件停止路径；新增依赖前先检查 Node 内置能力是否足够。

### PowerShell 脚本

- 保持 Windows PowerShell 5.1 可运行；脚本使用 `param(...)`，新增可复用函数使用合适的 `Verb-Noun` 名称和完整 cmdlet 名称，不使用交互式别名。
- 路径以 `$PSScriptRoot` 为基准，组合路径用 `Join-Path`，字面文件路径优先用 `-LiteralPath`；不要新增个人机器上的绝对路径。
- 关键脚本使用 `$ErrorActionPreference = 'Stop'`；调用外部程序后显式检查 `$LASTEXITCODE`，不能把它等同于 PowerShell 异常。临时切换目录用 `try/finally` 恢复。
- 可被其他脚本调用的构建/测试入口不得改变调用者的当前位置；成功和异常路径都要恢复。相对输出路径明确以脚本根目录解析，不依赖进程工作目录与 PowerShell 当前目录恰好一致。
- 外部命令使用参数数组传参，避免字符串拼接后执行和 `Invoke-Expression`。不覆盖 `$HOME`、`$PID`、`$args` 等内置变量。
- 递归删除或移动前校验最终绝对路径位于预期的输出/临时目录；不把用户数据目录当作构建清理目标。包含中文且由 Windows PowerShell 5.1 读取的新增 `.ps1` 使用 UTF-8 BOM。

### Python 工具

- 新增代码使用四空格，函数和变量用 `snake_case`、类用 `PascalCase`、常量用 `UPPER_SNAKE_CASE`；导入按标准库、第三方、项目模块分组。
- 避免一行放多个导入或执行语句；优先可读的分步代码。文件使用上下文管理器和显式编码，路径用 `pathlib`，机器相关路径通过参数或配置提供。
- 子进程用参数列表并检查退出状态；解析外部数据时给出可定位的错误。不要引入无必要的第三方依赖或以真实服务调用作为默认验证。

## 验证与交付

从仓库根目录运行，按改动选择验证范围：

| 改动 | 验证 |
| --- | --- |
| C# 业务、宿主、官方插件或跨模块行为 | `./test.ps1`：构建到隔离目录，运行离线 C# 和 Node 桥接测试 |
| 仅 JavaScript 桥接 | `node --test ./dsh-plugins/dsh-elyms-bridge/test/bridge.test.js`；跨 C# 协议变更仍运行完整测试 |
| WPF 布局、窗口或渲染 | `./test.ps1 -Render`，并查看本次输出图片；渲染成功不等于交互验证通过 |
| 仅启动插件 JavaScript | `node --check ./dsh-plugins/dsh-elyms-pet/lib/index.js`，再验证受影响的启动路径；语法检查不代表集成测试 |
| 构建脚本与输出路径 | `powershell -NoProfile -ExecutionPolicy Bypass -File ./tests/scripts/BuildScript.Tests.ps1`，验证 Windows PowerShell 5.1；该回归也由 `./test.ps1` 调用 |
| DSH 插件安装与源码目录迁移 | `powershell -NoProfile -ExecutionPolicy Bypass -File ./tests/scripts/DshInstall.Tests.ps1`，使用临时 profile 验证旧联接迁移和便携布局；也由 `./test.ps1` 调用 |
| 仅文档 | 核对路径、命令、链接和差异；无需为此构建或调用线上服务 |
| 发布相关且任务要求打包 | `./package.ps1`，从源码构建与检查产物 |

- 行为修复优先加入能复现问题的回归检查；覆盖相关成功、失败、取消、旧数据或并发场景，不编写只重复实现细节的测试。
- C# 测试沿用 `tests/unit/` 的现有测试程序；新增测试类时确认已由 `RegressionTests.Main` 或对应测试入口调用，仅被编译不代表执行。桥接测试沿用 Node 内建测试器和假 DSH 主机。
- 边界校验测试同时覆盖拒绝与接受：错误输入需断言没有创建任务或占用名额；合法显式值和省略值需断言最终传给宿主的实际权限等行为，不能只检查 HTTP 状态或内部辅助函数。
- 修复回归应尽可能先证明旧实现失败，再验证新实现通过。长期需要的测试须保存到仓库并接入明确入口，不能只留在 `artifacts/`。脚本测试从仓库外含空格/中文的路径调用，覆盖成功及预期失败；失败断言应核对原因，避免把测试环境故障当成复现成功。
- PowerShell / Python 工具修改采用相应语法检查和隔离样例验证；不要把会修改真实数据、发请求的工具当成无副作用的测试命令。
- 在线诊断和人设 `-Live` 评测只在任务需要且获得相应调用授权时运行；离线测试通过不能证明线上 AI、B站或 DSH 主机可用。
- 保持源码编码和换行一致，检查 `git diff --check` 与 `git status --short`，清除本次意外产生的文件，但不回退他人改动。不要为了套用规范自动安装格式化工具或批量修复仓库。
- 交付说明写清改动、运行过的检查、结果和未验证项。当前规范是协作要求，不代表仓库已接入 StyleCop、Standard、PSScriptAnalyzer 等自动检查。
