---
name: update-rules-skills
description: >-
  Entry point for updating YiffBrowser's AGENTS.md and project-level .agents/skills/ definitions.
  Use when adding, modifying, or reorganizing YiffBrowser-specific AI rules or skills.
---

# Updating YiffBrowser Rules & Skills

## Current Inventory
- **Root rules**: `AGENTS.md` (concise core rules, keep well under 24 KB).
- **Project-level skills (`.agents/skills/`, 10 skills)**:
  | Skill | Purpose |
  |---|---|
  | `verify-yiffbrowser` | Build, xUnit test, and dual WPF MCP live verification (`WolferSurface` first, primary-PC backup fallback). |
  | `add-view` | Create Views & ViewModels using `RW.Icons 2.0.0` `<icons:IconView/>` and K&R style. |
  | `add-dialog` | Create `DialogViewModel<T>` / `DialogService` or standalone `WindowBase` dialogs. |
  | `add-service` | Create cross-site `BaseFramework` or per-site `E621` services with session-flush safety. |
  | `reference-loading-status` | API reference for `LoadingStatus`. |
  | `reference-enum-display` | API reference for `EnumDisplayService`, JSON enum localization, and `{loc:EnumItems}` / `{loc:EnumText}`. |
  | `reference-typed-ui-object-service` | API reference for `TypedUIObjectService`. |
  | `review-rules` | Code compliance review checklist against `AGENTS.md`. |
  | `maintain-docs-site` | Public copy positioning, docs site styling rules, release-time doc sync and page verification. |
  | `update-rules-skills` | This skill. |

> Cross-project skills (`debug-wpf-performance`, `wpf-mcp-setup`, `maintain-inno-installer`, `sync-template-ai-config`, `reference-timer`, `reference-wpf-parent-walk`, `write-commit-message`, `write-staged-commit-message`) live globally in `F:\Collection\Documents\AI-Config`. Do **not** copy them back into `.agents/skills/`.

## Formatting Rules
- All `.agents/skills/**/*.md` and `AGENTS.md` must use **UTF-8 without BOM + CRLF**.
- YAML frontmatter contains only `name` and `description` (no Cursor-only `disable-model-invocation`).
- Update this inventory whenever adding or removing a project skill.
