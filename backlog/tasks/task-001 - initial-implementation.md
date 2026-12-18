---
id: TASK-001
title: initial implementation
status: To Do
assignee: []
created_date: '2026-12-18T18:41:02Z'
updated_date: '2026-12-18T18:41:18Z'
labels: []
dependencies: []
type: feature
ordinal: 1000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
deploy/export from SqlLite, no hierarchies or partitioning by data yet, single layer.  One file per table, sorted by PK.  Default implementing is a MERGE (or since sqlite doesn't support merge, a set of one of each of insert/update/delete)
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 dotnetstandard 2.0 cli tool using System.Commandline that reads a ybind file and can deploy/export from yaml ybds files data-tree to a sqlite database
<!-- AC:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] build succeeds without warnings
- [ ] automated test coverage of new functionality
- [ ] automated tests pass
- [ ] committed, pushed, PR created, reviewed, and merged
<!-- DOD:END -->
