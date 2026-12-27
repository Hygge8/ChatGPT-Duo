# 双窗 · 桌面账号助手

让两个账号各自保持登录。主账号继续使用原来的桌面客户端，备用账号另开一个窗口。两个窗口可以同时工作，切换时无需退出。

[下载便携版](https://github.com/Hygge8/ChatGPT-Duo/releases/latest) · [本地数据说明](SECURITY.md)

![双窗的中文界面，图中为模拟用量](docs/preview.png)

> 图中用量为示例。工具只显示官方编程助手返回的额度，没有普通网页聊天的剩余消息数。

## 第一次使用

1. 在 64 位 Windows 10 或 11 上，从微软商店安装带编程助手的 ChatGPT 桌面版，先用主账号登录一次。
2. 下载发行版中的 `ChatGPT-Duo.exe`，放在固定目录后双击运行。需要系统的 .NET Framework 4.8。无需管理员权限。
3. 在右侧「备用账号」点「打开桌面版」，在新开的官方窗口登录第二个账号。请通过头像核对两个账号的身份。
4. 点「刷新全部额度」，查看各自剩余比例和本地重置时间。用量只在点击刷新时查询，低于或等于 10% 时进度条变为橙色。
5. 按需在两张卡片上分别点「创建桌面快捷方式」。之后直接双击快捷方式即可打开或唤起对应客户端。改名只修改面板备注。

## 日常使用

- **切换窗口**　已打开的窗口会被唤起，最小化的窗口会尝试恢复。窗口状态不代表账号登录状态。系统限制前台激活时，可从任务栏切换。
- **网页版**　使用微软 Edge 的两个独立数据目录打开官方网站，首次需要分别登录。桌面登录不会自动传给网页。若只使用普通浏览器，也可以直接使用[官方双账号功能](https://help.openai.com/zh-hans-cn/articles/20001068-using-multiple-chatgpt-accounts-on-web-and-mobile)。
- **独立使用**　两个账号的本地会话、设置和云端权益各自独立。工具不转移额度、不自动换号、不接管正在运行的任务。两个窗口若打开同一个代码目录，请避免同时修改同一文件。
- **查询失败**　检查登录状态和网络，再尝试刷新。未提供时间或额度时会显示提示。官方客户端更新后，启动参数或[用量查询接口](https://learn.chatgpt.com/docs/app-server)可能变化。

## 从源码构建

在仓库根目录的系统命令行运行以下命令。

```powershell
.\build.ps1 -Test
```

生成的程序和模拟预览图位于 `dist`。构建使用系统自带的编译器和图形库，无需下载第三方依赖。基础测试不向账号服务发送请求。要另外检测已打开的主窗口并实际查询主账号额度，运行 `.\build.ps1 -CheckClient`。

两个快捷方式分别调用 `ChatGPT-Duo.exe --open main` 和 `ChatGPT-Duo.exe --open second`。

## 项目说明

这是独立编写的非官方工具。设计参考了[多窗口管理](https://github.com/AI-Native-Lab/chatgpt-multi-accounts)、[桌面窗口切换](https://github.com/kociden/chatgpt-switcher)、[用量查看](https://github.com/Gerson369/chatgpt-codex-switch)和[浏览器账号切换](https://github.com/jzoker/chatgpt-account-switcher)的使用场景。程序不依赖这些项目，也无需安装浏览器扩展。
