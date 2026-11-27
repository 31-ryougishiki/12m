# 第三方声明

## OpenBiliClaw

本项目的 B 站只读客户端参考了 OpenBiliClaw 的公开接口路径与 WBI 签名实现：

- 项目：OpenBiliClaw
- 仓库：https://github.com/whiteguo233/OpenBiliClaw
- 许可：MIT License
- 本地源码：`research/open-source/OpenBiliClaw/`

OpenBiliClaw 的 MIT 许可全文如下：

```text
MIT License

Copyright (c) 2026 OpenBiliClaw Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

本项目没有把 OpenBiliClaw 的 Python 后端、Chrome 扩展、SQLite 数据库或推荐画像打包进桌宠；只把公开、只读的 B 站接口路径与 WBI 签名方式重写为 C#。B 站接口并非官方稳定 API，使用风险由使用者自行承担。

## QRCoder

本项目使用 QRCoder 1.4.3 生成 B 站登录二维码：

- 项目：QRCoder
- 仓库：https://github.com/codebude/QRCoder
- 版本：1.4.3
- 许可：MIT License
- 本地文件：`vendor/qrcoder/QRCoder.dll`

```text
MIT License

Copyright (c) 2013-2024 Raffael Herrmann

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Microsoft Automatic Graph Layout (MSAGL)

知识图谱使用 Microsoft.Msagl 1.1.3（net40）自动布局引擎。

- 项目：https://github.com/microsoft/automatic-graph-layout
- 官方包：https://www.nuget.org/packages/Microsoft.Msagl/1.1.3
- 本地 DLL、校验和与来源：`vendor/msagl/`
- 分发包同时附带 `MSAGL-LICENSE.txt`。

```text
Microsoft Automatic Graph Layout,MSAGL

Copyright (c) Microsoft Corporation

All rights reserved.

MIT License

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
""Software""), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED *AS IS*, WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

```

## Mermaid

模块关系图使用 Mermaid 11.4.0 的浏览器构建。脚本随宿主嵌入，打开图页时写入本地目录；同目录附带 MIT 许可。脚本 SHA-256 为 `1bca2e3c09f0e33ccc6e701e9c79d5cfa87d5e929b35d3a4aea4e1ec069dc87b`。[上游版本](https://github.com/mermaid-js/mermaid/releases/tag/mermaid%4011.4.0) · [完整许可](vendor/mermaid/Mermaid-LICENSE.txt)

## Microsoft Edge WebView2

模块图窗口随包分发 Microsoft.Web.WebView2 1.0.4370.26 的 .NET Framework WPF/Core 程序集和 x86、x64、ARM64 加载器。运行时使用系统安装的 Evergreen Runtime。[官方 SDK 包](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26) · [完整许可](vendor/webview2/LICENSE.txt)

## vLLM and vLLM Ascend source excerpts

RepositoryLearningExample.cs contains short unmodified source excerpts for learning, from vllm-project/vllm (c6573eed5e56fd39b01d610db04616ed9b221851) and vllm-project/vllm-ascend (fa4ce1bcd3ecc449265f380e117b3b17ebdac00c). Copyright contributors to the vLLM project; Copyright (c) 2025 Huawei Technologies Co., Ltd. All Rights Reserved. Licensed under Apache-2.0. Original file URLs are included in each learning node. License: https://www.apache.org/licenses/LICENSE-2.0 .
