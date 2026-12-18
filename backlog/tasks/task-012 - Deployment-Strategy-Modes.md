---
id: TASK-012
title: Deployment Strategy Modes
status: To Do
assignee: []
created_date: '2026-12-18T20:52:11Z'
updated_date: '2026-12-18T20:52:16Z'
labels: []
dependencies:
  - TASK-001
ordinal: 12000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
- Merge (or whatever merge-like operation the provider offers, eg Sqlite Upsert, but we'll still call it merge)
- RowReader (select all entries in the target table, ordered by Primary, and similarly sort the DataTree data for this table by Primary, then iterate across the two lists to determine if each row should be inserted or updated or deleted.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
- [ ] #4 committed, pushed, PR created, reviewed, and merged
<!-- DOD:END -->
