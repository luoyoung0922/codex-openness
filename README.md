# TIA Portal V21 Openness MCP

本机 TIA Portal V21 的 MCP 服务。传输层使用纯 ASCII JSON 转义，避免 Windows 控制台代码页导致中文项目名乱码。

## 功能

连接与浏览：

- `tia_status`、`tia_attach`、`tia_detach`
- `tia_list_projects`、`tia_list_devices`
- `tia_list_plc_software`、`tia_list_blocks`

项目管理：

- `tia_open_project`、`tia_create_project`
- `tia_save_project`、`tia_close_project`

PLC 工程：

- `tia_compile_plc`：编译并返回分层诊断
- `tia_export_block`、`tia_import_block`、`tia_delete_block`
- `tia_list_external_sources`、`tia_import_external_source`
- `tia_generate_blocks_from_source`
- `tia_list_tag_tables`、`tia_export_tag_table`、`tia_import_tag_table`

会修改项目的操作必须显式传入 `confirm=true`。删除块还要求 `confirmName` 与块名完全一致。

在线下载、CPU RUN/STOP 等可能影响现场设备的操作未开放。这些功能需要额外的设备级安全设计，不能与离线工程编辑共用默认授权。

## 构建

```powershell
Set-ExecutionPolicy -Scope Process Bypass
& "$HOME\Desktop\mcp\build.ps1"
```

## Codex 注册

当前已直接注册 EXE，不经过 `.cmd`：

```powershell
codex mcp add tia-v21 `
  --env "TIA_PORTAL_ROOT=F:\TIA21\Portal V21" `
  -- "$HOME\Desktop\mcp\bin\TiaV21Mcp.exe"
```

修改并重新编译后，新建 Codex 任务即可加载新版工具。

## 推荐使用顺序

1. 启动 TIA Portal V21 并打开工程。
2. 调用 `tia_status` 获取进程 ID。
3. 调用 `tia_attach`，首次连接时在博图中允许 Openness 访问。
4. 先读取和导出，再执行带确认的导入、编译或保存。
