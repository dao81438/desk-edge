# 编写和收录扩展

在公开 GitHub 仓库的根目录提交名为 `desk-edge-extension.json` 的 UTF-8 文件，参考[专注检查单](examples/focus-checklist.json)。在 Desk Edge 中打开「面板设置 → 扩展」，粘贴仓库主页地址，点击「安装扩展」。

```json
{
  "schemaVersion": 1,
  "id": "my-study-panel",
  "name": "学习工具",
  "description": "常用链接和学习前的检查项。",
  "text": "先选定今天的学习目标。",
  "links": [{ "label": "打开资料", "url": "https://example.org/" }],
  "checklist": [{ "id": "materials", "label": "准备好学习资料" }]
}
```

- `schemaVersion` 当前为 `1`。填写全局唯一的 `id`、模块名称 `name` 和简介 `description`。扩展 ID 和检查项 ID 最长 48 字符，使用小写字母、数字和短横线，以字母或数字开头。
- `text`、`links`、`checklist` 至少填一项。文本最多 1,800 字符，最多 12 条 HTTP 或 HTTPS 链接和 18 个检查项。模块名称最长 32 字符，简介最长 200 字符。清单文件须在 64 KiB 内。
- 更新时保持扩展和检查项的 ID 稳定，以继续使用已有的勾选记录。扩展保存到用户的本地设置，因此离线也能打开；访问网页链接需要相应的网络连接。
- 如需测试特定版本，填写分支名、标签或提交 SHA。分支名和标签使用单段名称。清单位于子目录时，填写例如 `extensions/example.json` 的相对路径。

## 收录到列表

维护者修改 [catalog.json](catalog.json) 并提交到仓库 `main` 分支。每项包含显示名称 `name`、简介 `description` 和 `source`。在 `source` 中填写 `repository`（GitHub 仓库主页）、`revision`（例如固定的提交 SHA）和 `manifestPath`（仓库内的 JSON 路径）。客户端点击「刷新收录」即可读取新列表。收录版本需要更新时，提交新的 `revision`。
