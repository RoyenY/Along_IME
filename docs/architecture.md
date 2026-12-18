# 源码导览：从按键到选词

藏狐拼音是一个离线 Windows 桌面程序。打开 VS Code，选「文件 → 打开文件夹」，打开仓库根目录。先从 [Program.cs](../Program.cs) 的 `Main` 开始。

## 用到的技术

| 技术 | 在这个项目里做什么 |
| --- | --- |
| C# | 写输入状态管理、查词排序、选词记忆和界面逻辑。 |
| .NET Framework | 提供 Windows 上的运行环境，以及文件、压缩和数据序列化等基础功能。 |
| WinForms | 创建托盘菜单、设置窗口、候选栏和拼音浮窗，管理点击事件与动画计时器。 |
| Win32 API | 用 `SetWindowsHookEx` 接收按键，用 `GetGUIThreadInfo` 查前台控件的光标位置，用 `SendInput` 提交确认后的文字。C# 通过 `DllImport` 调用这些接口。 |
| Windows UI Automation | 当应用的系统光标位置不可用时，尝试从辅助功能接口读取文本插入点。 |
| GDI+ / System.Drawing | 绘制候选、藏狐和透明边缘，生成张嘴与闭嘴之间的过渡帧。 |
| Rime Ice 词库 | 提供简体中文字符、词组、拼音和词频权重。词典文件编译时被嵌入程序。 |

界面和拼音引擎在同一个进程中，通过 C# 方法调用传递输入和候选。

```mermaid
flowchart LR
    Keys["实体键盘"] --> Hook["PhysicalKeyboard"]
    Hook --> Window["KeyboardWindow"]
    Window --> Engine["Pinyin.Find"]
    Engine --> Window
    Window --> View["预编辑浮窗与候选栏"]
    Choice["点击或按数字选词"] --> Window
    Window --> Input["WindowsInput.Text"]
    Input --> App["前台应用的输入框"]
```

## 建议阅读顺序

1. [Program.cs](../Program.cs) 的 `Main` 和 `LoadPinyin`。看程序启动、内嵌词库加载和托盘程序如何保持运行。
2. [KeyboardWindow.cs](../KeyboardWindow.cs) 的 `HandlePhysicalKey`、`SetComposition` 和 `Commit`。这是把按键、候选界面和提交串起来的主线。
3. [Pinyin.cs](../Pinyin.cs) 的 `Find`、`CompleteWord`、`Combine` 和 `Learn`。看完整词、补全、长串切分与个人选词如何影响排序。
4. [PhysicalKeyboard.cs](../PhysicalKeyboard.cs) 的 `OnEvent`，以及 [WindowsInput.cs](../WindowsInput.cs) 的 `Text`。前者接收按键，后者把确认后的内容发给 Windows。
5. [PreeditWindow.cs](../PreeditWindow.cs) 的 `Display`。看未确认的拼音怎样通过浮窗贴到光标位置，确认后才写入应用。

外观相关功能看 [FoxAnimation.cs](../FoxAnimation.cs) 和 [KeyboardWindow.cs](../KeyboardWindow.cs) 的 `AdvanceMotion`、`LayoutCandidates`。设置界面和数据保存分别在 [SettingsWindow.cs](../SettingsWindow.cs) 和 [KeyboardPreferences.cs](../KeyboardPreferences.cs)。

## 用一个例子把代码串起来

输入 `nihao` 后，`SetComposition` 更新拼音缓冲区并调用 `pinyin.Find`。引擎先考虑你选过的同音词，再参考词库和词频。按 **1** 后，`Commit` 将选中的「你好」提交到当前应用，并更新本地选词次数。若先选「你」、再选「好」，程序还会记录整组的拼音和文字。

在 VS Code 的全局搜索（**Ctrl+Shift+F**）中按顺序查找 `SetComposition`、`pinyin.Find`、`Commit(` 和 `WindowsInput.Text`，可以顺着这个例子找到每一层。
