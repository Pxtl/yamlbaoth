---
id: DRAFT-004
title: Auto-Value Columns
status: Draft
assignee: []
created_date: '2026-12-18T21:01:50Z'
labels: []
dependencies: []
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
For columns that are *not* stored as row data in the ybds file (eg ModifiedDate) but must have a value during insert, a simple SQL expression for `on-insert-value` and `on-update-value` can be provided.  EG ModifiedDate's `on-update-value: GetDate()` or CreatedUser's `on-insert-value: SYSTEM_USER`.

These will likely be provider-specific.
<!-- SECTION:DESCRIPTION:END -->

## Definition of Done
<!-- DOD:BEGIN -->
- [ ] #1 build succeeds without warnings
- [ ] #2 automated test coverage of new functionality
- [ ] #3 automated tests pass
- [ ] #4 committed, pushed, PR created, reviewed, and merged
<!-- DOD:END -->
