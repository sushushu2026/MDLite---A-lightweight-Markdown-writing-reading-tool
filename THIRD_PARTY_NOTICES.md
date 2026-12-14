# MDLite 第三方组件及许可证说明

本清单依据项目文件、依赖下载脚本、Vditor 包内文件及上游许可说明整理。源码仓库不提交 deps、NuGet 缓存、发布程序或安装包。构建时会获取第三方代码，自包含发布还会带入运行库。以下声明不改变各上游的授权条件。

## 直接依赖和运行环境

| 名称及来源 | 用途与版本依据 | 许可证与署名 |
| --- | --- | --- |
| [Vditor](https://github.com/Vanessa219/vditor) | 即时编辑与预览，scripts/fetch-deps.ps1 锁定 3.10.9 并校验下载包 SHA-512 | [MIT 原文](licenses/Vditor.txt)，Copyright (c) 2019 B3log 开源, b3log.org |
| [.NET](https://github.com/dotnet/runtime) / [WPF](https://github.com/dotnet/wpf) | .NET 8 Windows 桌面框架 | [MIT](https://github.com/dotnet/wpf/blob/main/LICENSE.TXT)，.NET Foundation 及贡献者，另见[运行库第三方声明](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT) |
| [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40) | SDK 1.0.2903.40，嵌入网页及宿主通信 | Microsoft Corporation，[SDK 许可原文](licenses/WebView2.txt)及[第三方声明](licenses/WebView2-NOTICE.txt)。Edge WebView2 Runtime 单独安装，适用微软的运行时条款 |

## 经 Vditor 引入的开源代码

Vditor 的许可不替代下列组件各自的许可。下表的来源链接供核对，未从随包文件确认的版本不作推断。

| 项目 | 作用 | 上游声明 |
| --- | --- | --- |
| [Lute](https://github.com/88250/lute) | Markdown 解析及即时编辑 DOM 序列化 | [木兰宽松许可证第 2 版，MulanPSL-2.0](https://github.com/88250/lute/blob/master/LICENSE)，88250 及贡献者 |
| [Mermaid](https://github.com/mermaid-js/mermaid) | 流程图等图表 | [MIT](https://github.com/mermaid-js/mermaid/blob/develop/LICENSE)，Copyright (c) 2014–2022 Knut Sveidqvist |
| [KaTeX](https://github.com/KaTeX/KaTeX) | 数学公式及随包字体、mhchem 扩展 | [KaTeX 主代码 MIT](https://github.com/KaTeX/KaTeX/blob/main/LICENSE)，Copyright (c) 2013–2020 Khan Academy and other contributors，字体和扩展以各自声明为准 |
| [highlight.js](https://github.com/highlightjs/highlight.js) | 11.7.0，代码高亮 | [BSD-3-Clause 原文](licenses/highlight.js.txt)，Copyright (c) 2006, Ivan Sagalaev |
| [diff-match-patch](https://github.com/google/diff-match-patch) | Vditor 的 package.json 声明依赖 ^1.0.5 | [Apache-2.0](https://github.com/google/diff-match-patch/blob/master/LICENSE)，Google |

## 随包资源与工具

项目文件通过通配符包含完整的 deps/vditor 目录。下列资源出现在 dist/js 中，实际加载取决于文档及配置。

- [MathJax](https://github.com/mathjax/MathJax)（[Apache-2.0 原文](licenses/MathJax.txt)）及 Speech Rule Engine、[Apache ECharts](https://github.com/apache/echarts)（Apache-2.0）。
- [abcjs](https://github.com/paulrosen/abcjs) 5.10.3，Copyright © 2009–2019 Paul Rosen and Gregory Dyke。另含 [flowchart.js](https://github.com/adrai/flowchart.js)、[markmap](https://github.com/markmap/markmap)、[D3](https://github.com/d3/d3) 6.7.0（Mike Bostock）、[plantuml-encoder](https://github.com/markushedvall/plantuml-encoder)、[SmilesDrawer](https://github.com/reymond-group/smilesDrawer)、第三方语法定义及 Ant / Material 图标资源。
- Viz.js 2.1.2（MIT，Michael Daines）包含 Graphviz 2.40.1（EPL-1.0）、Expat 2.2.5（MIT）及 zlib，见[随包文件头原文](licenses/Viz.js-NOTICE.txt)。
- [Inno Setup](https://jrsoftware.org/isinfo.php) 用于生成安装程序，适用[独立许可条款](https://jrsoftware.org/files/is/license.txt)。

本清单说明源码的依赖来源。发布或再分发二进制文件前，需按实际构建版本核对嵌套依赖、图标、字体、运行库及安装器条款，并随产品保留对应的声明和许可证。仓库中的说明不会自动加入既有安装包。
