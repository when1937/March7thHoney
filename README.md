<div align="center">

<a href="https://github.com/when1937/March7thHoney"><img src="docs/assets/banner.svg" alt="March7thHoney" width="100%" /></a>

**March7thHoney（when1937 分支）** — 在 [Mar7thDev/March7thHoney](https://github.com/Mar7thDev/March7thHoney) 4.8.0 基础上加入管理控制台扩展、角色/技能工作台、光锥堆叠与快速刷取功能的定制版本。

[功能介绍](#本分支新增功能) · [快速开始](#快速开始) · [配置](#配置) · [上游文档](docs/README.md) · [上游原版介绍](docs/project-overview/README.zh-CN.md)

</div>

---

## 这是什么

[March7thHoney](https://github.com/Mar7thDev/March7thHoney) 是《崩坏：星穹铁道》的开源本地服务端，使用 C# / .NET 10 编写，支持 Windows、Linux、macOS（`x64` 与 `arm64`），数据存储使用 SQLite 或 MySQL，自带 Web 管理面板、MUIP API 与 Linux systemd 部署方案。

本分支（`when1937/March7thHoney`，`main`）以官方 `prod-4.8.0`（提交 `98249a6`）为基线，在保留上游全部功能的前提下，增加了一套面向本地调试与数值实验的自建工具链：

- **管理控制台扩展**：在 `/admin` 页面新增「指令生成器」「角色工作台（Studio）」「战斗工作台（Workbench）」三组功能。
- **StudioCore**：35 个 C# 源文件组成的 Lua 热改表引擎，用于读取/改写 `DesignData`、生成 Lua 补丁、执行并留存回执与备份。
- **光锥堆叠**：通过 `Config/Custom/LightConeStack.json` 让单个角色同时携带多条光锥的属性和被动。
- **快速开始刷取**：补全 `QuickStartFarmElement` 协议处理，支持客户端「快速开始」直接进入刷取关卡。

上游功能（商店、抽卡、战斗、开放世界、差分宇宙、挑战模式等）与文档保持原样，见 [上游文档索引](docs/README.md)。

## 本分支新增功能

### 指令生成器（`/admin` → 指令生成器）

按页签组织的 GM 指令生成与执行工具，共 10 个页签：

| 页签 | 说明 |
|---|---|
| 常见指令 | 常用 GM 指令快捷入口 |
| 全部指令 | 服务端注册的全部指令列表与参数表单 |
| 遗器生成器 | 生成指定部位/套装/主副词条的遗器，可编辑副词条数值与命中次数 |
| 角色配置 | 角色等级、命途、星魂、技能等级等一键配置 |
| 配置记录 | 保存/回放已生成的指令配置 |
| 物品查询 | 按物品 ID/名称查询 |
| 场景 / 任务 | 场景传送、任务推进 |
| 账号 / 邮件 | 账号信息与游戏内邮件发送 |
| 差分宇宙 | 差分宇宙相关指令 |
| 控制台 | 直接执行 GM 指令并保留历史 |

- 页面数据集放在 `Config/Generators/`（`data.js`、`character-data.js`、`character-config.js`、`character-import.js`），由 `/admin/generators/{name}` 提供。
- 目录数据由当前服务端 `GameData` 派生（角色/光锥/遗器 ID、主副词条组、入场点、遗器推荐与套装），接口为 `/admin/api/generators/catalog`。

### 角色工作台 Studio（`/admin` → Studio）

查看并改写角色数值与技能数据，改动通过 Lua 脚本写入 `DesignData`，附带回执与自动备份。

- **角色工作台**：角色、行迹、星魂、技能、奇缘、光锥 6 个页签，可逐字段编辑并对比原值。
- **技能替换**：改写 `DesignData` 触发键与技能树。
- **环境体检**：检查客户端目录、数据指针与清单校验。
- **脚本管理**：Lua 脚本的编辑、保存、删除与执行。
- **回执与快照**：查看 Lua 回执，恢复 `DesignData` 备份。
- **AI 助手**：用自然语言生成 Lua 改表操作并应用。

主要接口（均需管理页鉴权）：

```
GET  /admin/api/studio/status
GET  /admin/api/studio/workbench
GET  /admin/api/studio/avatar/{id}
POST /admin/api/studio/lua/apply
POST /admin/api/studio/skill/patch | restore | probe
POST /admin/api/studio/meta/scan
POST /admin/api/studio/exrank/scan | apply
POST /admin/api/studio/swap/plan | apply
GET  /admin/api/studio/env | icon
POST /admin/api/studio/env/dir
GET  /admin/api/studio/scripts
GET|PUT|DELETE /admin/api/studio/script
POST /admin/api/studio/script/run
GET|DELETE /admin/api/studio/receipts | receipt
GET  /admin/api/studio/backups
POST /admin/api/studio/backups/restore
GET  /admin/api/studio/inventory
POST /admin/api/studio/catalog/refresh
POST /admin/api/studio/ai/chat | apply
```

### 战斗工作台 Workbench（`/admin` → 战斗工作台）

查看当前战斗中的角色并实时改写其技能参数：

- `GET  /admin/api/workbench/state` — 当前战斗角色状态
- `POST /admin/api/workbench/apply` — 应用技能改写

### 光锥堆叠

`Config/Custom/LightConeStack.json` 控制是否把多张光锥塞入 `BattleAvatar.EquipmentList`，客户端会叠加每张光锥的属性与被动。

```json
{
  "Enabled": false,
  "Mode": "SamePath",
  "AvatarIds": [],
  "ExtraIds": [],
  "Level": 80,
  "Promotion": 6,
  "Rank": 5,
  "ByPath": {
    "Rogue": [20000, 20001],
    "Mage": [21000]
  }
}
```

| 字段 | 说明 |
|---|---|
| `Enabled` | 是否启用光锥堆叠 |
| `Mode` | `SamePath`：按角色命途取 `ByPath` 中的全部光锥；`List`：仅使用 `ExtraIds` |
| `AvatarIds` | 生效角色 ID，空数组表示全部角色 |
| `ExtraIds` | 两种模式下都会追加的光锥 ID（已装备的自动跳过） |
| `Level` / `Promotion` / `Rank` | 追加光锥的等级 / 晋阶 / 叠影 |
| `ByPath` | 命途名到光锥 ID 列表的映射（`EquipmentConfig` 没有命途列，映射放在此文件） |

修改后可通过 `/reload` 或游戏内指令 `0 lightcone` 热重载，无需重启服务端。

### 快速开始刷取

补全 `QuickStartFarmElementCsReq` 处理：按 `FarmElementConfig.ID` 与请求的 `worldLevel` 匹配配置（找不到时回退到玩家当前世界等级），调用 `BattleManager.StartFarmElementStage` 进入关卡并返回 `QuickStartFarmElementScRsp`，客户端「快速开始」刷取可直接使用。

## 快速开始

需要 .NET SDK 10（10.0.100 或更高）与 Git，Windows / Linux / macOS（`x64` 或 `arm64`）均可。

```bash
git clone https://github.com/when1937/March7thHoney.git
cd March7thHoney
dotnet run --project Program/Program.csproj
```

仓库不包含游戏资源，服务端从本地资源缓存读取；构建方法见[从客户端导出重建资源缓存](docs/operations/resource-cache-from-client-export.md)。Linux 服务器（含 systemd 服务与更新）见 [Linux 原生部署指南](docs/getting-started/native-linux.md)。

## 构建

```bash
dotnet build Program/Program.csproj -c Release
```

协议 C# 由 `Proto/StarRail.proto` 在构建时生成到 `Proto/obj/`（不跟踪），协议更新见[协议指南](docs/development/protobuf.md)。

`win-x64.zip` 由上游发布包提供，CyreneLauncher 会把它解压到 `server_prod` 目录，更新时保留 `Config.json` 与 `Config/Database/`。**注意**：从上游更新包覆盖会替换本分支的 DLL，需要重新编译本分支并拷贝 `Program/bin/Release/net10.0/` 下的 DLL 到服务端目录。

## 配置

| 路径 | 说明 |
|---|---|
| `Config.json` | 服务端配置（端口、数据库、日志路径等） |
| `Config/Custom/` | 运维自定义 JSON（`LightConeStack.json` 等），每次启动/重载从磁盘读取 |
| `Config/Generators/` | 指令生成器页面数据集（`data.js` 等） |
| `Config/Lua/` | Studio 使用的 Lua 脚本与回执 |
| `Config/DesignData/` | Studio 改写的设计数据与备份 |
| `Config/Database/` | SQLite 玩家数据库 |

## 文档

上游文档仍适用，入口见[文档索引](docs/README.md)：

- 运行服务端：[Linux 原生部署](docs/getting-started/native-linux.md)、[账号安全](docs/operations/account-security.md)
- API：[MUIP API](docs/api/muip-api.md)、[Web 账号 API](docs/api/web-account-api.md)
- 开发：[贡献指南](CONTRIBUTING.md)、[协议](docs/development/protobuf.md)、[Source Generator](docs/development/source-generators.md)
- 回归测试：[安全回归入口](docs/testing/security-regression.md) 与 `docs/testing/` 下其它文档

## 许可与致谢

本分支沿用上游的 [GNU Affero General Public License v3.0](LICENSE)。

- 上游项目：[Mar7thDev/March7thHoney](https://github.com/Mar7thDev/March7thHoney)，贡献者与协作者见上游仓库。
- 参考项目：[LunarCore](https://github.com/Melledy/LunarCore)、[DanhengServer](https://github.com/OrihaWeave/DanhengServer-OpenSource)、[KcpSharp](https://github.com/yigolden-oss/KcpSharp)。
