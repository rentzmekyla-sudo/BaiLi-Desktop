# 白璃桌宠 · BaiLi Desktop

<img src="assets/expressions/expression-02.png" width="155" align="right" alt="开心的白璃">

给 Windows 上的 Codex 添一只白龙。工作时她会切换表情，完成后播报本轮用量。你可以让她跟着 Codex 跨屏移动，也可以在副屏给她留个角落。

**[下载 Windows x64 便携版](https://github.com/rentzmekyla-sudo/BaiLi-Desktop/releases/latest)** · Windows 10 / 11 · MIT

## 开始使用

1. 在 Releases 的 Assets 下载 BaiLi-Desktop-win-x64.zip，完整解压，双击 BaiLi.cmd。便携包附带 .NET 10 Desktop 和 Node.js 24，无需另装开发工具。
2. 左键看用量、再点听台词、第三次收起。拖到屏幕一角松手即可吸附。
3. 右键打开小账本，勾选「跟随 Codex 窗口」，或取消后选择独立显示器。找不到桌宠时可以通过系统托盘切换跟随模式。
4. 「随 Codex 启动」是独立开关，会在 Codex 配置中注册本地 MCP 服务。移动或删除目录前请先关闭该项，再退出桌宠。

## 用量与跟随

右键 → 每日 Token 统计。默认组合图用紫柱表示总 Token（左轴），绿线表示输入缓存命中率（右轴）。没有输入的时段不画命中率。悬停查看数字，也可以切换折线图、条形图和明细表。

- 点击热力图中的日期查看 24 小时用量；选起止日期后点「查看区间」，或点「全部」查看从最早用量记录到今天的数据。
- 区间命中率按缓存输入总量除以输入总量计算。首次打开会重建本地缓存，重复的用量事件只计一次。
- 「随 Codex 关闭」可独立开关。检测到 Codex 退出持续 3 秒后才关闭桌宠，最小化不会触发退出。

## 数据与兼容性

- 解析 CODEX_HOME（默认 ~/.codex）下的会话和已归档日志。统计缓存与偏好在 baili-desktop 子目录。支持全部本地历史用量、缓存命中率、上下文估计和日志中的官方额度。多窗口时统计采用最近更新的会话，可能与前台窗口不同。
- 默认不联网查余额。第三方接口按服务商名称匹配，需自行配置兼容的 HTTPS 地址及查询密钥，详见 [Balance.txt](Balance.txt)。Token 统计不是账单。
- 桌宠通过本机回环接口读取用量和会话标题。启用 MCP 后，可查询额度与每日用量。可选的提示词优化会把输入草稿交给 Codex CLI 处理并消耗额度，需要另装 [prompt-optimizer](https://github.com/github/awesome-copilot/tree/main/skills/prompt-optimizer)。
- 窗口跟随针对官方 Windows Codex Desktop。其他客户端可使用独立模式。程序未做商业签名。

## 源码构建

Windows x64，.NET 10 SDK、Node.js 24，PowerShell 7。在仓库根目录执行：

~~~powershell
./build.ps1
dotnet run --project tests/Checks.csproj
node tests/balance.mjs
./BaiLi.cmd
~~~

源码构建使用系统运行时；便携发行包在 runtime 目录额外包含 Node.js 和 .NET 运行时及对应许可。

## 来源

基于 [778262/codex-dragon-pet](https://github.com/778262/codex-dragon-pet/tree/41eb46f7043eb43c088734d295e2ac958c00da04) 二次开发，保留原作者 bschili 的 [MIT 许可](LICENSE)与角色素材。白璃版增加双屏选择、跟随切换、可选中转余额、会话解析缓存与中文互动台词。非 OpenAI 官方产品。
