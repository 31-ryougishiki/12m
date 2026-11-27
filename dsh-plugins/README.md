# DSH 插件

每个子目录是一个可独立安装的 DSH 包，目录名与 `package.json` 的 `name` 一致。仓库根的 `plugins/` 存放由桌宠加载的 C# 功能插件。

| 包 | 用途 | DSH 版本 | 安装与验证 |
| --- | --- | --- | --- |
| [dsh-elyms-pet](dsh-elyms-pet/README.md) | 启动或召回 Windows 桌宠 | 清单要求 ≥ 0.1.5-rc.1 | 从仓库根运行 `./install-dsh-plugins.ps1`，按插件说明检查 profile 配置与桌宠进程 |
| [dsh-elyms-bridge](dsh-elyms-bridge/README.md) | 桌宠通过本机工作台向 DSH 提交任务 | 清单要求 ≥ 0.2.1-rc.3 | 同一安装脚本；从仓库根运行 `node --test ./dsh-plugins/dsh-elyms-bridge/test/bridge.test.js` |
| [dsh-shared-ssh](dsh-shared-ssh/README.md) | 在 DSH Web 中共享 SSH 终端 | 适配 0.2.1-rc.2 | 在包目录运行 `npm ci` 和 `npm run build`，再按插件说明用 DSH CLI 安装；浏览器验收入口为 `node verify.mjs <dsh/lib/bin.js 的路径>` |

## 更新已有安装

- **桌宠启动与桥接**：更新源码后，从仓库根重新运行 `./install-dsh-plugins.ps1`。它会修复指向同一份源码旧目录的联接，包括目标已消失的联接。已有的权限、启动选项以及用户自选的插件目录会保留。重新加载或重启 DSH 以使用新位置。
- **共享 SSH**：从新包目录重新构建，并按[共享 SSH 的升级步骤](dsh-shared-ssh/README.md#从仓库旧目录升级)重新执行 DSH 的本地包安装命令。
- **桌宠便携包**：ZIP 仍使用 `dsh-plugin/` 和 `dsh-bridge-plugin/`，由包内的安装脚本挂载。共享 SSH 单独安装。

## 添加插件

在本目录按包名新建子目录，维护该包的版本、依赖、Cordis 入口、说明和验证命令，并在上表登记。需要随桌宠发布时，再更新根目录的 `package.ps1`、安装脚本和对应的安装回归测试。
