---
id: TASK-016
title: Rename TableRow to YbdsRow
status: To Do
assignee: []
created_date: 2026-12-31T00:04:52Z
updated_date: 2026-12-31T00:04:52Z
labels: []
dependencies: []
type: refactor
ordinal: 16000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
Rename the data-tree row type `TableRow` to `YbdsRow` (and its file `src/Yamlbaoth/DataTree/TableRow.cs` → `src/Yamlbaoth/DataTree/YbdsRow.cs`).

The data tree is the ybds representation of a table's rows, and those rows are already referred to as "ybds rows" throughout the code (e.g. the `ybdsRows` parameter on every `IDeploymentStrategy.Deploy`). The generic `TableRow` name obscures that these rows belong to a *ybds* table; `YbdsRow` is the specific, consistent name. This is a pure rename (no behavior change) spanning the type, its file, and all ~15 referencing files.

Sequencing: ideally land **before** TASK-014 (YbRawTable pipeline stages) so the restructured Importer/Exporter use the `YbdsRow` name from the start. If TASK-014 lands first, rebase this on top.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 the type is renamed `TableRow` → `YbdsRow` and the file to `YbdsRow.cs`
- [ ] #2 all references (DataTree, Deployment, YbindModel, tests) are updated and no `TableRow` identifier remains
- [ ] #3 build succeeds without warnings and all tests pass
<!-- AC:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
<!-- DOD:END -->
