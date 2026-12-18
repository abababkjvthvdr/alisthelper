# AListHelper · AList/OpenList Windows 桌面增强客户端

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows-blue?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/framework-.NET%2011%20WPF-purple?style=flat-square" alt="Framework">
  <img src="https://img.shields.io/badge/engine-AList%20%2F%20OpenList-orange?style=flat-square" alt="Engine">
</p>

一个面向 **AList / OpenList** 的 Windows 桌面增强工具。它把 AList 内核做成本地一键启动的服务，并提供 WebDAV 文件管理、**Infuse 智能改名**、TMDB 海报刮削、局域网保活、内核自动更新等一整套实用功能——专为「网盘挂载 → 电视/手机/Infuse 观影」这条链路打磨。

> 本项目是个人深度定制版本，含大量针对实际使用痛点（息屏断连、改名密码、季号识别、界面布局等）的修复与增强。

---

## 核心功能

### 内核管理
- **一键启动/停止 AList/OpenList 内核**：无需命令行，托盘常驻
- **内核自动更新**：每次启动检测新版本，有新版自动下载、验证可启动后替换（有新版弹 5 秒提示，无新版静默）
- **数据库兼容修复**：自动迁移旧版 role/permission 字段（整数化），修复网页登录和 WebDAV 的 401 问题
- **夸克挂载 Range 代理**：为夸克网盘挂载启用 Range 支持，局域网拖动进度、长时间播放不再卡

### Infuse 智能改名（重点功能）
- **剧集智能识别**：自动识别 `S01E02`、`第2季`、`3x05`、`s5e2`、`5季`、`五季` 等多种季集命名格式
- **季号优先级**：文件名季号 > 手动指定 > 目录名，支持从剧名文件夹的子目录读取季号
- **海报墙改名**：把下载的剧集按 Infuse 规范重命名（如 `镇魂街 s05e02.mp4`），带海报匹配
- **左右布局界面**：左侧目录浏览、右侧剧名+改名表格，一屏看完不用滚
- **改名日报**：可通过 Bark 推送每天的改名统计（成功/失败数量）

### TMDB 刮削
- **双语识别**：中文名 + 英文原名双搜合并，冷门片、英文原名也能识别
- 自动抓取海报、简介、剧集信息

### 局域网保活（防休眠）
- **息屏断连修复**：针对 Modern Standby（S0 待机）机器，用专用长期线程持续持有电源请求，阻止息屏后系统冻结进程
- 手机 / 电视 / Infuse 在电脑息屏后仍能连到本机 WebDAV 服务
- 提供「强力模式」（连屏幕也不关闭）+ 网络心跳，彻底杜绝断连
- 可一键恢复系统默认电源策略

### 网盘与文件
- **多网盘聚合**：夸克网盘扫码登录、资源搜索、分享转存
- **WebDAV 文件管理**：浏览、复制、删除、解压、重命名、移动
- **本地/远程统一管理**：通过 OpenList API + WebDAV 双通道访问

### 其他
- **全局快捷键**、托盘常驻、开机自启
- **观看记录 / 追剧日程**、每日推荐、排行榜
- **9 国语言**界面、日志诊断与导出

---

## 快捷键与界面

- 托盘图标常驻，右键菜单可快速启动内核、打开主窗口、退出
- 「Infuse 改名」页：左侧目录树 + 右侧剧名输入与改名预览表格，底部取消/执行
- 全局快捷键：可在设置中自定义

---

## 从源码编译

> 编译环境：Windows + .NET 11 SDK（启用 Windows 桌面开发工作负载）

```bash
cd 源码
dotnet build -c Release
```

**项目配置**（`AListHelper.csproj`）：
- `TargetFramework`: `net11.0-windows`
- `UseWPF` + `UseWindowsForms`: `true`
- `StartupObject`: `AListHelper.EntryPoint`
- `GenerateAssemblyInfo`: `false`
- 依赖包：`Microsoft.Data.Sqlite` 8.0.6 等

**源码结构**：
```
├── AListHelper/          # 后端核心：改名规则、保活、内核管理、TMDB、夸克等
├── AListHelper.Views/    # WPF 界面：改名页、主窗口、设置等
├── web.assets.*.js       # 内嵌 Web UI 资源
├── theme/                # 主题资源
└── AListHelper.csproj    # 工程文件
```

> 完整工程可直接编译。内嵌了大量 Web UI 资源（js/css），这是源码体积较大的原因。

---

## 绿色版

仓库 **Releases** 提供打包好的绿色版，解压即用、免安装：
- 双击 `AListHelper.exe` 运行
- 内核、运行库已内置
- 删除整个文件夹即为卸载

---

## 隐私

- 无遥测、无数据上报
- 不内置任何账号密码或 API Key
- 网盘 Cookie、TMDB Key 等敏感信息均保存在本机，不随源码/绿色版分发

---

## 许可证

个人定制项目。基于 AList/OpenList 生态开发，相关组件遵循各自许可证。
