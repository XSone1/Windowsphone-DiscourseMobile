# Discourse Mobile (Windows 10 Mobile UWP)

专为 **Lumia 950 / Windows 10 Mobile（1607 / 1703 / 1709，最低兼容 `10.0.14393.0`）** 打造的纯单机原生 Discourse 客户端，同时兼容 Windows 10/11 桌面端。

## 核心特点

- **纯原生 XAML 渲染（彻底告别旧 EdgeHTML CSS 崩溃）**
  - 内置轻量 HTML → 原生 XAML 排版引擎（支持段落、标题、粗体/斜体、行内代码、可横向滚动代码块、引用块、折叠块 `<details>`、链接跳转、站内帖直跳、图片点击缩放看大图与保存）。
  - 纯黑 OLED 深色界面，专为 Lumia 950 2K OLED 屏优化；全程避开 16299+ 新增控件/属性，保证 1607/1703/1709 稳定运行。
- **高兼容网络层**
  - 内置「兼容旧系统根证书」开关（默认开启），解决 W10M 缺失 Let's Encrypt ISRG Root X1 / Google Trust Services 等新版根证书导致的接口和图片加载失败。
  - 默认伪装现代移动端 `User-Agent`，帖子图片与头像全部经客户端网络层拉取并做 20MB LRU 内存缓存。
- **三合一高兼容登录 + 发帖/回帖**
  1. **官方 User API Key（推荐）**：本地用 WinRT 原生 Crypto 生成 RSA-2048 密钥，兼容所有 SSO / 第三方 OAuth / 两步验证站点；若老手机浏览器打不开登录页，可复制授权链接到电脑或另一台手机授权，再把返回的 Base64 密文粘回手机解密登录。
  2. **账号密码直登**：支持用户名/邮箱 + 密码 + 2FA 验证码，自动维护 CSRF 与 Session Cookie。
  3. **手动导入凭据（终极兜底）**：支持直接导入 `Cookie`（含 `_t` 与 `cf_clearance` 及配套 `User-Agent`）、已有 `User-Api-Key` 或 `Api-Key + Api-Username`，即便是开启强 Cloudflare 盾的站点也能正常登录回帖。
- **完整社区体验**：多站点自由切换、最新 / 热门 / 分类 / 全站搜索 / 通知、发新主题、回复主题、回复指定楼层、Markdown 快捷工具栏、点赞、长贴分页加载后续楼层。

---

## 一、如何用 GitHub Actions 免费云端打包 `.appx`

本仓库已内置 `.github/workflows/build-uwp.yml`，无需在本机安装 Visual Studio：

1. 在 GitHub 上新建一个仓库（公开或私有均可）。
2. 将 `D:\documents\gemini workspace\DiscourseMobile` 目录推送到该仓库的 `main` 分支：
   ```powershell
   cd "D:\documents\gemini workspace\DiscourseMobile"
   git init
   git branch -M main
   git add .
   git commit -m "Initial Discourse Mobile UWP"
   git remote add origin https://github.com/<你的用户名>/<你的仓库名>.git
   git push -u origin main
   ```
3. 打开仓库页面的 **Actions** 标签页，等待 `Build Discourse Mobile UWP (ARM + x64)` 运行完成（约 3~5 分钟）。
4. 在构建页面底部的 **Artifacts** 中下载：
   - **`DiscourseMobile-Lumia950-ARM`**（给 Lumia 950 / Windows 10 Mobile 用）
   - **`DiscourseMobile-WindowsPC-x64`**（可在 Windows 10/11 电脑上直接安装体验）

---

## 二、Lumia 950 侧载安装步骤

### 准备工作（仅需一次）
打开手机 **设置 → 更新和安全 → 针对开发人员**，开启 **开发人员模式**（如需从电脑网页推送，再打开 **设备发现 / 设备门户 Device Portal**）。

### 方式 1：直接在手机上安装（最简单）
1. 解压 `DiscourseMobile-Lumia950-ARM.zip`，把里面的文件复制到手机存储中。
2. 先在手机「文件资源管理器」点击 **`DiscourseMobile_SelfSigned.cer`** 证书，按提示安装（如系统提示需要，放至「受信任的根证书颁发机构」或直接点确认；开发者模式下部分 1709 机型也可通过 Device Portal 直接装）。
3. 如果手机之前没装过 UWP 依赖包，先依次点击 `Dependencies\arm\` 里的 `.appx`（如 `Microsoft.VCLibs.140.00.appx`、`Microsoft.NET.Native.Framework`、`Microsoft.NET.Native.Runtime`）。
4. 最后点击主安装包 **`DiscourseMobile_1.0.0.0_ARM.appx`**，点「安装」即可！

### 方式 2：通过 Device Portal（设备门户）从电脑浏览器一键安装（最稳）
1. 手机与电脑连同一 Wi-Fi，在手机「针对开发人员」中打开 **设备门户**，记下页面显示的局域网地址（如 `http://192.168.1.x`）。
2. 在电脑浏览器打开该地址，进入 **Apps → Apps manager**。
3. 在 **Install app** 处选择 `DiscourseMobile_1.0.0.0_ARM.appx`，在 **Dependency** 处添加 `Dependencies\arm\` 里的依赖 `.appx` 文件，点 **Go** 自动完成安装。

---

## 三、登录小贴士（针对不同 Discourse 社区）

- **普通自建 Discourse 站**：直接用「账号密码」或「官方授权」即可。
- **使用 Google/GitHub/第三方 SSO 或 2FA 的站点**：进入底部 **账号 → 官方授权**，关闭「自动跳回本应用」，点「生成 RSA-2048 授权链接」→ 复制链接发到电脑/常用手机浏览器打开并点授权 → 把网页显示的那段 Base64 密文粘回 Lumia 950 点「解密并完成登录」。
- **套了严格 Cloudflare 盾（403 Just a moment）的站点**：进入 **账号 → 手动凭据/Cookie**，在电脑浏览器打开该站后按 F12 → Network 复制请求头里的 `Cookie`（含 `_t` 和 `cf_clearance`）以及同一个浏览器的 `User-Agent`，粘贴保存即可。
