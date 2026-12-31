---
id: TASK-015
title: Optional on-disk temp storage for YbRawTable
status: To Do
assignee: []
created_date: 2026-12-30 20:48:32
updated_date: 2026-12-30 20:48:32
labels: []
dependencies:
  - TASK-014
type: feature
ordinal: 15000
---

## Description
<!-- SECTION:DESCRIPTION:BEGIN -->
Extend the `YbRawTable` intermediate (TASK-014) with pluggable storage, selected by a new `IntermediateYbRawStorage` setting:
- `Auto` (default): pick based on dataset size — in-memory for small datasets, temp directory for large ones.
- `Memory`: always in-memory.
- `TempDirectory`: always on-disk in a temp directory (for large datasets where holding all tables in memory is impractical).

In-memory is the default/initial implementation (TASK-014); this adds the `Auto`/`Memory`/`TempDirectory` selection and the `TempDirectory` on-disk implementation. This is an optional enhancement and is **not** required for TASK-004 (inter-ybds references).
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
<!-- DOD:END -->
