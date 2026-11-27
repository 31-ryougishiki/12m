# ILSpy 类型图原型

从任意当前目录调用入口。相对输出路径以仓库根目录解析，输出限定在仓库的 `artifacts/` 内。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File D:/code/12m/tools/code-visualization/ilspy/Invoke-IlspyComparison.ps1
```

首次运行下载固定版本的 ILSpy 9.1.0.7988 和 Mermaid 11.4.0，并校验 SHA256。需要 Windows PowerShell 5.1、Framework 构建环境和 .NET 8 运行时。工具使用独立输出调用现有 `build.ps1`，分析本次构建的宿主程序集。主程序源码的指纹会在构建前后核对，发生变化时要求重新生成。

默认输出为 `artifacts/code-visualization-comparison/ilspy/index.html`。页面包含七个类型，首次打开仅选中 `PetServices`，可在左侧选择更多类型。Mermaid 和许可文本随输出保存，浏览页面可以离线运行。

`summary.json` 保存输入源码与程序集哈希、原始成员文字中提取的服务类型成员、上游模型实际产生的显式边，以及生成耗时。`member-reference` 表示成员类型引用。构造函数调用和源码行号没有出现在该图表输出中。

如发现本机 Chrome 或 Edge，脚本会用独立浏览器配置、禁用外网域名解析，分别验证默认选择与全部七个类型的 SVG，并保存截图。全部类型具有大量成员，适合按需缩小选择后阅读。
