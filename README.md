# TIA Portal V21 Openness MCP

这是一个本机、只读的 MCP 服务，用 Codex 连接已经运行的 TIA Portal V21。

## 当前工具

- `tia_status`：检测 V21 API、博图进程和连接状态
- `tia_attach`：连接到正在运行的博图进程
- `tia_detach`：断开连接，不关闭博图
- `tia_list_projects`：列出当前打开的项目
- `tia_list_devices`：列出顶层硬件设备
- `tia_list_plc_software`：递归查找 PLC 软件容器
- `tia_list_blocks`：递归列出 PLC 程序块、语言和一致性状态

第一版故意不包含导入、编译、下载和 CPU 控制等写操作。

## 构建

在 PowerShell 中运行：

```powershell
Set-ExecutionPolicy -Scope Process Bypass
& "$HOME\Desktop\mcp\build.ps1"
```

## 注册到 Codex

```powershell
codex mcp add tia-v21 -- "$HOME\Desktop\mcp\start-tia-mcp.cmd"
```

然后重启 Codex 或新建任务。第一次执行 `tia_attach` 时，TIA Portal 可能弹出 Openness 访问确认框，需要在博图中允许。

## 使用顺序

1. 启动 TIA Portal V21 并打开项目。
2. 在 Codex 中调用 `tia_status`。
3. 调用 `tia_attach`；如果有多个博图进程，传入 `processId`。
4. 调用其余只读工具。

## 路径

默认安装根目录：

```text
F:\TIA21\Portal V21
```

如果以后移动了博图，可设置环境变量 `TIA_PORTAL_ROOT` 覆盖默认值。
