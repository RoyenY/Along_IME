# Along_IME· 藏狐中文输入法

![哈欠模式演示：藏狐张嘴，候选栏盖住一点脸颊，选字后原地闭嘴](docs/yawn.gif)

适用于 Windows 10 和 11 的离线简体拼音键盘。输入时藏狐张嘴展开候选，选字后收起。

[下载 Windows 版本](downloads/Along_IME-windows.zip?raw=true) · [在 VS Code 阅读源码](docs/architecture.md)

<img src="docs/tray-icon.png" width="24" height="24" alt="Windows 通知区的闭嘴藏狐图标"> 在 Windows 通知区右键点击这个小图标，可以打开设置。

1. 解压下载的 ZIP 后，打开 `Along_IME.exe`。程序会在 Windows 通知区运行。
2. 点击其他应用的输入框，用实体键盘输入 `nihao`。带下划线的拼音显示在光标所在行，藏狐张嘴滑出带编号的汉字候选。
3. 按 **空格**选择高亮候选，按候选的数字编号选词，也可以点击候选。选完后候选栏收回。藏狐在原地闭嘴，默认停留 1.5 秒再消失。

| 按键 | 功能 |
| --- | --- |
| 单按并松开 **Shift** | 切换中文和英文。中转英时，当前未选字的拼音会按原字母输入。Shift 组合键保留原功能。 |
| **↑ / ↓** | 移动候选高亮。 |
| **− / +** | 候选上一页或下一页，主键区和数字小键盘均可用。 |
| **Backspace** | 删除当前拼音的最后一个字符。 |
| **Enter** | 按原样输入尚未转换的拼音。 |
| **Esc** | 取消当前拼音。 |
| **Ctrl+Alt+K** | 展开或收起可点击的屏幕键盘。 |
| **Ctrl+Alt+Space** | 备用中英文切换键。 |
| 同时按住 **Ctrl+Alt+Shift** 后松开 | 程序已在托盘运行时，暂停或启用输入法。三个键须单独组合，不带字母。 |
| **Ctrl+Alt+Shift+L** | 在设置创建启动快捷键后，可在程序已退出时启动它。 |

右键点击 Windows 通知区的闭嘴藏狐图标，选择 **设置**。这里可以选每行 1–9 个候选、修改颜色、开启透明背景、隐藏右侧形象，或分别替换右侧形象和托盘图标。更换图片后，程序会在本机保存副本。四角缩放区与背景同色，拖动即可调整大小。紧凑候选栏继续跟随光标，并按候选内容自动伸缩。

「闲置时」可选择 **始终显示**或**延时隐藏**。始终显示时，藏狐闭嘴停在原地。延时隐藏可设为 0–60 秒，精确到 0.1 秒，从闭嘴动画结束后开始计时。

在 **设置 → 外观 → 右侧形象** 选择 **哈欠**。这个样式在输入时张嘴，候选栏按内容调整宽度，右端盖住一点脸颊。选字后藏狐在原地闭嘴。开启 **透明背景** 后，候选词之间可以透出下方的内容。

![新版设置窗口](docs/settings.png)

设置里也可以开启 **登录 Windows 时启动**或创建 **Ctrl+Alt+Shift+L** 启动快捷键。两个选项均在勾选并保存后生效。移动程序文件后，重新打开设置并保存可更新启动路径。

用 `xi'an` 明确分隔音节，用 `v` 输入 **ü**。词库支持常见词组、首字母简拼、部分拼音补全和长拼音切分。选过的词会提高排序，分段选完的词可以记成整组。选词记录存放在本机 `%LOCALAPPDATA%\LotusKeyboard\words.tsv`。

拼音预编辑用光标位置的浮层呈现，选字或确认后才会写入应用。它优先跟随应用提供的系统或辅助功能光标。无法获取光标位置时，会显示在鼠标附近。英文模式交回 Windows 键盘处理。如果 Windows 当前还有另一个中文输入法在接收输入，可先把 Windows 输入切换到 ENG。Windows 可能会限制对管理员应用和安全桌面的输入。

## 输入演示

![默认藏狐样式的打字演示](docs/typing.gif)

输入拼音后，按候选旁的数字确认，也可以用鼠标点击。按 **+ / −** 翻页。

| 输入 | 可选结果 |
| --- | --- |
| `nihao` | 你好 |
| `mu` 或 `miu` | μ |
| `alpha`、`pai`、`jifen` | α、π、∫ |
| `xiaoku`、`aixin`、`canghu` | 😂、❤️、🦊 |

表情以 Unicode Emoji 字符输入。

## 构建

在 PowerShell 运行 `./build.ps1` 生成 `Along_IME.exe`。脚本使用 Windows 的 .NET Framework 编译器，生成的程序内嵌词库，可离线使用。

想看功能实现，可以先打开 [Program.cs](Program.cs)，再读 [KeyboardWindow.cs](KeyboardWindow.cs) 中的 `SetComposition` 和 `Commit`。完整路线和技术分工见[源码导览](docs/architecture.md)。

## 词库来源

程序使用 [Rime Ice 8105 字表](https://github.com/iDvel/rime-ice/blob/main/cn_dicts/8105.dict.yaml)和 [Rime Ice 基础词库](https://github.com/iDvel/rime-ice/blob/main/cn_dicts/base.dict.yaml)，许可证为 GPL-3.0。原始 Git blob 分别为 `b2e80ec5231c972898e573b412f0378320b08adb` 和 `46f83298634f10db42e197457430f32ae0df24e8`。基础词库以原样压缩在 `data/rime-ice-base.dict.yaml.gz`，程序索引其中权重至少为 100 的词条。上游说明随数据保留，许可证位于 `data/COPYING-rime-ice.txt`。程序还附带 `data/phrases.tsv` 中的常用短语。

本项目源码使用 [GPL-3.0](LICENSE) 许可。

## Tibetan fox artwork

The built-in ImageGen tool produced `data/tibetan-fox-yawn.png` using the supplied fox photos as references and `data/tibetan-fox-closed.png` using the yawning illustration as an edit reference. The executable embeds both poses and animates the lower jaw between them.

The optional yawn style uses `data/tibetan-fox-b-yawn.png`, a horizontal mirror of the approved illustration, and `data/tibetan-fox-b-closed.png`, its matching closed pose.

<details>
<summary>ImageGen prompt</summary>

Create one transparent PNG desktop mascot sprite for the right end of a custom Pinyin keyboard. The two attached photos are visual references only: use the first attached reference (resting fox) for the clearly wide yawn and the second attached reference for the left-facing angle of the right-hand fox. Generate a single Tibetan sand fox (Vulpes ferrilata) head and a little neck in naturalistic gouache with softly textured sandy and silver-grey fur, distinctive boxy cheeks, small ears and narrow eyes. Strong LEFT-facing three-quarter view so the mouth is open to the left. Give the fox an unmistakably wide yawning mouth like the photo, with a visible upper lip, dark interior, wide gap, lowered jaw and subtle tongue, no prominent teeth. The open gap should be easy to read at 150 pixels, from approximately 55% to 78% down the image. Keep the tip of the nose near the left edge and the whole head otherwise tightly framed. Real transparent cutout around the outer silhouette and clear transparent space to the LEFT of the jaws, all the way to the canvas edge, so an actual app panel can feed into the mouth from the left. No scenery, other animals, people, text, UI, keyboard, shadow or framing. A warm calm Tibetan fox, one isolated head only.

</details>

<details>
<summary>ImageGen prompt for the closed pose</summary>

Create a transparent PNG animation frame by editing THIS exact supplied Tibetan sand fox illustration. Change only its jaw position: close the open mouth fully and naturally, with the lower jaw raised up to meet its upper muzzle, forming a distinct lips-together closed mouth. The lower mouth, tongue, and open cavity should disappear, replaced by natural short chin fur and the remaining neck. Keep the frame/canvas dimensions and crop, distinctive squinting expression, fur pattern, head angle, nose position, eye position, ear silhouettes and sizes, right-side cheek silhouette, coloring, and gouache texture literally aligned to the existing reference. This is a matching second animation frame for a desktop mascot so all unaffected pixels should remain visually consistent and the head should not turn, shrink, re-center, or move up/down. Keep full alpha transparency outside silhouette including at left and under muzzle. One isolated fox head. No added background, scenery, captions or elements.

</details>

The notification-area icon now uses the same closed-mouth Tibetan fox as the panel. The earlier front-facing illustration remains available at `data/tibetan-fox-tray.png` and can be loaded as a custom icon.

<details>
<summary>ImageGen prompt for the notification-area icon</summary>

Create one square transparent Windows system-tray icon depicting the same Tibetan sand fox in the attached mascot illustration, viewed straight from the front, mouth closed, with a characteristic broad boxy cheek ruff, narrow deadpan eyes, tiny dark nose, and two small triangular ears. Retain its muted sandy-brown and silver-grey colors. Use a clean, simplified, bold version of the same gouache style with high contrast between the ear and cheek shapes and against a Windows taskbar. Centre the entire head with 5% clear space around all sides. Make the square fox face unmistakable at 16 by 16 pixels, using minimal texture and no fine outline, no text, no badge, no drop shadow, no body, and true transparent background.

</details>
