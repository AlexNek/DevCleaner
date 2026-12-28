# Custom Rules

Custom rules add detection for folders that no built-in template covers — your own build layouts, generated folders, project-specific caches. Create and edit them in **Settings… → Custom rules**, then enable them per profile in **Edit profile… → Custom rules**.

![Settings dialog — Custom rules tab with numbered callouts](../images/settings-custom-rules.png)

1. **Custom rules list** — your own rules; select one to edit it.
2. **Pattern hint** — explains exact directory names and relative-path patterns (`/` separators, `*` and `?` within a segment, `**` for zero or more segments); empty markers make a rule self-confirming.
3. **Name and Description** — shown in the findings table and the Investigate window.
4. **Exact directory name, Relative-path pattern and Required project markers** — what the rule matches; empty markers make it self-confirming.
5. **Scope** — Direct child of a project folder or Any descendant inside a project — followed by **Excluded directory names** and **Excluded paths/patterns** below it.
6. **Rule warning** — caution shown when investigating a finding matched by this rule.
7. **New / Delete** — add a rule or remove the selected one; changes are saved with **Save custom rule**.

## Fields

| Field | What it does |
|-------|--------------|
| **Name** | Display name shown in the findings table and filter |
| **Description** | Explanation shown in the Investigate window |
| **Exact directory name** | Matches a folder with exactly this name |
| **Relative-path pattern** | Matches folders by their path relative to the project folder — see the pattern syntax below |
| **Required project markers** | Comma-separated project files that confirm a match. **Empty markers make the rule self-confirming** |
| **Scope** | **Direct child of a project folder** or **Any descendant inside a project** |
| **Excluded directory names** | Comma-separated names this rule never matches |
| **Excluded paths/patterns** | Comma-separated paths or patterns this rule never matches |
| **Rule warning** | Caution shown when investigating a finding matched by this rule |

Click **Save custom rule** to save. Rules that no longer apply can be removed with **Delete**.

## Pattern syntax

- Segments are separated by `/`
- `*` and `?` match within a single segment
- `**` matches zero or more segments

## How a custom rule decides

| Situation | Suggested decision |
|-----------|-------------------|
| Markers present and the folder is **not stale** | **Recycle Bin** |
| Markers present and the folder is **stale** | **Move to Archive** |
| Markers required but not found (unconfirmed) | **Keep**, with an **Unconfirmed** warning |

Custom rules are only considered when enabled for the active profile. They are stored as plain JSON under `%LOCALAPPDATA%\DevCleaner\rules\`.

!!! tip "When to add a custom rule"
    - A toolchain keeps its build directory under a custom name (for example a C/C++ project built into `out-debug`)
    - A project layout that no built-in template confirms

    Adding a narrow rule is always safer than widening a built-in template's generic name.
