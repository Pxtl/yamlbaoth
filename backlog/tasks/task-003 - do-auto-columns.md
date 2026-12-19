---
id: TASK-003
title: do-auto-columns
status: In Progress
assignee: []
created_date: '2026-12-18T19:44:54Z'
updated_date: '2026-12-19T04:49:34Z'
labels: []
dependencies:
  - TASK-001
type: feature
ordinal: 3000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
-  do-auto-columns (export any found not-mentioned-in-ybind columns within the given tableas nullable unknown-types, deploy any found in the yaml files).  This may have performance implications on deploy because it would have to scan the whole file to find all possible columns.  That's okay!
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
- [ ] #4 committed, pushed, PR created, reviewed, and merged
<!-- DOD:END -->
