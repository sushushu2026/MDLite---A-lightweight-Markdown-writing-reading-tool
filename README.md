# MDLite

MDLite 是一款面向 Windows 的本地 Markdown 阅读与编辑工具。直接打开 .md 文件即可使用，支持最多三个分窗对照、同步滚动、章节大纲、查找替换、图片粘贴、公式、Mermaid 图表和 PDF 导出。

## 开源组件与署名

编辑器基于 [Vditor](https://github.com/Vanessa219/vditor)（MIT，Copyright © 2019 B3log 开源），使用 [Lute](https://github.com/88250/lute) 解析 Markdown，使用 KaTeX、Mermaid 和 highlight.js 渲染公式、图表与代码。桌面端基于 .NET WPF 和 Microsoft WebView2。

**请阅读 [第三方组件及许可证说明](THIRD_PARTY_NOTICES.md)**，其中区分直接依赖、随包资源与构建工具。[licenses](licenses/) 收录上游随包的许可和声明。各组件版权归其权利人所有。MDLite 自有源码未指定开源许可证。

## 从源码运行

在安装 .NET 8 SDK、WebView2 Runtime 和 PowerShell 7 的 Windows x64 电脑上，从项目根目录执行以下命令。首次构建需要访问 npm 和 NuGet。

~~~powershell
./scripts/fetch-deps.ps1
dotnet build ./src/MarkLite.sln
dotnet run --project ./src/MarkLite/MarkLite.csproj
~~~

安装 Inno Setup 6 后，可执行以下命令生成自包含程序和安装包。发布脚本会重新生成 release/app 和 release/setup，请勿将其他文件放在这些目录中。

~~~powershell
./scripts/build-release.ps1 -SelfContained $true
~~~

## 使用提示

- Ctrl+E 在阅读与即时编辑之间切换。Ctrl+F 查找，Ctrl+H 在编辑模式下替换。
- Ctrl+Shift+P 打开命令面板。编辑时在行首输入 / 可选择插入操作。
- 图片一般保存在文档同级的 assets 文件夹。迁移文档时请一起复制图片。
- 自动保存默认关闭。设置、历史和恢复数据位于 %AppData%\MarkLite，不随源码提交。
