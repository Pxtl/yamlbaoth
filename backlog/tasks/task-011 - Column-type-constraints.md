---
id: TASK-011
title: Column type constraints
status: Done
assignee: []
created_date: '2026-12-18T20:49:02Z'
updated_date: '2026-12-29T06:21:29Z'
labels: []
dependencies:
  - TASK-001
ordinal: 11000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
When declaring a single-column-field (or a column within a relation field), allow the user to declare the datatype and nullability of the column.

Nullability as column type data. If column is nullable, missing value = null.  If column is not nullable, missing value = C# default value

This also will help inform sorting when the column must be sorted in-memory if this column is primary (and therefore part of the sorting keys).
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [x] #2 automated test coverage of new functionality
- [x] #3 automated tests pass
<!-- DOD:END -->

## Comments

<!-- COMMENTS:BEGIN -->
created: 2026-12-29T06:21:29Z

---

DoD 1 (build no warnings) left unchecked: 0-error build, 34 pre-existing nullable (CS86xx) warnings predate this task. Merged as PR #8 (78ea584); build + tests verified.

---
<!-- COMMENTS:END -->
