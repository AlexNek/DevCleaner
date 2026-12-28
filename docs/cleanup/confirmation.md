# Cleanup Confirmation

Cleanup starts from **Clean up marked (N)…** in the toolbar and always opens the **Confirm cleanup** window first. Nothing happens without this confirmation.

![Confirm cleanup window with numbered callouts](../images/cleanup-confirmation.png)

1. **Review header** — states that every item is revalidated immediately before acting: root containment, exclusions, protected content, reparse points and changes since scanning.
2. **Planned actions** — counts per mode (archive, Recycle Bin, permanent deletion) and the total measured size.
3. **Archive destination** — the destination directory with any validation error, or a space note such as the same-volume warning shown here (archiving reorganizes files but does not free disk space).
4. **What to expect** — recoverability of recycled items, the no-forced-unlocks rule, and that a partial failure never rolls back items that already succeeded.
5. **Cancel / Confirm cleanup** — **Cancel** leaves everything untouched; **Confirm cleanup** runs the plan.

## What the window shows

1. **Planned actions** — counts and sizes per mode: Move to Archive, Recycle Bin, Delete permanently, and the **total measured size**. When a nested finding sits inside an outer folder that is also being cleaned up, it is counted in the outer folder's planned action — the counts match the findings marked for action, and sizes are never double-counted. A caption explains that the nested finding is handled with its outer folder rather than processed separately.
2. **Archive destination** (when any archive action is planned) — the destination directory, any validation error, and a space note explaining when a move does not free space.
3. **What to expect** — a plain-language reminder:
    - Recycled items are recoverable from the Recycle Bin; recycled volume does not necessarily free disk space immediately
    - Archive moves may be on the same volume, so they may not free space either
    - No forced unlocks — changed, protected or blocked items are skipped and reported
    - A partial failure never rolls back items that already succeeded
4. **Warnings for selected findings** — the warnings carried by the findings in the plan.
5. **Permanent deletion acknowledgment** — shown when **Delete permanently** is part of the selection. It requires checking *"I understand these items will be permanently deleted and cannot be recovered."* before **Confirm cleanup** becomes enabled.

## Confirming

Click **Confirm cleanup** to run the plan, or **Cancel** to leave everything untouched.

Immediately before acting on **each** item, DevCleaner revalidates:

- root containment — the target is inside a configured root and is not the root itself
- exclusions
- reparse points (symlinks, junctions)
- protected content
- whether the target changed since scanning

An item that fails revalidation is skipped and reported — never partially cleaned.

See [Deletion Modes](deletion-modes.md) for what each action does, and [Pausing & Resuming](pause-resume.md) for interrupting a running cleanup.
