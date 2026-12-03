# quick-filer
QuickFiler is an Outlook add-in for quickly saving attachments.

快速保存 Outlook 邮件附件，并根据附件名、邮件会话、发件人和保存历史推荐保存目录。

## 使用

- 触发：主窗口"开始"选项卡 / 阅读窗口 → QuickFiler → 保存附件；邮件或附件右键菜单；快捷键（默认 `Ctrl+Alt+S`）。
- 支持一次选中多封邮件批量保存。
- 对话框：打开时首个推荐已选中，直接 `Enter` 即保存。

| 按键 | 作用 |
| --- | --- |
| 直接输入 | 按关键字过滤全部已索引目录（也可输入完整路径） |
| `↑` / `↓` | 选择目录 |
| `Enter` | 保存到选中目录 |
| `Ctrl+1`…`Ctrl+9` | 保存到第 N 个目录 |
| `Ctrl+B` | 浏览其他目录 |
| `Ctrl+D` | 把选中目录单独指定给左侧高亮的附件 |
| `Ctrl+F` | 回到搜索框 |
| `F2` | 重命名附件 |
| `Esc` | 关闭 |

- 首次使用需在设置中添加根目录；可选择"导入历史"：遍历邮箱中带附件的邮件，与根目录下已有的同名文件匹配，生成初始保存记录。
- 快捷键会覆盖 Outlook 自带的同名快捷键；若被其他程序注册为全局热键，设置中会提示，可更换或开启强制模式。

数据位置：

| 文件 | 位置 |
| --- | --- |
| 设置 `settings.json`、保存历史 `history.txt` | `%APPDATA%\QuickFiler` |
| 目录索引缓存 `index.txt`、日志 `logs\` | `%LOCALAPPDATA%\QuickFiler` |

推荐权重等高级参数可直接编辑 `settings.json`。

## 开发

环境：Visual Studio 2019（含 Office/SharePoint 开发组件）、.NET Framework 4.7.2、Outlook 2016 及以上。

```
src/
  QuickFiler.Core/        推荐算法、目录索引、保存历史（无 Outlook 依赖）
  QuickFiler.Core.Tests/  单元测试（MSTest）
  QuickFiler.AddIn/       VSTO Outlook 插件
```

VSTO 清单需要签名证书。在 `src/QuickFiler.AddIn/Local.props`（不进仓库）中指定证书指纹：

```xml
<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
    <ManifestCertificateThumbprint>证书指纹</ManifestCertificateThumbprint>
  </PropertyGroup>
</Project>
```

证书可用 PowerShell 创建：`New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=QuickFiler Dev" -CertStoreLocation Cert:\CurrentUser\My`。

构建与测试：

```
msbuild QuickFiler.sln -t:Publish -p:Configuration=Release # Release
msbuild QuickFiler.sln -restore -p:Configuration=Debug     # Debug
dotnet test src\QuickFiler.Core.Tests
```

安装（日常使用）：Release 发布后，双击 `src\QuickFiler.AddIn\bin\Release\app.publish\QuickFiler.AddIn.vsto`（或 `setup.exe`）安装；以后重新发布、再双击即升级。发布版本号自动生成（`0.1.<天数>.<时分>`），保证每次发布递增。

调试：Debug 构建会把插件注册到当前用户的 Outlook（`HKCU\Software\Microsoft\Office\Outlook\Addins\QuickFiler.AddIn`，指向 `bin\Debug`），会覆盖已安装的发布版；调试结束后，在 Debug 配置下执行 Clean，再重新安装发布版。Release 构建不改动该注册。
