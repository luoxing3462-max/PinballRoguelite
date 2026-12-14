# PinballRoguelite

[在线试玩](https://luoxing3462-max.github.io/PinballRoguelite/) · Unity 6.3 LTS 竖屏 2D 弹珠 Roguelite

## 怎么玩

- 点击主页右下角的弹簧进入当前 LEVEL。每 10 关挑战一次 Boss。
- 轻点「发射」快速出球，长按蓄力后松开发射。长按右侧「长按连续发射」会以随机力度连续出球，松开停止。
- 消灭全部怪物后，确认结算即可进入下一关。弹药耗尽且所有在场弹珠及延迟伤害结算完毕后，若仍有怪物存活，则返回主页重试当前关。
- 点击战斗右上角的暂停按钮可继续、重新开始或退出。同一关重试时，初始布局保持一致。

## 本地运行

1. 使用 Unity `6000.3.27f2` 打开项目。
2. 打开 `Assets/Scenes/Main.unity`，点击 Play。
3. 关卡生成范围和 Boss 间隔配置见 [ContinuousLevels.json](Assets/Resources/Gameplay/ContinuousLevels.json)。

## WebGL 试玩构建

WebGL 构建与开发源码分离，输出位置固定为 `Builds/WebGL`。构建前需在 Unity Hub 为 Unity `6000.3.27f2` 安装 **WebGL Build Support** 模块；项目已经配置为 780×1688 竖屏、Brotli 压缩和浏览器端解压回退，适用于 GitHub Pages 静态托管。

构建脚本启用 Brotli、浏览器解压回退、文件名哈希和数据缓存，使用体积优先的 WebAssembly 和 IL2CPP 配置。加载器只对带内容哈希的 data、wasm 和 framework.js 压缩文件使用 Unity 的 immutable 缓存。更新后文件名随内容变化，未变化的文件可直接复用。不要手动替换同一哈希文件的内容。网页保留进度条，加载完成后直接进入主页。脚本在结束时恢复原来的启动闪屏设置。发布前检查 `Build` 下的 `*.wasm.unityweb` 和 `*.data.unityweb`，确保两者都随同一个版本的 `index.html` 和加载器上传。

旧 UI 复用 `BattleUI_V2` 已引用的中文字体。原始 `NotoSansSC-VF.ttf` 保存在 `Assets/UI/Gameplay/Fonts/`，放回 `Resources` 会使整套字体重新进入首次下载。

使用新建的浏览器上下文，通过本地 HTTP 静态服务对比冷启动。将下载限为 20 Mbps，延迟设为 50 ms，在网络面板记录 Build 文件的实际传输大小，从导航开始计时至主页可见。旧版未预压缩时，服务器应对原始 data 和 wasm 启用 gzip。新版直接返回 unityweb 文件，由 Unity 加载器解压。随后点击开始并检查发射和暂停。

1. 在 Unity 菜单选择 `Pinball Roguelite > Build WebGL For GitHub Pages`。
2. 构建完成后，用任意本地 HTTP 服务打开 `Builds/WebGL/index.html`；不要直接双击 HTML 文件。
3. 首次发布前建立 GitHub 仓库并启用 Pages 的 `GitHub Actions` 来源；仓库内的 `.github/workflows/deploy-pages.yml` 会发布 `Builds/WebGL`。
4. 更新试玩版时，先确认旧的 `Builds/WebGL` 可以被替换，再备份并清空该发布目录、重新构建，并提交 `Builds/WebGL` 与相关源码改动。

`Builds/WebGL` 是唯一允许提交的构建目录；`.gitignore` 会排除 Unity 的 Library、Temp、Logs、Cache 等本机缓存。
