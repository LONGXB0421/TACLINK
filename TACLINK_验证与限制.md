# 战术数据链 TACLINK v1.2.1 · 验证与限制

**作者 LONGXB**

**2026-12-29，Windows x64。** 本机组合验证通过 264 项，另有真实公网匹配验证 34 项。数字按日志中的 PASS 行统计。用同一台电脑上的两个独立进程访问公网匹配服务。没有用两台异地电脑、真实塔科夫、用户窗口或实体麦克风测试。

## 交付文件与启动

- [下载主程序](https://github.com/LONGXB0421/TACLINK/releases/download/v1.2.1/TACLINK.exe)。[便携压缩包](https://github.com/LONGXB0421/TACLINK/releases/download/v1.2.1/TACLINK-v1.2.1-win-x64.zip)内只有同一个 EXE。解压到新建空目录后逐字节校验，启动看到 WebView2 子进程，退出码为 0。单文件验证构建另测了内嵌帮助、许可和整套界面操作。
- 需要 Windows x64、.NET Framework 4.8 和 Edge WebView2。内嵌两个托管程序集和原生加载组件，首次运行释放 WebView2Loader.dll 到本机应用数据目录下的 SquadCallouts/Loader。加载前核对文件摘要。未注册系统服务或写入开机启动。
- 界面示例可查看 [创建异地房间](docs/images/taclink-room.png) 和 [拖动定位](docs/images/taclink-position.png)。两张都来自独立的原生测试窗口。

## 异地房间

**任何人都能做房主。** 房主的程序保留房间、密码核对、成员权限和转发逻辑。只有明确创建或加入 P1/ 房间才启用 PeerJS 匹配。双方通过 WebRTC 有序数据通道传输，内部继续使用房间 TLS，按邀请中的临时证书指纹校验房主。口令词、麦克风音频、窗口标题和定位截图不会通过报点协议发送。请保管好邀请，房主仍能处理转发的图片和坐标。

- 使用两个独立 Windows 进程和独立 WebView2 数据目录，通过公共匹配创建密码房。第一次故意填错密码，拒绝后重新填正确密码成功加入。验证房间显示连接类型、双方初始均未开报点或定位，以及房主窗口最小化后仍能收发。
- 房主发出 59,721 字节、队友发出 59,887 字节的测试报点消息，均含 9 字节应用头。两张自绘图经多块发送、解码，核对中心颜色、回执、撤回、单独开启坐标、解散后队友断连和清空历史。测试结束后关闭临时房间。未把邀请发给其他人。
- 公共匹配并非自管服务。匹配服务处理临时连接标识和网络协商信息，ICE 可能使用 STUN 或 TURN。直连时双方可能得知彼此 IP。不同运营商、严格 NAT、防火墙、服务可用性都会影响成功率。没有测到跨运营商的真实往返时间，也未强制测试 TURN。弱网或掉线后请核对房间状态，必要时重新加入。局域网 T1/ 通道仍可独立使用。
- 代码内置 [PeerJS 1.5.5](https://www.npmjs.com/package/peerjs/v/1.5.5)，使用 [PeerJS 数据连接](https://peerjs.com/client/api/data-connection) 和 [公共匹配服务](https://peerjs.com/client/faq)。[MIT 许可](运行库/PeerJS-LICENSE.txt)已内嵌。

## 窗口、位置和语音

- 通用模式用 [Windows 顶层窗口枚举](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumwindows)列出可选窗口。只在用户打开选择器或刷新时读取列表。逐一绑定两个自建窗口并通过系统单窗口采集核对中心像素。前台切换、快捷键和语音触发事件由测试构建模拟。没有向其他程序发送按键或读取用户画面。关闭或解除绑定后没有回退到桌面。联网报点可继续接收，尚未写出的图片取消发送。进房清空本机试报。
- 核对 270 种窗口尺寸、负坐标、多种宽度、靠边和放大组合。另测拖动、点选、数值、方向键、取消、缩放、调整窗口大小、保存与重读。100% 对齐可移动范围的末端。浮窗以客户区为基准，截图取自窗口，带标题栏应用的画面中心可能与内容区中心略有差异。
- 语音只枚举 [Windows 活跃录音端点](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nf-mmdeviceapi-immdeviceenumerator-enumaudioendpoints)，核实[端点类型](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/ne-mmdeviceapi-endpointformfactor)、硬件父设备和已知混音名称。只开启选中的同一端点，不读取音频回放。无法确认来源或驱动分类不准确可能导致设备被过滤。无法靠软件保证驱动永不误报类型。
- 在只提供虚拟音频输入的测试环境中，未列出任何可选麦克风。用内存合成的中文「报点」测试 16 kHz、16 位、单声道短块输入，命中一次。输入结束后停止，拒绝无效设备标识，同名不同设备不匹配。验证构建禁止真实开麦。识别方式为[本机音频流输入](https://learn.microsoft.com/en-us/dotnet/api/system.speech.recognition.speechrecognitionengine.setinputtoaudiostream?view=netframework-4.8.1)，没有说话人认证。外放声音若进入实体麦克风，仍可能触发。

## 房主报点核对

输入画面来自程序内置的自绘练习场景，使用正式报点发送和绘制流程。测试程序在写入网络前暂停，核实房主已经看到同一张图的中心红框，且队友此时没有收到照片。延迟超过 2.2 秒显示「未确认」，放行后更新为「已转发」，队友端的 JPEG 与预览原始字节逐字节相同。转发确认不会重置图片时间或增加第二条记录。

另测了单人房、隐藏小窗、回看时触发口令、两人同时报点、不同成员使用同一编号、等待发送时按撤回、旧版回传完整图片等情形。新版发送端自己显示原图，房间只需发回一条简短状态。旧客户端仍能收图和撤回。

## 验收范围

| 环节 | 检查结果 |
| --- | --- |
| 启动与进房 | 初始 0 张，示例仅在手动选择时出现。进房清掉演练图。加入密码房后计时器为空、麦克风未开、定位与报点均关闭。加载已保存偏好也不会启动采集。 |
| 房间 | 本机三条 TLS 连接。错误密码拒绝，房主可移出成员和切换地图，非房主不能换图，房主退出后连接断开。仅开启位置的成员收不到报点图。 |
| 窗口报点 | 实测抓取程序自建的紫底黄块窗口，输出 768 × 432，中心颜色和边缘颜色正确。空黑图及不完整图被拒绝。另一端收到的合成图片能在一体版显示、回看、隐藏和撤回。 |
| 语音 | Windows 中文识别器加载了本地口令语法。用文字模拟识别，目标词命中，普通语句不触发。未测试真实人声和背景噪声。实战模式在识别命中时取一帧，不做预录。「提前量」只用于模拟演练。 |
| 定位 | 公开样例解析得到 X 7.86、Y 38.06、Z −27.57、水平朝向约 15.32°，以 +Z 为起点朝 +X 测量。未分享朝向时，队友收到的角度为空。本机可保留自己的角度计算相对方向。 |
| 定时和回收 | 模拟专用键只在临时验证目录生成测试 PNG。三次定位获房间确认后均由系统移入回收站。普通图、启动前已有图、多张图、旧时间、未获确认、状态变化、取消时的文件均保留。连续三次失败自动暂停。 |
| 功能隔离 | 关队友位置后仍可收报点、回看和撤回。关报点后位置不消失。新一局清空旧位置并结束定时任务，房间和报点功能仍可用。 |
| 界面 | 验证 13 张图的切换、附近视图、列表、临时显示和 390 至 1320 像素布局。桌面原生窗口另有最小尺寸。 |

## 性能和资源

- 一轮 960 × 540 自建窗口采样，首张取图与压缩 124 ms，接下来六张 63–77 ms。单独测试 6610 字节报点的本机房间回送约 15 ms。通用窗口经按键处理器进入房间的一次取图与压缩为 54 ms。不同环节的测量不能当作实战端到端延迟，游戏分辨率、驱动、语音识别和网络都会影响结果。
- 设为 2 秒时，三次模拟专用键的间隔为 2011 ms 和 2008 ms。任务串行，不重叠触发。文件系统和游戏写图开销仍存在。
- 位置采用 0.1 米量化的三轴坐标，消息包含房间槽位、地图、局次、采样耗时和序号。默认每 5 秒 14 字节，折合每人每分钟 168 字节的上行位置内容。分享朝向最多 192 字节。还需另计 TLS、TCP、组帧、房间控制和确认。房主的程序负责转发启用者的数据，房主关闭本机显示后仍需承担转发流量。
- 普通报点有独立授权和消息类型。JPEG 最大 60,000 字节。仅发送主动报点图片，不上传语音和定位截图。房间使用临时证书和邀请指纹，房主是中转节点，可处理房间内转发的数据。T1/ 邀请包括私网地址与端口，P1/ 邀请包括临时匹配标识与证书指纹。仅与信任的队友分享。
- 用户点击「保存设置」或「应用并保存」后，本机偏好位于 `%LOCALAPPDATA%\SquadCallouts\preferences.json`，包括手工输入的口令词。设置不含房间密码、所选窗口、设备名称、截图路径、位置记录、麦克风音频或授权开关。WebView2 在同一应用数据目录创建自己的运行缓存。

## 地图与使用前提

[公开截图文件名样例](https://blog.devkey.jp/en/posts/escape-from-tarkov-screenshot-location/)和 [TarkovMonitor 相关实现](https://github.com/the-hideout/TarkovMonitor/blob/master/TarkovMonitor/GameWatcher.cs)用于核对格式。坐标来自截图时刻的相机，无法据此得出敌人位置，也无法保证队友此刻仍在该点。若游戏版本更换命名格式，请先用本地文本验证，无法匹配时不要开启自动上传。

二维图使用 [tarkov.dev 的地图数据](https://github.com/the-hideout/tarkov-dev/blob/main/src/data/maps.json)中的范围和选取的地标坐标，按统一坐标轴自行绘制。10 张地图含 129 个地标。航站楼、迷宫和破冰船仅显示坐标网格。数据项目的 [MIT 许可](https://github.com/the-hideout/tarkov-dev/blob/main/LICENSE) 随附于 [运行库/地图数据许可.txt](运行库/地图数据许可.txt)。未使用游戏模型、官方地图图片或[另有限制的社区 SVG 地图](https://github.com/the-hideout/tarkov-dev-svg-maps#%EF%B8%8F-license--use-restrictions)。地标图不提供楼层、掩体、路线或撞墙判断。

报点使用 [Windows 单窗口采集接口](https://learn.microsoft.com/en-us/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow)。定位使用系统按键和文件名解析，成功清理使用 [Windows 回收站操作](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperation-setoperationflags)。普通报点不依赖游戏截图文件。定位清理不读取像素，且没有永久删除的回退逻辑。系统回收站容量和保留策略由 Windows 管理，不能保证长期可还原。

软件未经游戏官方或反作弊厂商认证。[BattlEye 常见问题](https://www.battleye.com/support/faq/)说明覆盖层的接受情况受具体游戏开发者规则影响，宏类工具可能受限。未能核实当前版本对定时发键和队友位置显示的许可。请先核对[游戏许可协议](https://www.escapefromtarkov.com/legals/license_agreement)和官方说明。不要尝试规避游戏或反作弊软件的限制。

内嵌的 WebView2 组件来自 [Microsoft.Web.WebView2 1.0.4443.33](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4443.33)，附带原有 LICENSE.txt 与 NOTICE.txt。程序以 LONGXB 署名，未使用 Windows 代码签名证书。请从项目 Release 下载，校验 SHA-256。
