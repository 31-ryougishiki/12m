# dsh 共享 SSH 终端

在 DeepSeek Harness Web 中，当前对话的 agent 和右侧蓝白终端使用同一个远端 Bash 会话。插件适配 dsh `0.2.1-rc.2`，沿用现有 Web profile 的模型配置。

## 构建和安装

在本插件目录执行：

```sh
npm ci
npm run build
```

构建生成浏览器入口 `client.js`。把插件加入 dsh Web profile，在本目录的 PowerShell 中执行：

```powershell
$pluginDir = (Get-Location).Path
npx @deepseek-ai/dsh@0.2.1-rc.2 plugin --profile web add "link:$pluginDir"
```

在 dsh 数据目录的 `profiles/web/package.json` 中确认 `dsh.profile.bundles` 包含 `dsh-shared-ssh`（缺少时追加到现有列表末尾）。重新启动 Web profile 后，在活动对话中打开「SSH 终端」。

## 从仓库旧目录升级

原来从仓库根目录的 `dsh-shared-ssh/` 安装过的用户，更新源码后进入 `dsh-plugins/dsh-shared-ssh/`，重新执行上面的构建和 `plugin --profile web add "link:$pluginDir"` 命令，再重启 Web profile。DSH 会更新同名包的依赖路径和目录联接。已有的 bundle 条目只需保留一份，服务器记录和主机指纹沿用原 profile 的存储。

## 使用

1. 运行本目录的 `start.ps1`，打开一个有效工作区的对话，点击右下角「SSH 终端」。
2. 在「服务器」中选择已有记录。初始列表提供本机 `localhost:22`。添加其他服务器时点击「新增服务器」，填写名称、主机地址、端口和登录用户名，再点击「保存并选用」。
3. 在面板输入 SSH 密码并连接。首次连接新主机时，核对主机指纹后点击「信任此指纹并连接」。服务器记录和确认过的指纹保存在本机 dsh 数据目录的 `storages/shared-ssh` 下，密码仅用于本次认证。
4. 可以直接让 agent 在选定服务器执行 `pwd`，右侧终端会自动展开。点击终端即可手动输入命令。收起面板会保留连接，切换主机时先点击「断开」，再选另一条记录。

服务器列表可跨对话使用，每个对话独立选择主机并持有自己的 SSH 连接。远端工具为 `shared_ssh_run`，它在面板当前连接的服务器上执行命令。切换已登录的浏览器标签或刷新页面后，面板会与当前对话同步。

## 开发

`index.js` 注册宿主工具和已认证的浏览器接口。`servers.js` 管理服务器记录和主机指纹。`terminal.js` 管理 SSH PTY。`browser.js` 提供面板，修改后运行 `npm run build` 并重启 dsh。

`verify.mjs` 以匹配版本的 `dsh/lib/bin.js` 为参数，启动临时 dsh、无头 Edge 和本地 SSH 测试服务，验证主题、保存、切换和主机认证。在已有 Web profile 和 Edge 的 Windows 环境中可运行浏览器验收。可选的实机测试读取环境变量 `DSH_VERIFY_HOST`、`DSH_VERIFY_PORT`（默认 22）、`DSH_VERIFY_USER`、`DSH_VERIFY_FINGERPRINT`（已核对的 SHA256 主机指纹）和 `DSH_VERIFY_PASSWORD`，验证真实 agent 工具调用和人工输入。`verify-terminal.mjs` 可单独检查真实 SSH 的共享目录、增量输出和退出码。
