---
id: TASK-006
title: Constraint dropping/disabling/readding
status: To Do
assignee: []
created_date: '2026-12-18T20:39:50Z'
updated_date: '2026-12-18T20:44:06Z'
labels: []
dependencies:
  - TASK-001
  - TASK-007
type: feature
ordinal: 6000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
yamlbaoth will not attempt to make changes in a clear order.

Instead, the system will attempt to automatically disable any and all constraints on the impacted tables (and only the impacted tables) before starting deploy, and re-enable them afterwards (or backup to string and then re-DDL afterwards if the constraints do not have a simpel check/nocheck operation). 

This will be controlled by the database-provider object.  The operation can optionally be disabled at provider-level, but by default all providers will attempt constraint-disablement.

Because some tables will actually be implemented as SQL views, tables will be allowed to declare an optional a list of "UnderlyingTables".  When determining which tables' constraints to disable, yamlbaoth will treat all constraints of every underlying table as part of the constraints of the given table.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
- [ ] #4 committed, pushed, PR created, reviewed, and merged
<!-- DOD:END -->
