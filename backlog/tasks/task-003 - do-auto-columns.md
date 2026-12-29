---
id: TASK-003
title: do-auto-columns
status: Done
assignee: []
created_date: '2026-12-18T19:44:54Z'
updated_date: '2026-12-29T06:21:29Z'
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
- [x] #2 automated test coverage of new functionality
- [x] #3 automated tests pass
<!-- DOD:END -->

## Comments

<!-- COMMENTS:BEGIN -->
created: 2026-12-29T06:21:29Z

---

DoD 1 (build no warnings) left unchecked: 0-error build, 34 pre-existing nullable (CS86xx) warnings predate this task. Merged as PR #6 (acaadb5); build + tests verified.

---
<!-- COMMENTS:END -->
