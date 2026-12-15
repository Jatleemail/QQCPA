# QQCPA / QQCPA.Server 测试执行记录（2026-12-15）

对应计划：`docs/QQCPA与QQCPA.Server-全面测试计划与用例-2026-12-15.md`
本轮范围：QQCPA（WPF）流程专项自动化落地（`QQCPA.UITests`，FlaUI 工程内后端/FlowWindow 直测）；QQCPA.Server 的 Playwright MCP 页面走查本轮未启动服务执行。

## 1. 新增/修改的自动化资产

| 文件 | 覆盖 |
|---|---|
| `QQCPA.UITests/FlowWindowTestKit.cs` | FlowWindow STA 驱动公共工具：启动/流转/退回、按流程名与节点名选择、失败弹窗监看 |
| `QQCPA.UITests/ProjectFlowAllNodesTests.cs` | 项目流程 FlowID=1：主路径全节点；二次分配/项目终止/上传工商分支；退回与首节点退回拒绝；项目分配节点生成项目/合同编号 |
| `QQCPA.UITests/ReportFlowAllNodesTests.cs` | 项目报告流程 FlowID=3195：报告发起→报告审核→报告出具→报告完成→结束；退回与首节点退回拒绝 |
| `QQCPA.UITests/InvoiceFlowAllNodesTests.cs` | 发票流程 FlowID=14：发票新建→发票开具→修改信息→发票开具→开票完成→开票结束→结束；发票作废分支；退回 |
| `QQCPA.UITests/InvoiceReversalFlowAllNodesTests.cs` | 冲销流程 FlowID=3266：发起冲销申请→财务审核→总经理审批→结束；完成动作（原票 276、负数红字发票、幂等）；退回 |
| `QQCPA/Views/ProjectManagement/FlowWindow.xaml.cs` | 修复：WPF 冲销流程结束前先将冲销单置为完成 251 再调用 `CompleteReversal`（与 Server `OnFlowEndedAsync` 对齐） |

## 2. 执行结果

命令：

```powershell
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build --filter "FullyQualifiedName~ProjectFlowAllNodesTests|FullyQualifiedName~ReportFlowAllNodesTests|FullyQualifiedName~InvoiceFlowAllNodesTests|FullyQualifiedName~InvoiceReversalFlowAllNodesTests|FullyQualifiedName~InvoiceReversalServiceTests|FullyQualifiedName~ReportFlowWindowStartTests" --nologo
```

结果：**19 个测试全部通过**（新增 11 个流程测试 + 既有发票冲销服务测试与报告流程启动测试回归），耗时约 1 分 9 秒。

## 3. 发现并修复的缺陷

| 缺陷 | 现象 | 修复 |
|---|---|---|
| WPF 发票冲销流程结束不完成冲销 | `FlowWindow.ExecuteGoto` 结束 FlowID=3266 时，节点 Status 全为 NULL，冲销单状态仍为 249；随后 `CompleteReversal` 以“状态=251”为完成判据直接返回 false，导致原票不变 276、不生成红字发票。Server 端 2026-12-13 已显式置 251，WPF 缺失。 | `FlowWindow.xaml.cs` 结束冲销流程分支：先查 `FinaInvoiceReversal` 置 `Status=251` 并保存，再调用 `CompleteReversal`。由 `TC-REVFLOW-01` 先失败（Expected 251 / Actual 249）后通过验证。 |

## 4. 数据清理复核

查询确认以下计数均为 0：`UITEST_项目流程_%` 项目、`UITEST_报告全流程_%` 报告、`UITEST_发票流程_%` / `【冲销】UITEST_%` 发票、`UITEST_冲销流程_%` 冲销、相关合同、临时年度 9999 编号规则、测试流程意见。

## 5. QQCPA.Server Playwright MCP 冒烟（2026-12-15）

服务已启动并确认：FileServer `GET /healthz` = `{"status":"ok","storage":"Cos"}`；Server `/login` 返回 200。
使用 Playwright MCP：

- `/dev-login?user=liujw` → 首页显示「刘建伟」，导航链接齐全（客户信息/销售渠道/项目信息/项目报告/财务总表/收款管理/付款管理/发票管理/发票冲销）。
- 依次打开 8 个重点路由，页面标题与列表渲染正常：
  `/customers`（客户信息）、`/channels`（销售渠道）、`/projects`（项目信息，行含「流程」按钮）、`/reports`（项目报告）、
  `/finance/collections`（收款管理）、`/finance/payables`（付款管理）、`/finance/invoices`（发票管理）、`/finance/invoice-reversals`（发票冲销）。
- 客户新增/删除 UI 冒烟：`/customers/new` 输入 `ZZTEST-MCP-20261215-客户烟雾` → 保存 → 跳转 `/customers/37051`；
  DB `Cust_Organization` 行 `CustID=37051, Status=44`；点击「删除客户」→「确认删除」→ 回列表；DB 该行与 `ZZTEST-MCP-%` 计数均为 0。
- 渠道新增/编辑/删除 UI 冒烟：`/channels/new` 输入 `ZZTEST-MCP-渠道烟雾` → 保存 → 列表；
  DB `Cust_Channel` 行 `ChannelID=4133` → `/channels/4133` 改名为 `ZZTEST-MCP-渠道烟雾-改` → 保存 → 删除渠道 → 确认删除；
  DB `Cust_Channel` 中该行与 `ZZTEST-MCP-%` 计数均为 0。
- 项目详情流程弹窗只读冒烟：打开 `/projects/53007` → 11 节点流程时间线正常（当前节点「项目提交·进行中」）；
  点击「流转」弹窗显示当前流程「财务报表审计流程」、当前节点「项目提交」、待处理人「王馨屏」、下一节点「项目审核」/处理人「刘建伟, 李剑」；
  点击「取消」关闭，未改动既有业务数据。

## 6. WPF 界面 CRUD 自动化（2026-12-15 补充）

新增/扩展（`QQCPA.UITests`）：
- `WpfWindowUiCrudTests.cs` — 客户信息、销售渠道：真实 `CustomerWindow` / `SalesChannelWindow` 控件填写 + 真实按钮处理器，覆盖新增/修改/删除并核对数据库。
- `ProjectWindowCrudUiTests.cs` — 项目信息：真实 `ProjectWindow` 新增（自动名称/自动合同/编号）、修改年度、删除（确认/自动合同清理）。
- `WpfReportFinanceUiCrudTests.cs` — 项目报告（新增/修改/通过项目窗口报告页签删除）、收款管理、付款管理、发票管理、发票冲销：真实编辑窗口控件填写 + 修改/删除按钮处理器。
- `UiAutoDialogCloser.cs` — STA 窗口直测后台连续处理原生 MessageBox（确认删除/保存成功/删除成功）。

执行结果：上述 3 个测试类共 **8 个用例全部通过**（约 1 分 25 秒）；清理复核 `UITEST_UI_%` 在客户/渠道/项目/报告/合同/发票/冲销/实收/实付表计数均为 0。

### 重要限制（实测）
- DevExpress `BarManager` 工具栏在 UIA 中 raw descendants = 0（客户组织/销售渠道/财务各列表页的新增/编辑/删除按钮对 FlaUI 不可见），且网格行不暴露 SelectionItem；因此外部 FlaUI 无法点击列表页工具栏完成 CRUD。
- 列表页导航/渲染继续由既有 FlaUI 导航测试覆盖；界面 CRUD 通过 `QQCPA.UITests` 的 STA 窗口级真实控件驱动（使用与界面相同的按钮处理器与数据绑定）实现，作为本机可稳定执行的方式。

## 7. 编辑页流程按钮链路自动化（2026-12-15 补充）

新增：
- `QQCPA.UITests/PageFlowWindowDriver.cs` — 在编辑页按钮以 `ShowDialog` 打开 FlowWindow 时，由同 STA 线程的 `DispatcherTimer` 找到当前 FlowWindow（`Application.Current` + `PresentationSource.CurrentSources`），按流程名/下一节点名/意见点击确认或退回。
- `QQCPA.UITests/EditPageFlowUiTests.cs` — 4 个编辑页面的「启动 → 流程窗口选择 → 逐节点流转/退回 → 页面刷新与 DB 状态」：

| 用例 | 页面/按钮 | 覆盖路径 | 结果 |
|---|---|---|---|
| TC-UIFLOW-PROJ-01 | ProjectWindow `StartButton`/`GotoButton` | 启动（确认无报告提示）→ 项目开始(1262)→项目分配(58)→项目提交(80)→退回项目分配→项目提交→项目终止(139)；页面刷新与 DB 状态 90/92/92/96 一致 | 通过 |
| TC-UIFLOW-RPT-01 | ProjectReportWindow `StartFlowButton`/`GotoFlowButton` | 报告发起(5761)→报告审核(5762)→退回→报告发起→审核→报告出具→报告完成→结束；状态 92/93/94，结束态 `FlowStateText=流程已结束` | 通过（临时授予 liujw 角色 34/47 以满足节点处理人，结束清理） |
| TC-UIFLOW-INV-01 | InvoiceWindow `BtnStartFlow`/`BtnGotoFlow` | 发票新建(1268)→发票开具(150)→退回→发票新建→发票开具→开票完成(151)→开票结束(152)→结束；状态 249/250/251，结束按钮隐藏 | 通过 |
| TC-UIFLOW-REV-01 | InvoiceReversalWindow `BtnStartFlow`/`BtnGotoFlow` | 发起冲销申请(5840)→财务审核(5841)→退回→财务审核→总经理审批(5842)→结束；完成后原票 276、红字发票 -321/状态 251、按钮隐藏 | 通过 |

执行结果：4 个用例 **全部通过**（约 59 秒）；清理复核 `UITEST_UI_FLOW_%` 项目/报告/发票/冲销/合同计数 0，临时角色行 0。

收款管理、付款管理无启动/流转功能，不适用。

## 8. 未执行/待办

- QQCPA.Server 其余模块的 Playwright MCP 完整 CRUD、流程启动/逐节点流转与错误分支（按计划 §4 逐条执行并留存截图/DB 证据）。
- QQCPA WPF 的 FlaUI 导航/渲染冒烟（`CustomerManagementNavTests`、`ProjectManagementNavTests`、`FinanceManagementNavTests`）未在本轮重跑；新增界面 CRUD/流程走 STA 窗口级直测。
- COS 存储回归（`CosDownloadRangeTests` 等）未在本轮重跑。

## 9. QQCPA.Server Playwright MCP 自动化执行（2026-12-15 续）

已执行：
- 客户信息：新建（`ZZTEST-MCP3-客户A`）→ 保存后进入编辑页 → 改名保存（同一 CustID 更新，未新增重复行）→ 删除；DB 清理计数 0。
- 销售渠道：新建（`ZZTEST-MCP-渠道烟雾`）→ 编辑改名 → 删除；DB 清理计数 0。
- 项目信息：通过 `/projects/new` 界面创建项目（客户 TagBox、年度、服务类型）→ 详情页「启动」→ 选择「财务报表审计流程」→ 确认启动 → 进入「项目开始」；「流转」→「项目分配」成功（需项目 ReferenceID/InstitutionID 与合同 InstitutionID 匹配编号规则）。
- 其余模块 CRUD（项目编辑/删除、项目报告、收款、付款、发票、发票冲销）与流程逐节点（项目/报告/发票/冲销）尚待继续通过 Playwright MCP 执行。

测试过程中发现并修复的 Server 缺陷：
1. `CustomerEdit.razor`：从 `/customers/new` 保存后导航到 `/customers/{id}` 时组件复用，`initialized` 阻止重新加载，`model.CustId=0` 再次保存会新增重复客户。修复为按 `CustId` 变化重新初始化；Playwright MCP 复验通过。
2. `FlowActionService.ExecuteNumberProcAsync`：调用 `spGenerateProjectNumber` / `spGenerateContractNumber` 未传 `@RETURN` 输出参数，且流程流转外层事务内再次 `BeginTransaction`，导致项目流程流转到「项目分配」报「流转失败，请稍后重试」。修复为复用当前事务并补充 `@RETURN` 参数。
3. `FlowActionService.QueryContractNumberAsync`：在有活动事务的连接上执行原始 SQL 未绑定 `cmd.Transaction`，导致流转异常。已绑定当前事务。
4. 观察项：Server 新建项目界面未强制选择文号/机构时，项目 `ReferenceID=InstitutionID=0`、自动合同 `InstitutionID='0'`，进入「项目分配」时编号规则无法匹配，流转返回「未配置合同编号规则（Contract_NumberRule），合同编号未生成」。建议新建项目时校验/默认文号、机构；测试中通过补齐字段验证流转成功。

## 10. QQCPA.Server Playwright MCP 续跑（项目 / 报告流程）

- 客户信息复验（修复后）：新建 `ZZTEST-MCP3-客户A` → 保存跳转 `/customers/37059` → 改名保存仍为同一 CustID 37059（不再新增重复客户）→ 删除；DB 残留 0。
- 项目信息：`/projects/new` 界面创建项目 → 详情页启动「财务报表审计流程」→ 当前节点「项目开始」；修复 Server 编号生成事务/`@RETURN` 并在测试中补齐项目文号/机构、合同机构后，「流转」到「项目分配」成功，项目状态 92、合同编号生成。
- 项目报告：种子测试项目/报告（ZZTEST-MCP-REPORT-*）→ `/reports/61497`：
  - 「启动流程」→ 选择「项目报告流程」→ 确认启动，当前节点「报告发起」，状态 92；
  - 「流转」→「报告审核」，状态 93；
  - 「退回上一步」→ 回到「报告发起」，状态恢复 92；
  - 测试数据（报告/项目/流程行/意见）已清理。
- 本轮新增确认：Server 报告流程的启动、流转、退回页面按钮链路可用；项目流程需项目/合同文号与机构匹配编号规则。

## 11. QQCPA.Server 发票/冲销流程 Playwright MCP 执行

为聚焦流程链路，测试数据由 SQL 种子（`ZZTEST-MCP-INV-*` / `ZZTEST-MCP-REV-*`），页面操作全部通过 Playwright MCP 完成：

- 发票编辑 `/finance/invoices/84816/edit`：
  - 「启动流程」→ 选择「发票流程」→ 确认启动，当前节点「发票新建」，状态 249（发票申请）；
  - 「流转/退回」→「发票开具」，状态 250（发票审核）；
  - 「退回上一步」→ 回到「发票新建」，状态恢复 249。
- 发票冲销编辑 `/finance/invoice-reversals/465/edit`：
  - 「启动流程」→ 选择「发票冲销流程」→ 确认启动，当前节点「发起冲销申请」；
  - 「流转/退回」→「财务审核」→「退回上一步」→「发起冲销申请」→「财务审核」→「总经理审批」→ 确认结束；
  - 结束结果：冲销单状态 251、原发票 276（已冲销）、生成红字发票 84818（Title【冲销】原票、金额 -321、状态 251、Description=REVERSAL:465），页面显示「冲销已完成，以下内容只读。」、保存按钮禁用；
  - 测试数据（发票/红字发票/冲销/流程行/意见）已清理。

尚未逐条执行的 Server MCP 项：收款管理、付款管理、发票管理/冲销的完整 UI 新增/修改/删除（流程已覆盖）；项目流程后续节点与分支；项目报告删除。

## 12. QQCPA.Server Playwright MCP 续跑（项目全流程/分支、项目编辑删除、报告 CRUD）

- 项目流程主路径（种子项目 62042，含合同 59154）：启动「财务报表审计流程」→ 项目开始→项目分配→项目提交→项目审核→客户确认→项目终审→出具报告→报告完成→项目结束→确认结束；状态按节点 90→92→93→94→95 流转，项目编号/合同编号生成，流程结束无当前待办。
- 项目流程分支（种子项目 62043，合同 59155）：项目分配→二次分配→项目提交→项目审核→项目终止→结束，验证二次分配回主路径与项目终止分支。
- 项目编辑/删除（项目 62044）：`/projects/62044/edit` 修改年度 2026→2025 保存成功；详情页「删除」→「确认」成功删除。
- 项目报告 CRUD（项目 62045）：`/reports/new` 查找并选择项目 → 填子编号/防伪编号保存生成报告 61498 → `/reports/61498` 修改领取人保存 → 「删除报告」→「确认删除」成功；DB 清理 0。
- 测试中所有 ZZTEST-MCP 种子项目/合同/报告/流程行已清理。

收款管理新建尝试：`/finance/collections/new` 填写实收内容/金额/添加明细（项目下拉）保存时，所选项目均提示「已收金额已达到应收金额，无法继续分配」；需选择仍有应收余额的项目后继续完成新增/修改/删除（待续）。

尚未完成的 Server MCP 项：
- 收款管理、付款管理完整 UI 新增/修改/删除（流程模块无）
- 发票管理、发票冲销完整 UI 新增/修改/删除（流程已覆盖）

## 13. QQCPA.Server Playwright MCP 完成财务模块 UI CRUD（2026-12-15 续）

- 收款管理（`/finance/collections/new`）：
  - 新增：实收内容 `ZZTEST-MCP-COL-实收`、金额 100，添加明细（项目筛选 `ZZTEST-MCP-FIN-PROJ`、金额 100）→ 保存成功，生成实收 49816 及已收明细；
  - 修改：`/finance/collections/49816/edit` 修改实收内容为 `ZZTEST-MCP-COL-实收改` → 保存成功；
  - 删除：编辑页「删除实收」→「确认删除」成功，主单与明细清除。
- 付款管理（`/finance/payables/new`）：
  - 新增：款项 `ZZTEST-MCP-PAY-实付`、金额 100，明细（项目 `ZZTEST-MCP-FIN-PROJ`、金额 100）→ 保存成功，生成实付 30230 及已付明细；
  - 修改：`/finance/payables/30230/edit` 改名 `ZZTEST-MCP-PAY-实付改` → 保存成功；
  - 删除：「删除实付」→「确认删除」成功，主单与明细清除。
- 发票管理（`/finance/invoices/new`）：
  - 新增：选择项目 `ZZTEST-MCP-FIN-PROJ`、发票项目 `ZZTEST-MCP-INV-UI`、金额 100 → 保存成功，生成发票 84819；
  - 修改：`/finance/invoices/84819/edit` 改名 `ZZTEST-MCP-INV-UI改` → 保存成功；
  - 删除：「删除发票」→「确认删除」成功。
- 发票冲销（`/finance/invoice-reversals/new`）：
  - 前置已完成原票 84820（项目 `ZZTEST-MCP-FIN-PROJ`）；
  - 新增：选择项目与原票，自动带出金额 321，填冲销事由 `ZZTEST-MCP-REV-UI`、原因「UI自动化测试」→ 保存成功，生成冲销 466；
  - 修改：`/finance/invoice-reversals/466/edit` 修改冲销事由为 `ZZTEST-MCP-REV-UI改` → 保存成功；
  - 删除：「删除冲销」→「确认删除」成功。
- 清理复核：`ZZTEST-MCP-%` 在实收/实付/发票/冲销/项目/合同表计数均为 0。
