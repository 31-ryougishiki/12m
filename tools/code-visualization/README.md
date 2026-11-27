# PetServices 代码可视化对照

从仓库根目录运行以下命令，再用浏览器打开 [本地对照页](../../artifacts/code-visualization-comparison/index.html)。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ./tools/code-visualization/Compare.ps1
```

对照页顶部可以直接切换 Mermaid、ILSpy 和 Roslyn。三个简图和源码快照都在同一份 HTML 中，可以单独复制并离线打开。需要原工具的缩放、筛选或导出功能时，保留同目录的产物并展开“原始工具页面与数据”。

生成环境为 Windows PowerShell 5.1、项目现有的 .NET Framework 4.8 构建环境、.NET 8 运行时和 Python 3。首次生成需要获取固定版本的工具与渲染资源。HTML、工具缓存和单独构建的程序集位于 `artifacts/code-visualization-comparison/`。浏览结果可离线查看。只改对照页时，可运行 `python tools/code-visualization/render_comparison.py` 复用已有数据。

| 方案 | 输入 | 可核对的结果 |
| --- | --- | --- |
| Mermaid | [人工维护的图](mermaid/PetServices.mmd)及当前源码 | 六条创建关系。节点对应赋值语句和源码片段，行号漂移时生成脚本报错。 |
| ILSpy | 由 [项目构建脚本](../../build.ps1) 刚编译的宿主程序集 | 七个类型的成员与接口。字段表示持有其类型的值，创建位置要另查。 |
| Roslyn | 按 C# 5 解析的宿主源文件及 Framework、WPF、vendor 引用 | 构造调用绑定到的符号、参数和源码行。完整报告同时记录嵌套创建和跳过的委托体。 |

对照页只计入 [PetServices 构造函数](../../src/PetServices.cs) 里直接赋给六个业务字段的创建表达式。三份输入的该文件 SHA-256 必须一致。页面内嵌本次源码，点击行号可复核生成时的内容。图谱中的数字只代表这个样本。插件反射加载、跨进程请求及任意仓库调用图均超出本次比较范围。

验证源码定位时，可以运行 [Test-Roslyn.ps1](roslyn/Test-Roslyn.ps1)。它在隔离副本中移动 `ChatService` 的创建行，再引入一个无法绑定的类型，检查行号更新与失败时保留上一份结果。Mermaid 图中相应的行号需要人工维护。
