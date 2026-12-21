# PCL+（Plain Craft Launcher 增强版）

基于 PCL 开源代码二次修改的自用增强版。

主要改动：
- 百宝箱：默认功能（多线程下载、JM 漫画下载器）、联机、关于与鸣谢、插件管理
- 自研插件系统：支持 `.zip` / `.7z` / `.rar` 插件包（`set.json` + `Custom.xaml` 必需，`icon.png` 可选，可附带工具包），加载后在侧边栏「插件」分类下生成独立页面；支持接口/下载地址替换、Clash 网络管家（VPN、订阅、节点、延迟测试）、本地工具部署、控件组选择上限、工具图片预览与控件回写等功能
- 内置插件「万能视频解析」（Bilibili / 抖音视频与图文解析下载）与「Steam 折扣速报」（Steam 国区折扣筛选、指定游戏模糊搜索、1280×720 信息图生成）
- 开发者模式 + 自动导入本机已有正版登录信息
- 游戏窗口左上角自定义文字、多线程下载、个性化页面修复等
- 默认标题与窗口标题改为 PCL+

可直接运行的产物在 [`dist/`](dist/) 目录，详细改动见 [`dist/改动说明.txt`](dist/改动说明.txt)。

插件模板与示例见子仓库 [`plugins/`](https://github.com/Tianqi-Sui/pcl-plus-plugins)。

---

# Plain Craft Launcher

[![Stars](https://img.shields.io/github/stars/Meloong-Git/PCL?style=flat&logo=data:image/svg%2bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZlcnNpb249IjEiIHdpZHRoPSIxNiIgaGVpZ2h0PSIxNiI+PHBhdGggZD0iTTggLjI1YS43NS43NSAwIDAgMSAuNjczLjQxOGwxLjg4MiAzLjgxNSA0LjIxLjYxMmEuNzUuNzUgMCAwIDEgLjQxNiAxLjI3OWwtMy4wNDYgMi45Ny43MTkgNC4xOTJhLjc1MS43NTEgMCAwIDEtMS4wODguNzkxTDggMTIuMzQ3bC0zLjc2NiAxLjk4YS43NS43NSAwIDAgMS0xLjA4OC0uNzlsLjcyLTQuMTk0TC44MTggNi4zNzRhLjc1Ljc1IDAgMCAxIC40MTYtMS4yOGw0LjIxLS42MTFMNy4zMjcuNjY4QS43NS43NSAwIDAgMSA4IC4yNVoiIGZpbGw9IiNlYWM1NGYiLz48L3N2Zz4=&logoSize=auto&label=Stars&labelColor=444444&color=eac54f)](https://github.com/Meloong-Git/PCL/)
[![Issues](https://img.shields.io/github/issues/Meloong-Git/PCL?style=flat&label=Issues&labelColor=444444&color=1F883D)](https://github.com/Meloong-Git/PCL/issues)
[![哔哩哔哩](https://img.shields.io/badge/动态-BiliBili-00A4DB?style=flat&labelColor=444444&logoSize=auto)](https://space.bilibili.com/11343203/dynamic)
[![爱发电](https://img.shields.io/badge/赞助-爱发电-946ce6?style=flat&labelColor=444444&logoSize=auto)](https://meloong.com/afd/a/LTCat)

包含 PCL 的大部分源代码，包括 UI 库、动画模块、下载模块、Minecraft 启动模块等！<br/>
代码并不是实时更新的，它会在每次 PCL 发布更新时同步一次。<br/>
非常感谢社区的大力支持！

<br/>

### 相关资源
- [PCL 下载](https://meloong.com/pcl)：下载可免费使用的正式版 PCL！
- [PCL 功能投票](https://github.com/Meloong-Git/PCL/discussions/2)：来参加投票吧，开发者会优先处理票数较高的项目！
- [帮助文档库](https://github.com/LTCatt/PCL2Help)：PCL 内置帮助文档的存储库
